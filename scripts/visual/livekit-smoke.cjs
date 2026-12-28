'use strict';

/**
 * Yerel LiveKit duman testi (spec 0035, ADR 0002; check dışında, tekrarlanabilir):
 * Docker'da livekit/livekit-server:v1.9.11 başlatır, backend LiveKitTokenSigner ile aynı
 * biçimde HS256 oda jetonları üretir, Edge'yi sahte kamera/mikrofonla iki sayfa açarak
 * eğitmen yayını ve izleyici aboneliğini (video+ses) doğrular.
 *
 * Kullanım: node scripts/visual/livekit-smoke.cjs [--edge <msedge yolu>]
 */

const crypto = require('node:crypto');
const fs = require('node:fs');
const http = require('node:http');
const os = require('node:os');
const path = require('node:path');
const { spawn, spawnSync } = require('node:child_process');

const CONTAINER = 'ks-livekit-smoke';
const LIVEKIT_IMAGE = 'livekit/livekit-server:v1.9.11';
const API_KEY = 'devkey';
const API_SECRET = 'secret';
const ROOM = 'training-smoke-room';
const FLOOR_ROOM = 'training-smoke-room-floor';
const LIVEKIT_WS = 'ws://127.0.0.1:7880';
const LIVEKIT_HTTP = 'http://127.0.0.1:7880';
const CLIENT_MODULE = path.resolve(
  __dirname,
  '..',
  '..',
  'frontend',
  'node_modules',
  'livekit-client',
  'dist',
  'livekit-client.esm.mjs'
);

function base64Url(input) {
  return Buffer.from(input).toString('base64url');
}

function signToken(role, room = ROOM) {
  const now = Math.floor(Date.now() / 1000);
  const header = { alg: 'HS256', typ: 'JWT' };
  const isFloor = room === FLOOR_ROOM;
  const canPublish = isFloor ? role === 'viewer' : role === 'trainer';
  const canSubscribe = !canPublish;
  const video = {
    room,
    roomJoin: true,
    canPublish,
    canSubscribe,
    canPublishData: false,
    ...(canPublish ? { canPublishSources: ['camera', 'microphone'] } : {})
  };
  const payload = {
    iss: API_KEY,
    sub: role === 'trainer' ? 'user-trainer-smoke' : 'user-viewer-smoke',
    name: role === 'trainer' ? 'Eğitmen Duman' : 'İzleyici Duman',
    nbf: now - 5,
    exp: now + 120,
    video
  };
  const unsigned = `${base64Url(JSON.stringify(header))}.${base64Url(JSON.stringify(payload))}`;
  const signature = crypto.createHmac('sha256', API_SECRET).update(unsigned).digest('base64url');
  return `${unsigned}.${signature}`;
}

function pageHtml(role, token) {
  return `<!doctype html>
<html lang="tr"><head><meta charset="utf-8"><title>LiveKit smoke ${role}</title></head>
<body><p id="status">starting ${role}</p>
<script type="module">
import { Room, RoomEvent } from '/livekit-client.esm.mjs';
const role = ${JSON.stringify(role)};
const token = ${JSON.stringify(token)};
const report = (status, data = {}) =>
  fetch('/result', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ role, status, ...data })
  }).catch(() => {});
const room = new Room { };
</script></body></html>`;
}

// Yukarıdaki şablonun `new Room()` çağrısı gerçek API ile aynı olmalı; ayrı yazılır.
function buildPageHtml(role, token, floorToken) {
  return `<!doctype html>
<html lang="tr"><head><meta charset="utf-8"><title>LiveKit smoke ${role}</title></head>
<body><p id="status">starting ${role}</p>
<script type="module">
import { Room, RoomEvent, Track } from '/livekit-client.esm.mjs';
const role = ${JSON.stringify(role)};
const token = ${JSON.stringify(token)};
const floorToken = ${JSON.stringify(floorToken)};
const report = (status, data = {}) =>
  fetch('/result', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ role, status, ...data })
  }).catch(() => {});
const room = new Room({ adaptiveStream: false, dynacast: false });
const remote = { video: 0, audio: 0 };
room.on(RoomEvent.TrackSubscribed, (track, publication, participant) => {
  if (role === 'viewer') {
    remote[track.kind] = (remote[track.kind] || 0) + 1;
    report('subscribed', { remote, identity: participant?.identity || '' });
  }
});
const floorRoom = new Room({ adaptiveStream: false, dynacast: false });
const floorRemote = { video: 0, audio: 0 };
floorRoom.on(RoomEvent.TrackSubscribed, (track) => {
  if (role === 'trainer') {
    floorRemote[track.kind] = (floorRemote[track.kind] || 0) + 1;
    report('floorSubscribed', { floorRemote });
  }
});
room.on(RoomEvent.Disconnected, (reason) => report('disconnected', { reason: String(reason || '') }));
floorRoom.on(RoomEvent.Disconnected, (reason) => report('floorDisconnected', { reason: String(reason || '') }));
try {
  await room.connect(${JSON.stringify(LIVEKIT_WS)}, token);
  if (role === 'trainer') {
    await room.localParticipant.setCameraEnabled(true);
    await room.localParticipant.setMicrophoneEnabled(true);
    const camera = Boolean(room.localParticipant.getTrackPublication(Track.Source.Camera));
    const microphone = Boolean(room.localParticipant.getTrackPublication(Track.Source.Microphone));
    await floorRoom.connect(${JSON.stringify(LIVEKIT_WS)}, floorToken);
    report('published', { camera, microphone });
  } else {
    await floorRoom.connect(${JSON.stringify(LIVEKIT_WS)}, floorToken);
    await floorRoom.localParticipant.setCameraEnabled(true);
    await floorRoom.localParticipant.setMicrophoneEnabled(true);
    const camera = Boolean(floorRoom.localParticipant.getTrackPublication(Track.Source.Camera));
    const microphone = Boolean(floorRoom.localParticipant.getTrackPublication(Track.Source.Microphone));
    report('connected', { floorPublished: { camera, microphone } });
  }
} catch (error) {
  report('error', { message: String(error?.message || error), name: String(error?.name || '') });
}
</script></body></html>`;
}

function findEdgePath(explicit) {
  if (explicit) {
    return explicit;
  }
  if (process.env.EDGE_PATH) {
    return process.env.EDGE_PATH;
  }
  const candidates = [
    path.join(process.env['ProgramFiles(x86)'] || 'C:\\Program Files (x86)', 'Microsoft', 'Edge', 'Application', 'msedge.exe'),
    path.join(process.env.ProgramFiles || 'C:\\Program Files', 'Microsoft', 'Edge', 'Application', 'msedge.exe')
  ];
  const found = candidates.find((candidate) => fs.existsSync(candidate));
  if (!found) {
    throw new Error('Edge bulunamadı; --edge veya EDGE_PATH verin.');
  }
  return found;
}

function run(command, args, options = {}) {
  const result = spawnSync(command, args, { encoding: 'utf8', ...options });
  return { status: result.status, stdout: result.stdout || '', stderr: result.stderr || '' };
}

function sleep(ms) {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

async function waitForHealth() {
  const deadline = Date.now() + 30_000;
  while (Date.now() < deadline) {
    try {
      const response = await fetch(`${LIVEKIT_HTTP}/`);
      if (response.ok) {
        return;
      }
    } catch {
      // Sunucu henüz hazır değil.
    }
    await sleep(500);
  }
  throw new Error('LiveKit sağlık kontrolü zaman aşımına uğradı.');
}

function terminateProcess(child) {
  if (!child || !child.pid) {
    return;
  }
  if (process.platform === 'win32') {
    spawnSync('taskkill', ['/PID', String(child.pid), '/T', '/F'], { stdio: 'ignore' });
  } else {
    child.kill('SIGKILL');
  }
}

async function main() {
  const edgeArgIndex = process.argv.indexOf('--edge');
  const edgePath = findEdgePath(edgeArgIndex >= 0 ? process.argv[edgeArgIndex + 1] : undefined);
  if (!fs.existsSync(CLIENT_MODULE)) {
    throw new Error('livekit-client modülü bulunamadı; önce npm ci çalıştırın.');
  }

  const results = new Map();
  let resolveDone;
  const done = new Promise((resolve) => {
    resolveDone = resolve;
  });

  const server = http.createServer(async (req, res) => {
    const url = new URL(req.url, 'http://127.0.0.1');
    if (url.pathname === '/livekit-client.esm.mjs') {
      res.writeHead(200, { 'Content-Type': 'text/javascript; charset=utf-8' });
      res.end(fs.readFileSync(CLIENT_MODULE));
      return;
    }
    if (url.pathname === '/page') {
      const role = url.searchParams.get('role') === 'trainer' ? 'trainer' : 'viewer';
      res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' });
      res.end(buildPageHtml(role, signToken(role), signToken(role, FLOOR_ROOM)));
      return;
    }
    if (url.pathname === '/result' && req.method === 'POST') {
      let body = '';
      for await (const chunk of req) {
        body += chunk;
      }
      try {
        const data = JSON.parse(body);
        results.set(data.role, { ...(results.get(data.role) || {}), ...data });
        const trainer = results.get('trainer');
        const viewer = results.get('viewer');
        if (
          trainer?.camera === true &&
          trainer.microphone === true &&
          viewer?.remote?.video >= 1 &&
          viewer?.remote?.audio >= 1 &&
          viewer?.floorPublished?.camera === true &&
          viewer?.floorPublished?.microphone === true &&
          trainer?.floorRemote?.video >= 1 &&
          trainer?.floorRemote?.audio >= 1
        ) {
          resolveDone(true);
        }
        if (data.status === 'error' || data.status === 'disconnected' || data.status === 'floorDisconnected') {
          resolveDone(false);
        }
      } catch {
        // Geçersiz sonuç yok sayılır; zaman aşımı yakalar.
      }
      res.writeHead(204);
      res.end();
      return;
    }
    res.writeHead(404);
    res.end('not found');
  });

  await new Promise((resolve) => server.listen(0, '127.0.0.1', resolve));
  const port = server.address().port;
  const tempRoot = fs.mkdtempSync(path.join(os.tmpdir(), 'ks-livekit-smoke-'));
  const edges = [];
  let reusedPlaceholder = false;

  try {
    const existing = run('docker', ['ps', '--filter', 'name=^/ks-livekit$', '--format', '{{.Names}}']);
    const reused = existing.stdout.trim() === 'ks-livekit';
    reusedPlaceholder = reused;
    if (!reused) {
      run('docker', ['rm', '-f', CONTAINER]);
      const started = run('docker', [
        'run',
        '--rm',
        '-d',
        '--name',
        CONTAINER,
        '-p',
        '127.0.0.1:7880:7880',
        '-p',
        '127.0.0.1:7881:7881',
        '-p',
        '127.0.0.1:7882:7882/udp',
        LIVEKIT_IMAGE,
        '--dev',
        '--bind',
        '0.0.0.0',
        '--node-ip',
        '127.0.0.1'
      ]);
      if (started.status !== 0) {
        throw new Error(`LiveKit konteyneri başlatılamadı: ${started.stderr.trim()}`);
      }
    }
    await waitForHealth();

    const launchEdge = (role) => {
      const profile = path.join(tempRoot, role);
      fs.mkdirSync(profile, { recursive: true });
      const child = spawn(
        edgePath,
        [
          '--headless=new',
          '--disable-gpu',
          '--no-first-run',
          '--no-default-browser-check',
          '--use-fake-device-for-media-stream',
          '--use-fake-ui-for-media-stream',
          '--autoplay-policy=no-user-gesture-required',
          `--user-data-dir=${profile}`,
          `http://127.0.0.1:${port}/page?role=${role}`
        ],
        { stdio: 'ignore' }
      );
      edges.push(child);
    };

    launchEdge('trainer');
    await sleep(1500);
    launchEdge('viewer');

    const outcome = await Promise.race([
      done,
      sleep(30_000).then(() => false)
    ]);
    if (!outcome) {
      const trainer = JSON.stringify(results.get('trainer') || {});
      const viewer = JSON.stringify(results.get('viewer') || {});
      throw new Error(`LiveKit duman testi başarısız: trainer=${trainer} viewer=${viewer}`);
    }
    const trainer = results.get('trainer');
    const viewer = results.get('viewer');
    console.log(
      `LIVEKIT SMOKE OK image=${LIVEKIT_IMAGE} trainer.camera=${trainer.camera} trainer.microphone=${trainer.microphone} viewer.video=${viewer.remote.video} viewer.audio=${viewer.remote.audio} floor.viewer.camera=${viewer.floorPublished.camera} floor.viewer.microphone=${viewer.floorPublished.microphone} floor.trainer.video=${trainer.floorRemote.video} floor.trainer.audio=${trainer.floorRemote.audio}`
    );
  } finally {
    for (const edge of edges) {
      terminateProcess(edge);
    }
    if (!reusedPlaceholder) {
      run('docker', ['rm', '-f', CONTAINER]);
    }
    await new Promise((resolve) => server.close(resolve));
    try {
      await sleep(500);
      fs.rmSync(tempRoot, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 });
    } catch {
      // Edge profil dizini Windows'ta kısa süre kilitli kalabilir; geçici dizin zararsızdır.
    }
  }
}

main().catch((error) => {
  console.error(error.message);
  process.exitCode = 1;
});
