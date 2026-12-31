'use strict';

// Tarayıcı smoke adımı (spec 0037): 8 kritik akış × 3 viewport = 24 koşu.
// Derlenmiş frontend/dist'i mock-server stub API'siyle gerçek headless Edge'de açar;
// her koşuda yatay taşma olmadığını, beklenen içeriğin görünür olduğunu ve temel
// etkileşimin sonuç ürettiğini doğrular. Görüntü üretmez, repoya çıktı yazmaz.

const { spawn, spawnSync } = require('node:child_process');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');

const { smokeRuns } = require('./smoke-catalog');
const { evaluateRun } = require('./smoke-rules');
const { createVisualServer } = require('./mock-server');
const { resolveEdgePath, MEASURE_EXPRESSION } = require('./capture');

const REPO_ROOT = path.resolve(__dirname, '..', '..');
const DEFAULT_DIST = path.join(REPO_ROOT, 'frontend', 'dist');
const MARKER_TIMEOUT_MS = 15000;
const STEP_TIMEOUT_MS = 10000;
const POLL_INTERVAL_MS = 100;

const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

function parseArgs(argv) {
  const parsed = { only: undefined, edge: undefined, dist: undefined, check: false, help: false };
  for (let index = 0; index < argv.length; index++) {
    const arg = argv[index];
    if (arg === '--help' || arg === '-h') {
      parsed.help = true;
    } else if (arg === '--check') {
      parsed.check = true;
    } else if (arg === '--only' || arg === '--edge' || arg === '--dist') {
      const value = argv[index + 1];
      if (value === undefined || value.startsWith('--')) {
        throw new Error(`Eksik değer: ${arg}`);
      }
      parsed[arg.slice(2)] = value;
      index++;
    } else {
      throw new Error(`Bilinmeyen argüman: ${arg}`);
    }
  }
  return parsed;
}

function selectRuns(only) {
  const all = smokeRuns();
  if (only === undefined) {
    return all;
  }
  const wanted = only
    .split(',')
    .map((item) => item.trim())
    .filter(Boolean);
  if (wanted.length === 0) {
    throw new Error('--only için en az bir akış adı gerekli.');
  }
  const selected = [];
  for (const item of wanted) {
    const byFlow = all.filter((run) => run.flow.id === item);
    const hits = byFlow.length > 0 ? byFlow : all.filter((run) => run.runId === item);
    if (hits.length === 0) {
      const flowIds = [...new Set(all.map((run) => run.flow.id))];
      throw new Error(`Bilinmeyen akış: ${item}. Geçerli akışlar: ${flowIds.join(', ')}`);
    }
    selected.push(...hits);
  }
  return selected;
}

function removeDirWithRetry(dir) {
  return (async () => {
    for (let attempt = 0; attempt < 15; attempt++) {
      try {
        fs.rmSync(dir, { recursive: true, force: true });
        if (!fs.existsSync(dir)) {
          return;
        }
      } catch {
        // Windows profili kısa süre kilitli kalabilir; tekrar denenir.
      }
      await sleep(300);
    }
  })().catch(() => {});
}

function terminateEdge(edge) {
  if (!edge || !edge.pid) {
    return;
  }
  if (process.platform === 'win32') {
    // Windows'ta edge.kill() yalnız ana süreci sonlandırır; alt süreçler profili kilitler.
    const result = spawnSync('taskkill', ['/PID', String(edge.pid), '/T', '/F'], { stdio: 'ignore' });
    if (result.status === 0 || result.status === 128) {
      return;
    }
  }
  try {
    edge.kill('SIGKILL');
  } catch {
    // yok say
  }
}

// Edge `--remote-debugging-port=0` ile boş bir port seçip gerçek uç noktayı
// profil dizinindeki DevToolsActivePort dosyasına yazar (satır 1: port,
// satır 2: WebSocket yolu). Sabit port seçip kapatma yarışı yoktur.
function readDevToolsEndpoint(profileDir) {
  const file = path.join(profileDir, 'DevToolsActivePort');
  try {
    const lines = fs
      .readFileSync(file, 'utf8')
      .split(/\r?\n/)
      .map((line) => line.trim())
      .filter(Boolean);
    if (lines.length < 2) {
      return null;
    }
    const port = Number(lines[0]);
    const wsPath = lines[1];
    if (!Number.isInteger(port) || port <= 0 || !wsPath.startsWith('/')) {
      return null;
    }
    return { port, wsPath };
  } catch {
    return null;
  }
}

async function waitForDevTools(profileDir, isExited, options = {}) {
  const attempts = options.attempts === undefined ? 120 : options.attempts;
  const intervalMs = options.intervalMs === undefined ? 500 : options.intervalMs;
  const wait = options.sleep === undefined ? sleep : options.sleep;
  const readEndpoint = options.readEndpoint === undefined ? readDevToolsEndpoint : options.readEndpoint;
  for (let index = 0; index < attempts; index++) {
    const endpoint = readEndpoint(profileDir);
    if (endpoint) {
      return endpoint;
    }
    if (isExited()) {
      return null;
    }
    // Son yoklamadan sonra uyumadan null döner; uç nokta gelmezse sınır ~59.5 sn.
    if (index < attempts - 1) {
      await wait(intervalMs);
    }
  }
  return null;
}

// Headless Edge başlatma argümanları. Linux (CI) ortamında sandbox kısıtı
// başlatmayı engelleyebilir; yalnız test tarayıcısı için --no-sandbox eklenir
// (KS_EDGE_NO_SANDBOX=1 diğer platformlarda da açar). Ürün davranışı değişmez.
function edgeLaunchArgs({ profileDir, platform = process.platform, env = process.env }) {
  const args = [
    '--headless=new',
    '--remote-debugging-port=0',
    `--user-data-dir=${profileDir}`,
    '--no-first-run',
    '--no-default-browser-check',
    '--disable-gpu',
    '--autoplay-policy=no-user-gesture-required',
    '--edge-skip-compat-layer-relaunch'
  ];
  if (platform === 'linux' || env.KS_EDGE_NO_SANDBOX === '1') {
    args.push('--no-sandbox');
  }
  if (platform === 'linux') {
    args.push('--disable-dev-shm-usage');
  }
  args.push('about:blank');
  return args;
}

// "Sesi aç" determinizmi: otomatik oynatma reddi. play() belgede click olayı
// (capture fazında) görülene kadar NotAllowedError ile reddeder; React onClick
// capture dinleyicisinden sonra çalışır ve bayrak dönmüş olur. Edge
// --autoplay-policy=no-user-gesture-required ile başlatıldığından tıklama
// sonrası gerçek play() çözülür.
const MEDIA_PRELOAD_SOURCE = `(() => {
  const originalPlay = HTMLMediaElement.prototype.play;
  let allowPlay = false;
  document.addEventListener('click', () => { allowPlay = true; }, true);
  HTMLMediaElement.prototype.play = function () {
    if (!allowPlay) {
      return Promise.reject(new DOMException('blocked', 'NotAllowedError'));
    }
    return originalPlay.apply(this, arguments);
  };
})();`;

function markerExpression(marker) {
  if (marker.text !== undefined) {
    const wanted = JSON.stringify(marker.text);
    return `(() => {
      if (!document.body || !(document.body.innerText || '').includes(${wanted})) return false;
      for (const el of document.querySelectorAll('body *')) {
        if (!(el.textContent || '').includes(${wanted})) continue;
        const r = el.getBoundingClientRect();
        const s = window.getComputedStyle(el);
        if (r.width > 0 && r.height > 0 && s.visibility !== 'hidden' && s.display !== 'none' && parseFloat(s.opacity || '1') > 0) return true;
      }
      return false;
    })()`;
  }
  return `(() => {
    const el = document.querySelector(${JSON.stringify(marker.selector)});
    if (!el) return false;
    const r = el.getBoundingClientRect();
    const s = window.getComputedStyle(el);
    return r.width > 0 && r.height > 0 && s.visibility !== 'hidden' && s.display !== 'none' && parseFloat(s.opacity || '1') > 0;
  })()`;
}

const EXPECT_ABSENT_EXPRESSION = (text) =>
  `(() => !(document.body ? (document.body.innerText || '') : '').includes(${JSON.stringify(text)}))()`;

const INTERACTIVE_CONTROLS_EXPRESSION = `(() => {
  const out = [];
  for (const el of document.querySelectorAll('button, a, input, select, textarea, [role="button"]')) {
    const r = el.getBoundingClientRect();
    const s = window.getComputedStyle(el);
    if (r.width > 0 && r.height > 0 && s.visibility !== 'hidden' && s.display !== 'none' && !el.disabled) {
      out.push(el.tagName + '|' + ((el.textContent || el.getAttribute('aria-label') || '').trim().replace(/\\s+/g, ' ').slice(0, 40)));
    }
  }
  return out;
})()`;

function fillExpression(step) {
  return `(() => {
    const wanted = ${JSON.stringify(step.label)};
    const labels = Array.from(document.querySelectorAll('label'));
    const label = labels.find((entry) => (entry.textContent || '').replace(/\\s+/g, ' ').includes(wanted));
    if (!label) return { ok: false, detail: 'etiket bulunamadı' };
    const control = label.control || label.querySelector('input, textarea, select');
    if (!control) return { ok: false, detail: 'etiket girdisi yok' };
    const r = control.getBoundingClientRect();
    const s = window.getComputedStyle(control);
    if (r.width <= 0 || r.height <= 0 || s.visibility === 'hidden' || s.display === 'none') return { ok: false, detail: 'alan görünür değil' };
    if (control.disabled || control.readOnly) return { ok: false, detail: 'alan etkin değil' };
    const proto = control.tagName === 'TEXTAREA' ? HTMLTextAreaElement.prototype : HTMLInputElement.prototype;
    Object.getOwnPropertyDescriptor(proto, 'value').set.call(control, ${JSON.stringify(step.value)});
    control.dispatchEvent(new Event('input', { bubbles: true }));
    return { ok: true, detail: '' };
  })()`;
}

function checkExpression(step) {
  return `(() => {
    const wanted = ${JSON.stringify(step.label)};
    const labels = Array.from(document.querySelectorAll('label'));
    const label = labels.find((entry) => (entry.textContent || '').replace(/\\s+/g, ' ').includes(wanted));
    if (!label) return { ok: false, detail: 'etiket bulunamadı' };
    const control = label.control || label.querySelector('input');
    if (!control) return { ok: false, detail: 'seçim girdisi yok' };
    const r = control.getBoundingClientRect();
    const s = window.getComputedStyle(control);
    if (r.width <= 0 || r.height <= 0 || s.visibility === 'hidden' || s.display === 'none') return { ok: false, detail: 'seçim görünür değil' };
    if (control.disabled) return { ok: false, detail: 'seçim etkin değil' };
    if (!control.checked) control.click();
    return { ok: control.checked, detail: control.checked ? '' : 'seçim işaretlenmedi' };
  })()`;
}

function clickExpression(step) {
  return `(() => {
    const wanted = ${JSON.stringify(step.text)};
    const candidates = Array.from(document.querySelectorAll('button, a, [role="button"]'));
    const hit = candidates.find((el) => {
      const r = el.getBoundingClientRect();
      const s = window.getComputedStyle(el);
      return (el.textContent || '').replace(/\\s+/g, ' ').includes(wanted) &&
        r.width > 0 && r.height > 0 && s.visibility !== 'hidden' && s.display !== 'none';
    });
    if (!hit) return { ok: false, detail: 'görünür düğme bulunamadı' };
    if (hit.disabled || hit.getAttribute('aria-disabled') === 'true') return { ok: false, detail: 'düğme etkin değil' };
    hit.click();
    return { ok: true, detail: '' };
  })()`;
}

async function waitFor(evaluate, sessionId, expression, timeoutMs) {
  const started = Date.now();
  for (;;) {
    let value;
    try {
      value = await evaluate(sessionId, expression);
    } catch {
      value = undefined;
    }
    if (value) {
      return true;
    }
    if (Date.now() - started >= timeoutMs) {
      return false;
    }
    await sleep(POLL_INTERVAL_MS);
  }
}

async function runStep(evaluate, sessionId, step) {
  if (step.type === 'expectText') {
    const ok = await waitFor(evaluate, sessionId, markerExpression({ text: step.text }), STEP_TIMEOUT_MS);
    return { step, ok, detail: ok ? '' : 'beklenen metin görünmedi' };
  }
  if (step.type === 'expectAbsent') {
    const ok = await waitFor(evaluate, sessionId, EXPECT_ABSENT_EXPRESSION(step.text), STEP_TIMEOUT_MS);
    return { step, ok, detail: ok ? '' : 'metin hâlâ görünür' };
  }
  let expression;
  if (step.type === 'fill') {
    expression = fillExpression(step);
  } else if (step.type === 'check') {
    expression = checkExpression(step);
  } else if (step.type === 'click') {
    expression = clickExpression(step);
  } else {
    return { step, ok: false, detail: 'bilinmeyen adım' };
  }
  let result;
  try {
    result = await evaluate(sessionId, expression);
  } catch (error) {
    result = { ok: false, detail: error && error.message ? error.message : 'değerlendirme hatası' };
  }
  if (!result || typeof result.ok !== 'boolean') {
    return { step, ok: false, detail: 'adım sonucu okunamadı' };
  }
  return { step, ok: result.ok, detail: result.detail || '' };
}

// Node 22+ (global WebSocket) hem --check ön koşulunda hem koşuda aranır (B-49): eski Node'da
// ön koşul geçip adım çalışma anında kırmızıya dönmesin.
function ensureWebSocketSupport(webSocket = globalThis.WebSocket) {
  if (typeof webSocket === 'undefined') {
    throw new Error('Node 22+ gerekli: global WebSocket yok.');
  }
}

async function run(options) {
  ensureWebSocketSupport();
  const selected = selectRuns(options.only);
  const edgePath = resolveEdgePath(options.edge, process.env);
  const distDir = path.resolve(options.dist || DEFAULT_DIST);
  if (!fs.existsSync(path.join(distDir, 'index.html'))) {
    throw new Error(
      `frontend/dist bulunamadı (index.html yok): ${distDir}. Önce "npm --prefix frontend run build" çalıştırın.`
    );
  }

  const serverInstance = createVisualServer({ distDir });
  await new Promise((resolve, reject) => {
    serverInstance.server.once('error', reject);
    serverInstance.server.listen(0, '127.0.0.1', resolve);
  });
  const { port: httpPort } = serverInstance.server.address();
  const baseUrl = `http://127.0.0.1:${httpPort}`;

  const profileDir = fs.mkdtempSync(path.join(os.tmpdir(), 'ks-smoke-profile-'));
  const edgeArgs = edgeLaunchArgs({ profileDir });
  let edgeStderr = '';
  let edgeExit = '';
  let edgeExited = false;
  const edge = spawn(edgePath, edgeArgs, { stdio: ['ignore', 'ignore', 'pipe'] });
  if (edge.stderr) {
    edge.stderr.on('data', (chunk) => {
      // dbus gürültüsü Linux CI'da her satırı doldurur; tanılamada elenir.
      const lines = chunk
        .toString('utf8')
        .split(/\r?\n/)
        .filter((line) => line.trim() && !/dbus|Failed to connect to the bus/i.test(line));
      if (lines.length > 0) {
        edgeStderr = `${edgeStderr}${lines.join('\n')}\n`.slice(-2000);
      }
    });
  }
  edge.on('error', (error) => {
    edgeExited = true;
    edgeExit = `başlatma hatası: ${error && error.message ? error.message : error}`;
  });
  edge.on('exit', (code, signal) => {
    edgeExited = true;
    if (!edgeExit) {
      edgeExit = `Edge çıkış kodu ${code}${signal ? ` (${signal})` : ''}`;
    }
  });

  let ws = null;
  const failures = [];
  try {
    const endpoint = await waitForDevTools(profileDir, () => edgeExited);
    if (!endpoint) {
      const details = [edgeExit, edgeStderr.trim()].filter(Boolean).join(' — ');
      throw new Error(
        `Edge hata ayıklama uç noktasına ulaşılamadı.${details ? ` (${details})` : ''}`
      );
    }
    ws = new WebSocket(`ws://127.0.0.1:${endpoint.port}${endpoint.wsPath}`);
    await new Promise((resolve, reject) => {
      ws.onopen = resolve;
      ws.onerror = () => reject(new Error('CDP WebSocket bağlantısı kurulamadı.'));
    });
    let messageId = 0;
    const pending = new Map();
    const rejectPending = (reason) => {
      for (const entry of pending.values()) {
        clearTimeout(entry.timer);
        entry.reject(new Error(reason));
      }
      pending.clear();
    };
    ws.onmessage = (event) => {
      const message = JSON.parse(event.data);
      if (message.id && pending.has(message.id)) {
        const entry = pending.get(message.id);
        pending.delete(message.id);
        clearTimeout(entry.timer);
        if (message.error) {
          entry.reject(new Error(`CDP hatası: ${message.error.message || JSON.stringify(message.error)}`));
        } else {
          entry.resolve(message);
        }
      }
    };
    ws.onclose = () => rejectPending('CDP bağlantısı kapandı.');
    ws.onerror = () => rejectPending('CDP bağlantı hatası.');
    const send = (method, params, sessionId) =>
      new Promise((resolve, reject) => {
        const id = ++messageId;
        const timer = setTimeout(() => {
          if (pending.has(id)) {
            pending.delete(id);
            reject(new Error(`CDP komutu zaman aşımı: ${method}`));
          }
        }, 30000);
        pending.set(id, { resolve, reject, timer });
        try {
          ws.send(JSON.stringify({ id, method, params: params || {}, sessionId }));
        } catch (error) {
          clearTimeout(timer);
          pending.delete(id);
          reject(error);
        }
      });
    const evaluate = async (sessionId, expression) => {
      const message = await send('Runtime.evaluate', { expression, returnByValue: true }, sessionId);
      return message.result && message.result.result ? message.result.result.value : undefined;
    };

    for (const run of selected) {
      const { flow, viewport } = run;
      const query = new URLSearchParams({ scenario: flow.state, role: flow.role });
      const stateResponse = await fetch(`${baseUrl}/__set?${query.toString()}`);
      if (stateResponse.status !== 200) {
        failures.push(`${run.runId}: senaryo durumu ayarlanamadı (${stateResponse.status})`);
        continue;
      }

      const contextResult = await send('Target.createBrowserContext', {});
      const browserContextId = contextResult.result && contextResult.result.browserContextId;
      if (!browserContextId) {
        failures.push(`${run.runId}: tarayıcı bağlamı açılamadı`);
        continue;
      }
      let targetId = null;
      let sessionId = null;
      try {
        const target = await send('Target.createTarget', { url: 'about:blank', browserContextId });
        targetId = target.result && target.result.targetId;
        if (!targetId) {
          failures.push(`${run.runId}: hedef sekme açılamadı`);
          continue;
        }
        const attached = await send('Target.attachToTarget', { targetId, flatten: true });
        sessionId = attached.result && attached.result.sessionId;
        if (!sessionId) {
          failures.push(`${run.runId}: hedefe bağlanılamadı`);
          continue;
        }
        await send('Page.enable', {}, sessionId);
        await send('Runtime.enable', {}, sessionId);
        await send(
          'Emulation.setDeviceMetricsOverride',
          {
            width: viewport.width,
            height: viewport.height,
            deviceScaleFactor: 1,
            mobile: Boolean(viewport.mobile)
          },
          sessionId
        );
        await send(
          'Page.addScriptToEvaluateOnNewDocument',
          { source: 'Date.now = () => Date.UTC(2026, 11, 29, 9, 0, 0);' },
          sessionId
        );
        if (flow.media) {
          await send(
            'Page.addScriptToEvaluateOnNewDocument',
            { source: MEDIA_PRELOAD_SOURCE },
            sessionId
          );
        }
        await send('Page.navigate', { url: `${baseUrl}${flow.url}` }, sessionId);

        const markers = [];
        for (const marker of flow.markers) {
          const found = await waitFor(evaluate, sessionId, markerExpression(marker), MARKER_TIMEOUT_MS);
          markers.push({ marker, found });
        }
        const initialMetrics = await evaluate(sessionId, MEASURE_EXPRESSION);

        const stepResults = [];
        for (const step of flow.steps || []) {
          stepResults.push(await runStep(evaluate, sessionId, step));
        }

        const finalMetrics = await evaluate(sessionId, MEASURE_EXPRESSION);
        let interactiveControls = [];
        if (!flow.interactive) {
          const value = await evaluate(sessionId, INTERACTIVE_CONTROLS_EXPRESSION);
          interactiveControls = Array.isArray(value) ? value : [];
        }

        const result = evaluateRun(run, {
          overflows: [
            { label: 'başlangıç', metrics: initialMetrics },
            { label: 'son', metrics: finalMetrics }
          ],
          markers,
          steps: stepResults,
          interactiveControls
        });
        if (result.ok) {
          console.log(
            `PASS ${run.runId} iw=${initialMetrics.iw} sw=${initialMetrics.sw} son_sw=${finalMetrics.sw}`
          );
        } else {
          for (const failure of result.failures) {
            console.error(`FAIL ${failure}`);
          }
          failures.push(...result.failures);
        }
      } catch (error) {
        const detail = error && error.message ? error.message : String(error);
        const failure = `${run.runId}: ${detail}`;
        console.error(`FAIL ${failure}`);
        failures.push(failure);
      } finally {
        if (targetId) {
          await send('Target.closeTarget', { targetId }).catch(() => {});
        }
        await send('Target.disposeBrowserContext', { browserContextId }).catch(() => {});
      }
    }
  } finally {
    try {
      if (ws) {
        ws.close();
      }
    } catch {
      // yok say
    }
    terminateEdge(edge);
    await serverInstance.close().catch(() => {});
    await removeDirWithRetry(profileDir);
  }

  if (failures.length > 0) {
    throw new Error(`Tarayıcı smoke ${failures.length} hatayla bitti (${selected.length} koşu).`);
  }
  console.log(`OK ${selected.length} koşu — tarayıcı smoke yeşil.`);
}

if (require.main === module) {
  (async () => {
    try {
      const args = parseArgs(process.argv.slice(2));
      if (args.help) {
        console.log(
          'Kullanım: node scripts/visual/smoke.js [--only J-1,J-4] [--edge <msedge yolu>] [--dist <dizin>] | --check'
        );
        return;
      }
      if (args.check) {
        ensureWebSocketSupport();
        const edgePath = resolveEdgePath(args.edge, process.env);
        console.log(`ok tarayıcı: ${edgePath}`);
        return;
      }
      await run(args);
    } catch (error) {
      console.error(`ERR ${error && error.message ? error.message : error}`);
      process.exitCode = 1;
    }
  })();
}

module.exports = {
  parseArgs,
  selectRuns,
  edgeLaunchArgs,
  readDevToolsEndpoint,
  waitForDevTools,
  ensureWebSocketSupport
};
