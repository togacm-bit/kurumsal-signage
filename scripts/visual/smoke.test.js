const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { spawnSync } = require('node:child_process');

const { STATE_KEYS } = require('./scenarios');
const {
  VIEWPORTS,
  REQUIRED_VIEWPORT_IDS,
  SMOKE_FLOWS,
  REQUIRED_FLOW_IDS,
  SMOKE_STATE_KEYS,
  smokeRuns
} = require('./smoke-catalog');
const { evaluateRun, evaluateOverflow } = require('./smoke-rules');
const { createVisualServer } = require('./mock-server');

function makeTempDir(prefix) {
  return fs.mkdtempSync(path.join(os.tmpdir(), prefix));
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

const STEP_FIELDS = Object.freeze({
  fill: ['label', 'value'],
  check: ['label'],
  click: ['text'],
  expectText: ['text'],
  expectAbsent: ['text']
});

test('browser smoke catalog covers 8 critical flows at 3 viewports', () => {
  assert.equal(REQUIRED_FLOW_IDS.length, 8);
  assert.equal(REQUIRED_VIEWPORT_IDS.length, 3);
  assert.deepEqual(
    SMOKE_FLOWS.map((flow) => flow.id),
    [...REQUIRED_FLOW_IDS]
  );
  assert.deepEqual(
    VIEWPORTS.map((viewport) => viewport.id),
    [...REQUIRED_VIEWPORT_IDS]
  );

  const byId = new Map(VIEWPORTS.map((viewport) => [viewport.id, viewport]));
  assert.deepEqual(
    [byId.get('1440').width, byId.get('1440').height, byId.get('1440').mobile],
    [1440, 900, false]
  );
  assert.deepEqual(
    [byId.get('390').width, byId.get('390').height, byId.get('390').mobile],
    [390, 844, true]
  );
  assert.deepEqual(
    [byId.get('1920').width, byId.get('1920').height, byId.get('1920').mobile],
    [1920, 1080, false]
  );

  const validStates = new Set([...STATE_KEYS, ...SMOKE_STATE_KEYS]);
  const roles = ['Admin', 'SafetySpecialist', 'Participant', 'Viewer'];
  for (const flow of SMOKE_FLOWS) {
    assert.ok(validStates.has(flow.state), `${flow.id}: bilinmeyen state ${flow.state}`);
    assert.ok(roles.includes(flow.role), `${flow.id}: bilinmeyen rol ${flow.role}`);
    assert.ok(flow.url.startsWith('/'), `${flow.id}: url / ile başlamalı`);
    assert.ok(Array.isArray(flow.markers) && flow.markers.length > 0, `${flow.id}: işaretçi yok`);
    for (const marker of flow.markers) {
      const hasText = typeof marker.text === 'string' && marker.text.length > 0;
      const hasSelector = typeof marker.selector === 'string' && marker.selector.length > 0;
      assert.ok(hasText || hasSelector, `${flow.id}: işaretçi metin veya seçici olmalı`);
    }
    assert.ok(Array.isArray(flow.steps), `${flow.id}: steps dizisi yok`);
    if (flow.interactive) {
      assert.ok(flow.steps.length > 0, `${flow.id}: etkileşimli akışta adım yok`);
      for (const step of flow.steps) {
        assert.ok(
          Object.prototype.hasOwnProperty.call(STEP_FIELDS, step.type),
          `${flow.id}: bilinmeyen adım tipi ${step.type}`
        );
        for (const field of STEP_FIELDS[step.type]) {
          assert.equal(typeof step[field], 'string', `${flow.id}: ${step.type}.${field} metin olmalı`);
          assert.ok(step[field].length > 0, `${flow.id}: ${step.type}.${field} boş`);
        }
      }
      assert.ok(
        flow.steps.some((step) => step.type === 'expectText' || step.type === 'expectAbsent'),
        `${flow.id}: beklenen durum adımı yok`
      );
    } else {
      assert.equal(flow.steps.length, 0, `${flow.id}: salt-okunur akışta adım olmamalı`);
    }
    if (flow.media) {
      assert.ok(
        flow.markers.some((marker) => typeof marker.selector === 'string'),
        `${flow.id}: medya akışında video seçici işaretçisi yok`
      );
    }
  }

  const interactive = SMOKE_FLOWS.filter((flow) => flow.interactive);
  assert.equal(interactive.length, 7);
  assert.equal(SMOKE_FLOWS.filter((flow) => !flow.interactive).map((flow) => flow.id).join(','), 'J-7');
  assert.deepEqual(
    SMOKE_FLOWS.filter((flow) => flow.media).map((flow) => flow.id),
    ['J-6', 'J-8']
  );
  assert.deepEqual(
    SMOKE_FLOWS.filter((flow) => flow.interactive && flow.steps.some((step) => step.type === 'check')).map(
      (flow) => flow.id
    ),
    ['J-3', 'J-5']
  );

  const runs = smokeRuns();
  assert.equal(runs.length, 24);
  assert.equal(new Set(runs.map((run) => run.runId)).size, 24);
  for (const run of runs) {
    assert.equal(run.runId, `${run.flow.id}@${run.viewport.id}`);
    assert.ok(run.flow && run.viewport, `${run.runId}: akış veya viewport eksik`);
    assert.ok(run.viewport.width > 0 && run.viewport.height > 0, `${run.runId}: viewport ölçüsü yok`);
  }
});

test('browser smoke rules reject overflow, missing markers and failed interactions with named details', () => {
  const cleanMetrics = { iw: 1440, sw: 1440, offenders: [] };
  assert.deepEqual(evaluateOverflow(cleanMetrics), []);
  assert.deepEqual(evaluateOverflow({ iw: 1440, sw: 1441, offenders: [] }), []);
  const overflowMessages = evaluateOverflow({ iw: 1440, sw: 1442, offenders: [] });
  assert.equal(overflowMessages.length, 1);
  assert.match(overflowMessages[0], /scrollWidth=1442, innerWidth=1440/);
  const offenderMessages = evaluateOverflow({
    iw: 390,
    sw: 390,
    offenders: ['DIV|ks-panel right=420 w=200']
  });
  assert.equal(offenderMessages.length, 1);
  assert.match(offenderMessages[0], /DIV\|ks-panel right=420/);
  assert.deepEqual(evaluateOverflow(undefined), ['taşma ölçümü alınamadı']);

  const j1 = smokeRuns().find((run) => run.runId === 'J-1@1440');
  const clean = {
    overflows: [
      { label: 'başlangıç', metrics: cleanMetrics },
      { label: 'son', metrics: cleanMetrics }
    ],
    markers: j1.flow.markers.map((marker) => ({ marker, found: true })),
    steps: j1.flow.steps.map((step) => ({ step, ok: true, detail: '' })),
    interactiveControls: ['BUTTON|Giriş']
  };
  assert.deepEqual(evaluateRun(j1, clean), { ok: true, failures: [] });

  const finalOverflow = evaluateRun(j1, {
    ...clean,
    overflows: [
      { label: 'başlangıç', metrics: cleanMetrics },
      { label: 'son', metrics: { iw: 1440, sw: 1600, offenders: [] } }
    ]
  });
  assert.equal(finalOverflow.ok, false);
  assert.ok(finalOverflow.failures.some((message) => message.startsWith('J-1@1440: son: yatay taşma')));
  assert.ok(finalOverflow.failures.every((message) => message.includes('J-1@1440')));

  const missingText = evaluateRun(j1, {
    ...clean,
    markers: j1.flow.markers.map((marker) => ({ marker, found: false }))
  });
  assert.equal(missingText.ok, false);
  assert.ok(missingText.failures.some((message) => message.includes('beklenen görünür işaretçi yok: metin "Giriş yap"')));

  const j8 = smokeRuns().find((run) => run.runId === 'J-8@1920');
  const missingSelector = evaluateRun(j8, {
    overflows: [
      { label: 'başlangıç', metrics: cleanMetrics },
      { label: 'son', metrics: cleanMetrics }
    ],
    markers: j8.flow.markers.map((marker) => ({
      marker,
      found: marker.selector === undefined
    })),
    steps: j8.flow.steps.map((step) => ({ step, ok: true, detail: '' }))
  });
  assert.equal(missingSelector.ok, false);
  assert.ok(
    missingSelector.failures.some((message) => message.includes('seçici "[data-testid="signage-trainer-video"]"'))
  );

  const failedStep = evaluateRun(j1, {
    ...clean,
    steps: j1.flow.steps.map((step, index) =>
      index === 2 ? { step, ok: false, detail: 'hedef bulunamadı' } : { step, ok: true, detail: '' }
    )
  });
  assert.equal(failedStep.ok, false);
  assert.ok(
    failedStep.failures.some(
      (message) => message.includes('adım başarısız — tıkla "Giriş yap" (hedef bulunamadı)')
    )
  );

  const missingStepResult = evaluateRun(j1, { ...clean, steps: clean.steps.slice(0, 2) });
  assert.equal(missingStepResult.ok, false);
  assert.ok(missingStepResult.failures.some((message) => message.includes('adım çalıştırılmadı')));

  const noOverflow = evaluateRun(j1, { ...clean, overflows: [] });
  assert.equal(noOverflow.ok, false);
  assert.ok(noOverflow.failures.some((message) => message.includes('taşma ölçümü yok')));

  const j7 = smokeRuns().find((run) => run.runId === 'J-7@1920');
  const readOnlyBase = {
    overflows: [
      { label: 'başlangıç', metrics: { iw: 1920, sw: 1920, offenders: [] } },
      { label: 'son', metrics: { iw: 1920, sw: 1920, offenders: [] } }
    ],
    markers: j7.flow.markers.map((marker) => ({ marker, found: true })),
    steps: []
  };
  assert.deepEqual(evaluateRun(j7, { ...readOnlyBase, interactiveControls: [] }), {
    ok: true,
    failures: []
  });
  const notReadOnly = evaluateRun(j7, { ...readOnlyBase, interactiveControls: ['BUTTON|Sesi aç'] });
  assert.equal(notReadOnly.ok, false);
  assert.ok(
    notReadOnly.failures.some(
      (message) => message.includes('salt-okunur ekranda etkileşim denetimi var: BUTTON|Sesi aç')
    )
  );
});

test('mock server serves deterministic smoke states and transitions', async () => {
  const base = makeTempDir('ks-smoke-server-test-');
  const distDir = path.join(base, 'dist');
  writeFakeDist(distDir);
  const instance = createVisualServer({ distDir });
  const url = await listen(instance.server);
  const setState = async (key, role = 'Admin') => {
    const response = await fetch(`${url}/__set?scenario=${key}&role=${role}`);
    assert.equal(response.status, 200, key);
  };
  const post = async (pathname, body) => {
    const response = await fetch(`${url}${pathname}`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(body || {})
    });
    return { status: response.status, body: await response.json() };
  };
  try {
    await setState('smoke-login');
    const before = await fetch(`${url}/api/auth/me`);
    assert.equal(before.status, 401);
    const login = await post('/api/auth/login', { username: 'verify', password: 'Gorsel-Smoke-2026' });
    assert.equal(login.status, 200);
    assert.equal(login.body.user.role, 'Admin');
    assert.equal(login.body.mustChangePassword, false);
    const after = await fetch(`${url}/api/auth/me`);
    assert.equal(after.status, 200);
    assert.equal((await after.json()).username, 'verify');
    await setState('smoke-login');
    assert.equal((await fetch(`${url}/api/auth/me`)).status, 401, 'setState oturumu sıfırlamalı');

    await setState('smoke-trainer-presentation');
    const current = await (await fetch(`${url}/api/training/sessions/current`)).json();
    assert.equal(current.active.presentation.position, 2);
    assert.equal(current.active.presentation.total, 3);
    const next = await post('/api/training/sessions/active/presentation/next');
    assert.equal(next.status, 200);
    assert.equal(next.body.presentation.position, 3);
    const nextAgain = await post('/api/training/sessions/active/presentation/next');
    assert.equal(nextAgain.body.presentation.position, 3, 'son içerikte ilerleme sınırda kalmalı');
    const previous = await post('/api/training/sessions/active/presentation/previous');
    assert.equal(previous.body.presentation.position, 2);

    await setState('smoke-trainer-start');
    const startCurrent = await (await fetch(`${url}/api/training/sessions/current`)).json();
    assert.equal(startCurrent.active, null);
    const start = await post('/api/training/sessions', {
      title: 'Yüksekte çalışma güvenliği',
      description: '',
      equipmentIds: ['eq-1'],
      contentIds: []
    });
    assert.equal(start.status, 200);
    assert.ok(start.body.id);
    const startedCurrent = await (await fetch(`${url}/api/training/sessions/current`)).json();
    assert.equal(startedCurrent.active.id, start.body.id);

    await setState('smoke-participant-join', 'Participant');
    const noJoin = await (await fetch(`${url}/api/training/participation/current`)).json();
    assert.equal(noJoin.myParticipation, null);
    assert.ok(noJoin.activeSession.id);
    const join = await post('/api/training/participation/join');
    assert.equal(join.status, 200);
    assert.equal(join.body.isOpen, true);
    const joined = await (await fetch(`${url}/api/training/participation/current`)).json();
    assert.equal(joined.myParticipation.isOpen, true);
    assert.ok(joined.activeSession.presentation);
    const leave = await post('/api/training/participation/leave');
    assert.equal(leave.body.isOpen, false);
    assert.ok(leave.body.leftAtUtc);
    const left = await (await fetch(`${url}/api/training/participation/current`)).json();
    assert.equal(left.myParticipation.isOpen, false);
    assert.equal(left.activeSession.presentation, null);

    await setState('smoke-participant-quiz', 'Participant');
    const quizBefore = await (await fetch(`${url}/api/quiz/live/participant/current`)).json();
    assert.equal(quizBefore.hasJoined, false);
    assert.equal(quizBefore.currentQuestion, null);
    const quizJoin = await post('/api/quiz/live/participant/join');
    assert.equal(quizJoin.body.hasJoined, true);
    assert.equal(quizJoin.body.currentQuestion.isOpen, true);
    assert.ok(quizJoin.body.currentQuestion.remainingSeconds > 0);
    assert.equal(quizJoin.body.currentQuestion.options.length, 3);
    const answer = await post('/api/quiz/live/participant/answers', {
      questionId: quizJoin.body.currentQuestion.id,
      selectedOptionIndex: 1
    });
    assert.equal(answer.body.myAnswerOptionIndex, 1);

    await setState('trainer-advance-error');
    const conflict = await post('/api/training/sessions/active/presentation/next');
    assert.equal(conflict.status, 409, 'mevcut katalog durumları değişmemeli');
    const unknown = await fetch(`${url}/__set?scenario=bilinmeyen-durum`);
    assert.equal(unknown.status, 400);
  } finally {
    await instance.close().catch(() => {});
    fs.rmSync(base, { recursive: true, force: true });
  }
});

test('smoke CLI rejects unknown flows and reports a missing browser in Turkish', () => {
  const smokePath = path.join(__dirname, 'smoke.js');
  const base = makeTempDir('ks-smoke-cli-test-');
  try {
    const fakeEdge = path.join(base, 'msedge-stub');
    fs.writeFileSync(fakeEdge, 'stub');
    const missingEdge = path.join(base, 'missing-edge');
    const emptyDist = path.join(base, 'empty-dist');
    fs.mkdirSync(emptyDist, { recursive: true });
    const runCli = (args, env = {}) =>
      spawnSync(process.execPath, [smokePath, ...args], {
        encoding: 'utf8',
        timeout: 15000,
        env: { ...process.env, ...env }
      });

    const missing = runCli(['--check'], { EDGE_PATH: missingEdge });
    assert.notEqual(missing.status, 0);
    assert.match(`${missing.stdout}${missing.stderr}`, /Edge bulunamadı/);

    const found = runCli(['--check'], { EDGE_PATH: fakeEdge });
    assert.equal(found.status, 0);
    assert.match(found.stdout, /ok tarayıcı/);

    // B-49: Node 22+ (global WebSocket) yoksa --check tarayıcı bulunmuş olsa bile kırmızı olmalı.
    // NODE_OPTIONS boşluktan böldüğü için dosya yolu yok; data: import boşluklu temp dizinlerde de çalışır.
    const unsupportedNode = runCli(['--check'], {
      EDGE_PATH: fakeEdge,
      NODE_OPTIONS: '--import data:text/javascript,delete%20globalThis.WebSocket'
    });
    assert.notEqual(unsupportedNode.status, 0, 'Node 22+ yokken --check başarısız olmalı');
    assert.match(`${unsupportedNode.stdout}${unsupportedNode.stderr}`, /Node 22\+ gerekli/);

    const unknownFlow = runCli(['--only', 'J-99'], { EDGE_PATH: fakeEdge });
    assert.notEqual(unknownFlow.status, 0);
    assert.match(`${unknownFlow.stdout}${unknownFlow.stderr}`, /Bilinmeyen akış: J-99/);

    const unknownArg = runCli(['--bilinmeyen'], { EDGE_PATH: fakeEdge });
    assert.notEqual(unknownArg.status, 0);
    assert.match(`${unknownArg.stdout}${unknownArg.stderr}`, /Bilinmeyen argüman/);

    const missingDist = runCli(['--dist', emptyDist, '--edge', fakeEdge]);
    assert.notEqual(missingDist.status, 0);
    assert.match(`${missingDist.stdout}${missingDist.stderr}`, /frontend\/dist bulunamadı/);

    const { parseArgs, selectRuns, edgeLaunchArgs } = require('./smoke');
    assert.deepEqual(parseArgs(['--only', 'J-4', '--edge', fakeEdge]).only, 'J-4');
    assert.equal(selectRuns('J-4').length, 3);
    assert.equal(selectRuns('J-1@390')[0].viewport.id, '390');
    assert.equal(selectRuns().length, 24);
    const winArgs = edgeLaunchArgs({ profileDir: 'profil', platform: 'win32', env: {} });
    assert.ok(winArgs.includes('--remote-debugging-port=0'));
    assert.ok(winArgs.includes('--user-data-dir=profil'));
    assert.ok(winArgs.includes('--autoplay-policy=no-user-gesture-required'));
    assert.ok(!winArgs.includes('--no-sandbox'));
    const linuxArgs = edgeLaunchArgs({ profileDir: 'profil', platform: 'linux', env: {} });
    assert.ok(linuxArgs.includes('--no-sandbox'));
    assert.ok(linuxArgs.includes('--disable-dev-shm-usage'));
    const envArgs = edgeLaunchArgs({
      profileDir: 'profil',
      platform: 'win32',
      env: { KS_EDGE_NO_SANDBOX: '1' }
    });
    assert.ok(envArgs.includes('--no-sandbox'));
  } finally {
    fs.rmSync(base, { recursive: true, force: true });
  }
});

test('readDevToolsEndpoint reads the CDP endpoint and rejects malformed DevToolsActivePort files', () => {
  const { readDevToolsEndpoint } = require('./smoke');
  const dir = makeTempDir('ks-smoke-devtools-test-');
  try {
    const file = path.join(dir, 'DevToolsActivePort');
    const write = (content) => fs.writeFileSync(file, content);

    assert.equal(readDevToolsEndpoint(dir), null, 'dosya yokken null dönmeli');
    write('9222\n/devtools/browser/abc-123\n');
    assert.deepEqual(
      readDevToolsEndpoint(dir),
      { port: 9222, wsPath: '/devtools/browser/abc-123' },
      'geçerli dosyada port ve WebSocket yolu okunmalı'
    );
    write('9222\n');
    assert.equal(readDevToolsEndpoint(dir), null, 'eksik ikinci satır reddedilmeli');
    write('bozuk\n/devtools/browser/abc\n');
    assert.equal(readDevToolsEndpoint(dir), null, 'sayısal olmayan port reddedilmeli');
    write('0\n/devtools/browser/abc\n');
    assert.equal(readDevToolsEndpoint(dir), null, 'port 0 reddedilmeli');
    write('-5\n/devtools/browser/abc\n');
    assert.equal(readDevToolsEndpoint(dir), null, 'negatif port reddedilmeli');
    write('9222\ndevtools/browser/abc\n');
    assert.equal(readDevToolsEndpoint(dir), null, '/ ile başlamayan WebSocket yolu reddedilmeli');
    write('9222\n/devtools/browser/abc\n');
    assert.deepEqual(
      readDevToolsEndpoint(dir),
      { port: 9222, wsPath: '/devtools/browser/abc' },
      'geçersiz içerikten sonra geçerli dosya yine okunmalı'
    );
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
});

test('waitForDevTools returns the endpoint, stops on early exit and gives up on timeout', async () => {
  const { waitForDevTools } = require('./smoke');
  const endpoint = { port: 9222, wsPath: '/devtools/browser/abc' };

  let reads = 0;
  let waits = 0;
  const delayed = await waitForDevTools('profil', () => false, {
    attempts: 5,
    intervalMs: 10,
    sleep: async () => {
      waits++;
    },
    readEndpoint: () => {
      reads++;
      return reads === 2 ? endpoint : null;
    }
  });
  assert.deepEqual(delayed, endpoint, 'ikinci yoklamada beliren uç nokta döndürülmeli');
  assert.equal(reads, 2, 'uç nokta belirdiği yoklamada dönmeli');
  assert.equal(waits, 1, 'ilk yoklamadan sonra bir kez beklenmeli');

  let exitReads = 0;
  let exitWaits = 0;
  const earlyExit = await waitForDevTools('profil', () => true, {
    attempts: 120,
    intervalMs: 500,
    sleep: async () => {
      exitWaits++;
    },
    readEndpoint: () => {
      exitReads++;
      return null;
    }
  });
  assert.equal(earlyExit, null, 'erken çıkışta null dönmeli');
  assert.equal(exitReads, 1, 'erken çıkışta tek okumadan sonra dönmeli');
  assert.equal(exitWaits, 0, 'erken çıkışta beklenmemeli');

  let timeoutReads = 0;
  let timeoutWaits = 0;
  const timedOut = await waitForDevTools('profil', () => false, {
    attempts: 3,
    intervalMs: 100,
    sleep: async () => {
      timeoutWaits++;
    },
    readEndpoint: () => {
      timeoutReads++;
      return null;
    }
  });
  assert.equal(timedOut, null, 'zaman aşımında null dönmeli');
  assert.equal(timeoutReads, 3, 'yoklama sınırı kadar okumalı');
  assert.equal(timeoutWaits, 2, 'son yoklamadan sonra beklenmemeli');

  const emptyDir = makeTempDir('ks-smoke-devtools-default-');
  try {
    const intervals = [];
    const defaulted = await waitForDevTools(emptyDir, () => false, {
      sleep: async (ms) => {
        intervals.push(ms);
      }
    });
    assert.equal(defaulted, null, 'varsayılan değerlerle boş dizinde null dönmeli');
    assert.equal(intervals.length, 119, 'varsayılan 120 yoklamada 119 bekleme olmalı');
    assert.ok(
      intervals.every((ms) => ms === 500),
      'varsayılan bekleme aralığı 500 ms olmalı'
    );
  } finally {
    fs.rmSync(emptyDir, { recursive: true, force: true });
  }
});

test('check config declares browser-smoke as a full-only step with a browser prerequisite', () => {
  const confPath = path.join(__dirname, '..', 'check.conf');
  const lines = fs.readFileSync(confPath, 'utf8').split(/\r?\n/);
  const smokeLine = lines.find((line) => /^browser-smoke:/.test(line));
  assert.ok(smokeLine, 'browser-smoke adımı check.conf içinde olmalı');
  assert.doesNotMatch(smokeLine, /\[fast\]/, 'browser-smoke fast etiketli olmamalı');
  assert.match(smokeLine, /^browser-smoke: node scripts\/visual\/smoke\.js$/);
  assert.ok(
    lines.includes('requires browser-smoke: node scripts/visual/smoke.js --check'),
    'requires browser-smoke satırı olmalı'
  );
  assert.ok(
    lines.includes('visual-harness [fast]: node --test "scripts/visual/*.test.js"'),
    'visual-harness adımı scripts/visual/*.test.js seçicisini kullanmalı'
  );
  const buildIndex = lines.findIndex((line) => /^frontend-build:/.test(line));
  const smokeIndex = lines.indexOf(smokeLine);
  assert.ok(buildIndex >= 0 && smokeIndex > buildIndex, 'browser-smoke frontend-build sonrasında olmalı');
});
