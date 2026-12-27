const { test, after } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { spawnSync } = require('node:child_process');

const { scenarios, REQUIRED_SCENARIO_NAMES, STATE_KEYS } = require('./scenarios');
const { createVisualServer } = require('./mock-server');
const { resolveOutputDir, resolveEdgePath } = require('./capture');

const repoRoot = path.resolve(__dirname, '..', '..');

const cleanupPaths = [];

after(() => {
  for (const entry of cleanupPaths) {
    fs.rmSync(entry, { recursive: true, force: true });
  }
});

function makeTempDir(prefix) {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), prefix));
  cleanupPaths.push(dir);
  return dir;
}

function writeFakeDist(dir) {
  fs.mkdirSync(dir, { recursive: true });
  fs.writeFileSync(
    path.join(dir, 'index.html'),
    '<!doctype html><html lang="tr"><body><div id="root">stub</div></body></html>'
  );
}

async function listen(server) {
  await new Promise((resolve) => server.listen(0, '127.0.0.1', resolve));
  const { port } = server.address();
  return `http://127.0.0.1:${port}`;
}

test('scenario catalog covers the required education and signage states', () => {
  const names = scenarios.map((scenario) => scenario.name);
  assert.equal(new Set(names).size, names.length, 'senaryo adları tekil olmalı');
  assert.deepEqual([...names].sort(), [...REQUIRED_SCENARIO_NAMES].sort());
  assert.equal(REQUIRED_SCENARIO_NAMES.length, 21);
  for (const scenario of scenarios) {
    assert.ok(STATE_KEYS.includes(scenario.state), `${scenario.name}: bilinmeyen state ${scenario.state}`);
    assert.ok(['Admin', 'SafetySpecialist', 'Participant', 'Viewer'].includes(scenario.role), scenario.name);
    assert.ok(scenario.url.startsWith('/'), scenario.name);
    assert.ok(scenario.width > 0 && scenario.height > 0, scenario.name);
  }
  const advanceError = scenarios.find((scenario) => scenario.name === 'S-11-trainer-advance-error');
  assert.ok(advanceError, 'S-11 senaryosu bulunmalı');
  assert.equal(advanceError.action?.clickText, 'Sonraki');
  const measured = scenarios.filter((scenario) => scenario.measure).map((scenario) => scenario.name);
  assert.deepEqual(measured.sort(), ['S-3-participant-mobile-390', 'S-5-participant-overflow-stress-390']);
});

test('resolveOutputDir rejects paths inside the repository and defaults to temp', () => {
  const base = makeTempDir('ks-visual-repo-test-');
  const fakeRepo = path.join(base, 'repo');
  fs.mkdirSync(fakeRepo, { recursive: true });
  const sibling = path.join(base, 'repo-x');

  assert.throws(() => resolveOutputDir(fakeRepo, fakeRepo, os.tmpdir()), /repo|depo|dışında/i);
  assert.throws(() => resolveOutputDir(path.join(fakeRepo, 'shots'), fakeRepo, os.tmpdir()), /repo|depo|dışında/i);
  assert.throws(() => resolveOutputDir(repoRoot, repoRoot, os.tmpdir()), /repo|depo|dışında/i);

  const accepted = resolveOutputDir(sibling, fakeRepo, os.tmpdir());
  assert.equal(path.resolve(accepted), path.resolve(sibling));
  assert.ok(fs.statSync(accepted).isDirectory());

  const defaulted = resolveOutputDir(undefined, fakeRepo, os.tmpdir());
  assert.ok(path.resolve(defaulted).startsWith(path.resolve(os.tmpdir())));
  assert.match(path.basename(defaulted), /^ks-visual-/);
  fs.rmSync(defaulted, { recursive: true, force: true });
});

test('resolveEdgePath reports a clear Turkish error when Edge is missing', () => {
  const base = makeTempDir('ks-visual-edge-test-');
  const fakeEdge = path.join(base, 'msedge.exe');
  fs.writeFileSync(fakeEdge, 'stub');

  assert.throws(
    () => resolveEdgePath(undefined, {}, []),
    /Edge bulunamadı/
  );
  assert.throws(
    () => resolveEdgePath(path.join(base, 'missing.exe'), {}, [fakeEdge]),
    /Edge bulunamadı/
  );
  assert.throws(
    () => resolveEdgePath(undefined, { EDGE_PATH: path.join(base, 'missing.exe') }, [fakeEdge]),
    /Edge bulunamadı/
  );
  assert.equal(resolveEdgePath(fakeEdge, {}, []), fakeEdge);
  assert.equal(resolveEdgePath(undefined, { EDGE_PATH: fakeEdge }, []), fakeEdge);
  assert.equal(resolveEdgePath(undefined, {}, [path.join(base, 'missing.exe'), fakeEdge]), fakeEdge);
});

test('mock server serves deterministic stub states per scenario', async () => {
  const base = makeTempDir('ks-visual-server-test-');
  const distDir = path.join(base, 'dist');
  writeFakeDist(distDir);

  const instance = createVisualServer({ distDir });
  const url = await listen(instance.server);
  try {
    assert.equal(instance.server.address().address, '127.0.0.1');

    const setState = async (key) => {
      const response = await fetch(`${url}/__set?scenario=${key}`);
      assert.equal(response.status, 200, key);
    };

    await setState('trainer-advance-error');
    const current = await (await fetch(`${url}/api/training/sessions/current`)).json();
    assert.equal(current.active.presentation.position, 2);
    assert.equal(current.active.presentation.total, 3);
    const advance = await fetch(`${url}/api/training/sessions/active/presentation/next`, { method: 'POST' });
    assert.equal(advance.status, 409);
    const advanceBody = await advance.json();
    assert.equal(advanceBody.status, 409);
    assert.equal(typeof advanceBody.title, 'string');
    assert.ok(advanceBody.title.length > 0);

    await setState('trainer-ended-summary');
    const ended = await (await fetch(`${url}/api/training/sessions/current`)).json();
    assert.equal(ended.active, null);
    assert.ok(Array.isArray(ended.lastEnded.participants));
    assert.ok(ended.lastEnded.participants.length >= 2);

    await setState('participant-left');
    const participation = await (await fetch(`${url}/api/training/participation/current`)).json();
    assert.equal(participation.myParticipation.isOpen, false);
    assert.ok(participation.myParticipation.leftAtUtc);
    assert.ok(participation.myParticipation.sessionId);

    await setState('signage-quiz-priority');
    const screen = await (await fetch(`${url}/api/signage/screen`)).json();
    assert.ok(screen.broadcast.quiz);
    assert.equal(screen.broadcast.quiz.isOpen, false);

    const unknown = await fetch(`${url}/__set?scenario=bilinmeyen-durum`);
    assert.equal(unknown.status, 400);

    const webpage = await fetch(`${url}/__stub/webpage`);
    assert.equal(webpage.status, 200);
    assert.match(await webpage.text(), /<html/i);

    await setState('participant-loading');
    const reachedServer = new Promise((resolve) => {
      const onRequest = (request) => {
        if (request.url && request.url.startsWith('/api/training/participation/current')) {
          instance.server.off('request', onRequest);
          resolve();
        }
      };
      instance.server.on('request', onRequest);
    });
    const pending = fetch(`${url}/api/training/participation/current`).catch(() => null);
    await reachedServer;
    const closeStart = Date.now();
    await instance.close();
    assert.ok(Date.now() - closeStart < 2000, 'close() bekleyen gecikmeli isteği beklemeden dönmeli');
    await pending;
  } finally {
    await instance.close().catch(() => {});
  }

  const emptyDist = path.join(base, 'empty-dist');
  fs.mkdirSync(emptyDist, { recursive: true });
  assert.throws(
    () => createVisualServer({ distDir: emptyDist }),
    /build|index\.html/i
  );
});

test('cli rejects repository output directory without launching a browser', () => {
  const capturePath = path.join(__dirname, 'capture.js');
  const repoOut = path.join(repoRoot, 'tmp-visual-shots');
  const rejected = spawnSync(process.execPath, [capturePath, '--out', repoOut], {
    encoding: 'utf8',
    timeout: 15000
  });
  assert.notEqual(rejected.status, 0);
  assert.match(`${rejected.stdout}${rejected.stderr}`, /repo|depo|dışında/i);
  assert.equal(fs.existsSync(repoOut), false);

  const unknown = spawnSync(process.execPath, [capturePath, '--only', 'S-99-bilinmeyen'], {
    encoding: 'utf8',
    timeout: 15000
  });
  assert.notEqual(unknown.status, 0);
  assert.match(`${unknown.stdout}${unknown.stderr}`, /bilinmeyen|senaryo/i);
});
