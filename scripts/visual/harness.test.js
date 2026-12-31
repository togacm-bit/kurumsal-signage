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
  assert.equal(REQUIRED_SCENARIO_NAMES.length, 35);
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
  assert.deepEqual(measured.sort(), [
    'S-24-trainer-media-open-1440',
    'S-25-trainer-media-floor-1440',
    'S-26-trainer-media-open-390',
    'S-27-trainer-media-floor-390',
    'S-28-participant-media-audio-blocked-390',
    'S-29-participant-media-audio-blocked-1440',
    'S-3-participant-mobile-390',
    'S-30-participant-floor-granted-390',
    'S-31-participant-floor-granted-1440',
    'S-32-participant-floor-revoked-390',
    'S-33-participant-floor-revoked-1440',
    'S-35-weather-settings-location-390',
    'S-5-participant-overflow-stress-390'
  ]);

  const mediaScenarios = scenarios.filter((scenario) => /^S-(2[4-9]|3[0-4])-/.test(scenario.name));
  assert.equal(mediaScenarios.length, 11);
  for (const scenario of mediaScenarios) {
    assert.ok(scenario.media && typeof scenario.media === 'object', `${scenario.name}: media tarifi yok`);
    assert.ok(
      scenario.width === 390 || scenario.width === 1440 || scenario.name === 'S-34-signage-media-open-1920',
      `${scenario.name}: beklenmeyen viewport`
    );
  }
  const mediaNames = new Set([
    'S-24-trainer-media-open-1440',
    'S-25-trainer-media-floor-1440',
    'S-26-trainer-media-open-390',
    'S-27-trainer-media-floor-390',
    'S-28-participant-media-audio-blocked-390',
    'S-29-participant-media-audio-blocked-1440',
    'S-30-participant-floor-granted-390',
    'S-31-participant-floor-granted-1440',
    'S-32-participant-floor-revoked-390',
    'S-33-participant-floor-revoked-1440',
    'S-34-signage-media-open-1920'
  ]);
  assert.deepEqual(mediaScenarios.map((scenario) => scenario.name).sort(), [...mediaNames].sort());
  for (const scenario of scenarios.filter((entry) => !mediaNames.has(entry.name))) {
    assert.equal(scenario.media, undefined, `${scenario.name}: medya tarifi olmamalı`);
  }
  const trainerOpen = scenarios.filter((scenario) => scenario.state === 'trainer-media-open');
  assert.deepEqual(trainerOpen.map((scenario) => scenario.width).sort((a, b) => a - b), [390, 1440]);
  assert.ok(trainerOpen.every((scenario) => scenario.media.local?.key === 'main'));
  const trainerFloor = scenarios.filter((scenario) => scenario.state === 'trainer-media-floor');
  assert.deepEqual(trainerFloor.map((scenario) => scenario.width).sort((a, b) => a - b), [390, 1440]);
  assert.deepEqual(
    [...new Set(trainerFloor.flatMap((scenario) => scenario.media.remote.map((entry) => entry.key)))].sort(),
    ['floor:user-ayse', 'floor:user-mehmet']
  );
  assert.deepEqual(
    scenarios
      .filter((scenario) => scenario.role === 'Participant' && scenario.media)
      .map((scenario) => scenario.width)
      .sort((a, b) => a - b),
    [390, 390, 390, 1440, 1440, 1440]
  );
  const granted = scenarios.filter((scenario) => scenario.state === 'participant-floor-granted');
  assert.deepEqual(granted.map((scenario) => scenario.width).sort((a, b) => a - b), [390, 1440]);
  assert.ok(granted.every((scenario) => scenario.media.local?.key === 'floor'));
  const revoked = scenarios.filter((scenario) => scenario.state === 'participant-floor-revoked');
  assert.deepEqual(revoked.map((scenario) => scenario.width).sort((a, b) => a - b), [390, 1440]);
  assert.ok(revoked.every((scenario) => scenario.action?.clickText === 'Kamerayı aç'));
  const signage = scenarios.find((scenario) => scenario.name === 'S-34-signage-media-open-1920');
  assert.ok(signage);
  assert.equal(signage.width, 1920);
  assert.equal(signage.height, 1080);
  assert.equal(signage.media.remote[0].key, 'signage');
  assert.equal(signage.media.audioBlocked, true);
});

test('mock server injects the visual media stub only for media scenarios', async () => {
  const base = makeTempDir('ks-visual-media-test-');
  const distDir = path.join(base, 'dist');
  fs.mkdirSync(distDir, { recursive: true });
  fs.writeFileSync(
    path.join(distDir, 'index.html'),
    '<!doctype html><html lang="tr"><head><meta charset="utf-8"></head><body><div id="root">stub</div></body></html>'
  );

  const instance = createVisualServer({ distDir });
  const url = await listen(instance.server);
  try {
    const setState = async (key, query = '') => {
      const response = await fetch(`${url}/__set?scenario=${key}${query}`);
      assert.equal(response.status, 200, key);
    };

    await setState('trainer-presentation');
    const plainIndex = await (await fetch(`${url}/`)).text();
    assert.doesNotMatch(plainIndex, /__visual-media\.js/);
    const plainScript = await (await fetch(`${url}/__visual-media.js`)).text();
    assert.doesNotMatch(plainScript, /__KS_VISUAL_MEDIA__/);
    const closedMedia = await (await fetch(`${url}/api/training/media/current`)).json();
    assert.equal(closedMedia.channelOpen, false);

    await setState('trainer-media-open');
    const mediaIndex = await (await fetch(`${url}/training`)).text();
    assert.match(mediaIndex, /<script src="\/__visual-media\.js"><\/script>/);
    const script = await (await fetch(`${url}/__visual-media.js`)).text();
    assert.match(script, /window\.__KS_VISUAL_MEDIA__ = /);
    assert.match(script, /"key":"main"/);
    const openMedia = await (await fetch(`${url}/api/training/media/current`)).json();
    assert.equal(openMedia.channelOpen, true);
    assert.equal(openMedia.mediaAvailable, true);
    const trainerCurrent = await (await fetch(`${url}/api/training/sessions/current`)).json();
    assert.ok(trainerCurrent.active.id);

    await setState('trainer-media-floor');
    const floorMedia = await (await fetch(`${url}/api/training/media/current`)).json();
    assert.equal(floorMedia.pendingRequests.length, 2);
    assert.equal(floorMedia.grantedParticipants.length, 2);
    const floorScript = await (await fetch(`${url}/__visual-media.js`)).text();
    assert.match(floorScript, /"key":"floor:user-ayse"/);
    assert.match(floorScript, /"key":"floor:user-mehmet"/);

    await setState('participant-media-audio-blocked', '&role=Participant');
    const pendingMedia = await (await fetch(`${url}/api/training/media/current`)).json();
    assert.equal(pendingMedia.isJoined, true);
    assert.equal(pendingMedia.floorStatus, 'pending');
    assert.equal(pendingMedia.mediaAvailable, true);

    await setState('participant-floor-granted', '&role=Participant');
    const grantedMedia = await (await fetch(`${url}/api/training/media/current`)).json();
    assert.equal(grantedMedia.floorStatus, 'granted');
    const grantedScript = await (await fetch(`${url}/__visual-media.js`)).text();
    assert.match(grantedScript, /"local":\{"key":"floor"/);

    await setState('participant-floor-revoked', '&role=Participant');
    const before = await (await fetch(`${url}/api/training/media/current`)).json();
    assert.equal(before.floorStatus, 'granted');
    const revoked = await (
      await fetch(`${url}/api/training/media/consent/check`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ mediaType: 'video' })
      })
    ).json();
    assert.equal(revoked.floorStatus, 'none');
    const participation = await (await fetch(`${url}/api/training/participation/current`)).json();
    assert.equal(participation.myParticipation.isOpen, true);

    await setState('signage-media-open', '&role=Viewer');
    const screen = await (await fetch(`${url}/api/signage/screen`)).json();
    assert.equal(screen.broadcast.training.media.token, 'visual-signage-media-open-token');
    const token = await (
      await fetch(`${url}/api/training/media/token`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ room: 'main' })
      })
    ).json();
    assert.match(token.token, /^visual-signage-media-open-token$/);
  } finally {
    await instance.close().catch(() => {});
  }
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
