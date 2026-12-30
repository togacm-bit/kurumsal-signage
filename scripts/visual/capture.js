'use strict';

const { spawn, spawnSync } = require('node:child_process');
const fs = require('node:fs');
const http = require('node:http');
const net = require('node:net');
const os = require('node:os');
const path = require('node:path');

const { scenarios } = require('./scenarios');
const { createVisualServer } = require('./mock-server');

const REPO_ROOT = path.resolve(__dirname, '..', '..');
const MEASURE_EXPRESSION =
  "(() => { const iw = window.innerWidth; const sw = document.scrollingElement.scrollWidth; const offenders = []; for (const el of document.querySelectorAll('body *')) { const r = el.getBoundingClientRect(); if (r.right > iw + 1 && r.width > 0 && r.height > 0) offenders.push(el.tagName + '|' + ((el.getAttribute('data-testid') || el.className || '') + '').toString().slice(0, 40) + ' right=' + Math.round(r.right) + ' w=' + Math.round(r.width)); } return { iw: iw, sw: sw, overflow: sw > iw + 1, offenders: offenders.slice(0, 12) }; })()";

const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

function realPathForTarget(target) {
  const absolute = path.resolve(target);
  if (fs.existsSync(absolute)) {
    return fs.realpathSync(absolute);
  }
  const missing = [];
  let current = absolute;
  while (!fs.existsSync(current)) {
    missing.unshift(path.basename(current));
    const parent = path.dirname(current);
    if (parent === current) {
      break;
    }
    current = parent;
  }
  const base = fs.realpathSync(current);
  return path.join(base, ...missing);
}

function isInside(parent, child) {
  const relative = path.relative(parent, child);
  return relative === '' || (!relative.startsWith('..') && !path.isAbsolute(relative));
}

function resolveOutputDir(outArg, repoRoot, tmpDir) {
  const repoReal = realPathForTarget(repoRoot || REPO_ROOT);
  if (!outArg) {
    const stamp = new Date().toISOString().replace(/[:.]/g, '-');
    const dir = path.join(tmpDir || os.tmpdir(), `ks-visual-${stamp}`);
    fs.mkdirSync(dir, { recursive: true });
    return dir;
  }
  const targetReal = realPathForTarget(outArg);
  if (isInside(repoReal, targetReal)) {
    throw new Error(`Çıktı dizini depo içinde olamaz: ${outArg}. Depo dışında bir geçici dizin verin.`);
  }
  fs.mkdirSync(path.resolve(outArg), { recursive: true });
  return path.resolve(outArg);
}

function defaultEdgeCandidates() {
  if (process.platform === 'win32') {
    const programFiles = process.env['ProgramFiles'] || 'C:\\Program Files';
    const programFilesX86 = process.env['ProgramFiles(x86)'] || 'C:\\Program Files (x86)';
    const localAppData = process.env['LOCALAPPDATA'] || '';
    return [
      path.join(programFilesX86, 'Microsoft', 'Edge', 'Application', 'msedge.exe'),
      path.join(programFiles, 'Microsoft', 'Edge', 'Application', 'msedge.exe'),
      localAppData ? path.join(localAppData, 'Microsoft', 'Edge', 'Application', 'msedge.exe') : ''
    ].filter(Boolean);
  }
  if (process.platform === 'darwin') {
    return ['/Applications/Microsoft Edge.app/Contents/MacOS/Microsoft Edge'];
  }
  return ['/usr/bin/microsoft-edge', '/usr/bin/microsoft-edge-stable', '/opt/microsoft/msedge/msedge'];
}

function resolveEdgePath(explicit, env, candidates) {
  if (explicit) {
    if (fs.existsSync(explicit)) {
      return explicit;
    }
    throw new Error(`Edge bulunamadı: ${explicit}`);
  }
  const fromEnv = env && env.EDGE_PATH;
  if (fromEnv) {
    if (fs.existsSync(fromEnv)) {
      return fromEnv;
    }
    throw new Error(`Edge bulunamadı: ${fromEnv}`);
  }
  const list = Array.isArray(candidates) ? candidates : defaultEdgeCandidates();
  for (const candidate of list) {
    if (candidate && fs.existsSync(candidate)) {
      return candidate;
    }
  }
  throw new Error(
    `Edge bulunamadı: bilinen yollar denendi (${list.join(', ') || 'yok'}). --edge veya EDGE_PATH ile yol verin.`
  );
}

function parseArgs(argv) {
  const parsed = { out: undefined, only: undefined, edge: undefined, help: false };
  for (let index = 0; index < argv.length; index++) {
    const arg = argv[index];
    if (arg === '--help' || arg === '-h') {
      parsed.help = true;
    } else if (arg === '--out' || arg === '--only' || arg === '--edge') {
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

function selectScenarios(only) {
  if (only === undefined) {
    return scenarios;
  }
  const wanted = only
    .split(',')
    .map((item) => item.trim())
    .filter(Boolean);
  if (wanted.length === 0) {
    throw new Error('--only için en az bir senaryo adı gerekli.');
  }
  const byName = new Map(scenarios.map((scenario) => [scenario.name, scenario]));
  const selected = [];
  for (const name of wanted) {
    const scenario = byName.get(name);
    if (!scenario) {
      throw new Error(`Bilinmeyen senaryo: ${name}. Geçerli adlar: ${scenarios.map((s) => s.name).join(', ')}`);
    }
    selected.push(scenario);
  }
  return selected;
}

function httpGet(url) {
  return new Promise((resolve, reject) => {
    http
      .get(url, (response) => {
        let body = '';
        response.on('data', (chunk) => {
          body += chunk;
        });
        response.on('end', () => {
          resolve({ status: response.statusCode, body });
        });
      })
      .on('error', reject);
  });
}

function getFreePort() {
  return new Promise((resolve, reject) => {
    const probe = net.createServer();
    probe.on('error', reject);
    probe.listen(0, '127.0.0.1', () => {
      const { port } = probe.address();
      probe.close(() => resolve(port));
    });
  });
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
    // Windows'ta edge.kill() yalnız ana süreci sonlandırır; GPU/renderer çocukları yaşamaya
    // devam edip profili kilitler. /T tüm süreç ağacını kapatır.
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

async function waitForDebugger(port, attempts = 40) {
  for (let index = 0; index < attempts; index++) {
    try {
      const response = await httpGet(`http://127.0.0.1:${port}/json/version`);
      return JSON.parse(response.body);
    } catch {
      await sleep(500);
    }
  }
  return null;
}

async function run(options) {
  if (typeof WebSocket === 'undefined') {
    throw new Error('Node 22+ gerekli: global WebSocket yok.');
  }
  const selected = selectScenarios(options.only);
  const outDir = resolveOutputDir(options.out, REPO_ROOT, os.tmpdir());
  const edgePath = resolveEdgePath(options.edge, process.env);

  const serverInstance = createVisualServer({});
  await new Promise((resolve, reject) => {
    serverInstance.server.once('error', reject);
    serverInstance.server.listen(0, '127.0.0.1', resolve);
  });
  const { port: httpPort } = serverInstance.server.address();
  const baseUrl = `http://127.0.0.1:${httpPort}`;

  const debugPort = await getFreePort();
  const profileDir = fs.mkdtempSync(path.join(os.tmpdir(), 'ks-visual-profile-'));
  const edge = spawn(
    edgePath,
    [
      '--headless=new',
      `--remote-debugging-port=${debugPort}`,
      `--user-data-dir=${profileDir}`,
      '--no-first-run',
      '--no-default-browser-check',
      '--disable-gpu',
      '--autoplay-policy=no-user-gesture-required',
      '--edge-skip-compat-layer-relaunch',
      'about:blank'
    ],
    { stdio: 'ignore' }
  );

  let ws = null;
  const failures = [];
  try {
    const version = await waitForDebugger(debugPort);
    if (!version || !version.webSocketDebuggerUrl) {
      throw new Error('Edge hata ayıklama uç noktasına ulaşılamadı.');
    }
    ws = new WebSocket(version.webSocketDebuggerUrl);
    await new Promise((resolve, reject) => {
      ws.onopen = resolve;
      ws.onerror = () => reject(new Error('CDP WebSocket bağlantısı kurulamadı.'));
    });
    let messageId = 0;
    const pending = new Map();
    let events = [];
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
      } else if (message.method) {
        events.push(message);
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

    for (const scenario of selected) {
      const query = new URLSearchParams({ scenario: scenario.state, role: scenario.role });
      if (scenario.title) query.set('title', scenario.title);
      if (scenario.body) query.set('body', scenario.body);
      const stateResponse = await httpGet(`${baseUrl}/__set?${query.toString()}`);
      if (stateResponse.status !== 200) {
        throw new Error(`Senaryo durumu ayarlanamadı: ${scenario.name} (${stateResponse.status})`);
      }

      const target = await send('Target.createTarget', { url: 'about:blank' });
      const targetId = target.result && target.result.targetId;
      if (!targetId) {
        throw new Error(`Hedef sekme açılamadı: ${scenario.name}`);
      }
      const attached = await send('Target.attachToTarget', { targetId, flatten: true });
      const sessionId = attached.result && attached.result.sessionId;
      events = [];
      await send('Page.enable', {}, sessionId);
      await send('Runtime.enable', {}, sessionId);
      await send(
        'Emulation.setDeviceMetricsOverride',
        {
          width: scenario.width,
          height: scenario.height,
          deviceScaleFactor: 1,
          mobile: Boolean(scenario.mobile)
        },
        sessionId
      );
      // Deterministik ekran görüntüsü: duvar saati sabit (signage saati) ve gerekiyorsa ses reddi.
      await send(
        'Page.addScriptToEvaluateOnNewDocument',
        { source: 'Date.now = () => Date.UTC(2026, 11, 29, 9, 0, 0);' },
        sessionId
      );
      if (scenario.media && scenario.media.audioBlocked) {
        // Deterministik "Sesi aç": otomatik oynatma reddi tarayıcı politikasına bağlı kalmasın.
        await send(
          'Page.addScriptToEvaluateOnNewDocument',
          {
            source:
              "HTMLMediaElement.prototype.play = function () { return Promise.reject(new DOMException('blocked', 'NotAllowedError')); };"
          },
          sessionId
        );
      }
      await send('Page.navigate', { url: `${baseUrl}${scenario.url}` }, sessionId);
      const started = Date.now();
      while (
        Date.now() - started < 15000 &&
        !events.some((event) => event.method === 'Page.loadEventFired' && event.sessionId === sessionId)
      ) {
        await sleep(100);
      }
      await sleep(1800);

      if (scenario.action && scenario.action.clickText) {
        const clickExpression = `(() => { const wanted = ${JSON.stringify(scenario.action.clickText)}; const buttons = Array.from(document.querySelectorAll('button')); const hit = buttons.find((button) => (button.textContent || '').trim().includes(wanted)); if (!hit) return false; hit.click(); return true; })()`;
        const clicked = await evaluate(sessionId, clickExpression);
        if (!clicked) {
          failures.push(`${scenario.name}: tıklanacak düğme bulunamadı (${scenario.action.clickText})`);
        }
        await sleep(800);
      }
      if (scenario.scrollTo) {
        const scrollExpression = `(() => { const node = document.querySelector(${JSON.stringify(scenario.scrollTo)}); if (!node) return false; node.scrollIntoView({ block: 'start' }); return true; })()`;
        const scrolled = await evaluate(sessionId, scrollExpression);
        if (!scrolled) {
          failures.push(`${scenario.name}: kaydırılacak öğe bulunamadı (${scenario.scrollTo})`);
        }
        await sleep(200);
      }

      const shot = await send('Page.captureScreenshot', { format: 'png' }, sessionId);
      const image = shot.result && shot.result.data;
      if (!image) {
        failures.push(`${scenario.name}: ekran görüntüsü alınamadı`);
      } else {
        fs.writeFileSync(path.join(outDir, `${scenario.name}.png`), Buffer.from(image, 'base64'));
      }
      const text = (await evaluate(sessionId, 'document.body.innerText.slice(0, 1200)')) || '';
      const flatText = text.replace(/\s+/g, ' ').trim();
      console.log(`TEXT ${scenario.name} | ${flatText.slice(0, 220)}`);
      if (scenario.expectedText && !flatText.includes(scenario.expectedText)) {
        failures.push(`${scenario.name}: beklenen metin yok (${scenario.expectedText})`);
      }
      if (scenario.measure) {
        const metrics = await evaluate(sessionId, MEASURE_EXPRESSION);
        console.log(`MEASURE ${scenario.name} ${JSON.stringify(metrics)}`);
      }
      await send('Target.closeTarget', { targetId });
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
    for (const failure of failures) {
      console.error(`ERR ${failure}`);
    }
    throw new Error(`Görsel yakalama ${failures.length} hatayla bitti.`);
  }
  console.log(`OK ${selected.length} senaryo → ${outDir}`);
}

if (require.main === module) {
  (async () => {
    try {
      const args = parseArgs(process.argv.slice(2));
      if (args.help) {
        console.log(
          'Kullanım: node scripts/visual/capture.js [--only ad1,ad2] [--out <repo dışı dizin>] [--edge <msedge yolu>]'
        );
        return;
      }
      await run(args);
    } catch (error) {
      console.error(`ERR ${error && error.message ? error.message : error}`);
      process.exitCode = 1;
    }
  })();
}

module.exports = { resolveOutputDir, resolveEdgePath, parseArgs, selectScenarios, MEASURE_EXPRESSION };
