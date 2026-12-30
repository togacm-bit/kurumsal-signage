'use strict';

const fs = require('node:fs');
const http = require('node:http');
const path = require('node:path');
const { STATE_KEYS, scenarios } = require('./scenarios');
const { SMOKE_STATE_KEYS } = require('./smoke-catalog');

// Katalog senaryoları + tarayıcı smoke state'leri (spec 0037).
const VALID_STATE_KEYS = Object.freeze([...STATE_KEYS, ...SMOKE_STATE_KEYS]);

const REPO_ROOT = path.resolve(__dirname, '..', '..');
const DEFAULT_DIST = path.join(REPO_ROOT, 'frontend', 'dist');

const MIME_TYPES = Object.freeze({
  '.html': 'text/html; charset=utf-8',
  '.js': 'text/javascript; charset=utf-8',
  '.mjs': 'text/javascript; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.json': 'application/json; charset=utf-8',
  '.svg': 'image/svg+xml',
  '.png': 'image/png',
  '.jpg': 'image/jpeg',
  '.jpeg': 'image/jpeg',
  '.ico': 'image/x-icon',
  '.woff2': 'font/woff2',
  '.webp': 'image/webp',
  '.map': 'application/json; charset=utf-8'
});

// 1x1 saydam PNG: medya uçları harici varlık gerektirmeden görüntü döndürür.
const TINY_PNG = Buffer.from(
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==',
  'base64'
);

const LONG_TITLE =
  'Yüksekte çalışma güvenliği, kişisel koruyucu donanım kullanımı ve acil durum tahliye prosedürleri';
const LONG_BODY =
  'Bu eğitim oturumunda yüksekte çalışma sırasında alınması gereken tüm güvenlik önlemleri, kişisel koruyucu donanımların doğru kullanımı, acil durum tahliye yolları, toplanma alanları ve ilk yardım müdahaleleri ayrıntılı biçimde ele alınmaktadır.';

const STUB_WEBPAGE = `<!doctype html>
<html lang="tr">
<head><meta charset="utf-8"><title>Stub web sayfası</title></head>
<body style="font-family: sans-serif; padding: 2rem; background: #eef4ff; color: #102a43;">
<h1>Stub web sayfası</h1>
<p>Signage ekranının WebPage içeriği için yerel stub sayfa.</p>
</body>
</html>`;

function presentation(type, overrides = {}) {
  const base = {
    position: 2,
    total: 3,
    type,
    title: 'Yüksekte çalışma güvenliği',
    body: 'Emniyet kemeri ve yaşam hattı kullanımı.',
    url: null,
    mediaUrl: null
  };
  if (type === 'Image') {
    return { ...base, title: 'Görüntü içeriği', body: null, mediaUrl: '/api/signage/contents/img-1/file', ...overrides };
  }
  if (type === 'WebPage') {
    return {
      ...base,
      title: 'Web sayfası içeriği',
      body: null,
      url: '/__stub/webpage',
      mediaUrl: null,
      ...overrides
    };
  }
  return { ...base, ...overrides };
}

function contentItem(type, id, title) {
  if (type === 'Image') {
    return {
      id,
      type,
      title,
      body: null,
      url: null,
      durationSeconds: 20,
      mediaUrl: `/api/signage/contents/${id}/file`,
      order: 1,
      isActive: true
    };
  }
  if (type === 'WebPage') {
    return {
      id,
      type,
      title,
      body: null,
      url: '/__stub/webpage',
      durationSeconds: 30,
      mediaUrl: null,
      order: 1,
      isActive: true
    };
  }
  return {
    id,
    type,
    title,
    body: 'Emniyet kemeri takmak ve yaşam hattına bağlanmak zorunludur.',
    url: null,
    durationSeconds: 15,
    mediaUrl: null,
    order: 1,
    isActive: true
  };
}

function quizBlock() {
  const question = quizQuestion();
  return {
    sessionId: 'qz-1',
    startedAtUtc: '2026-12-27T09:00:00Z',
    isOpen: question.isOpen,
    correctAnswer: question.correctAnswer,
    currentQuestion: question
  };
}

function quizQuestion() {
  return {
    id: 'q-1',
    order: 2,
    totalQuestions: 5,
    text: 'Yüksekte çalışmada ilk adım nedir?',
    options: ['Yaşam hattına bağlanmak', 'Hızlı hareket etmek', 'Eldiven çıkarmak'],
    isOpen: false,
    durationSeconds: 20,
    remainingSeconds: 0,
    correctAnswer: 'A'
  };
}

function trainingBlock(presentationItem) {
  return {
    id: 'tr-1',
    title: 'Yüksekte çalışma güvenliği',
    description: 'Günün toolbox konusu.',
    equipmentNames: ['Emniyet kemeri', 'Baret'],
    startedAtUtc: '2026-12-27T08:00:00Z',
    presentation: presentationItem
  };
}

const MEDIA_SCENARIO_STATES = Object.freeze([
  'trainer-media-open',
  'trainer-media-floor',
  'participant-media-audio-blocked',
  'participant-floor-granted',
  'participant-floor-revoked',
  'signage-media-open'
]);

function mediaPresetFor(scenario) {
  if (!MEDIA_SCENARIO_STATES.includes(scenario)) {
    return null;
  }
  const entry = scenarios.find((scenarioEntry) => scenarioEntry.state === scenario && scenarioEntry.media);
  return entry ? entry.media : null;
}

function mediaCurrentView(scenario) {
  const base = {
    sessionId: 'tr-1',
    channelOpen: false,
    mediaAvailable: false,
    canManageChannel: true,
    isJoined: false,
    floorStatus: 'none',
    pendingRequests: [],
    grantedParticipants: [],
    consents: { audio: false, video: false }
  };
  if (scenario === 'trainer-media-open') {
    return {
      ...base,
      channelOpen: true,
      mediaAvailable: true,
      consents: { audio: true, video: true }
    };
  }
  if (scenario === 'trainer-media-floor') {
    return {
      ...base,
      channelOpen: true,
      mediaAvailable: true,
      pendingRequests: [
        { userId: 'user-deniz', displayName: 'Deniz Kaya' },
        { userId: 'user-zeynep', displayName: 'Zeynep Arslan' }
      ],
      grantedParticipants: [
        { userId: 'user-ayse', displayName: 'Ayşe Yılmaz' },
        { userId: 'user-mehmet', displayName: 'Mehmet Demir' }
      ],
      consents: { audio: true, video: true }
    };
  }
  if (scenario === 'participant-media-audio-blocked') {
    return {
      ...base,
      channelOpen: true,
      mediaAvailable: true,
      canManageChannel: false,
      isJoined: true,
      floorStatus: 'pending',
      consents: { audio: false, video: true }
    };
  }
  if (scenario === 'participant-floor-granted' || scenario === 'participant-floor-revoked') {
    return {
      ...base,
      channelOpen: true,
      mediaAvailable: true,
      canManageChannel: false,
      isJoined: true,
      floorStatus: 'granted',
      consents: { audio: true, video: true }
    };
  }
  if (scenario === 'signage-media-open') {
    return {
      ...base,
      channelOpen: true,
      mediaAvailable: true,
      canManageChannel: false,
      consents: { audio: true, video: true }
    };
  }
  return base;
}

function mediaToken(scenario) {
  return {
    url: 'wss://livekit.visual.test',
    room: 'training-tr-1',
    token: `visual-${scenario}-token`,
    expiresAtUtc: '2026-12-29T10:02:00Z'
  };
}

function participants() {
  return [
    {
      displayName: 'Ayşe Yılmaz',
      joinedAtUtc: '2026-12-27T08:01:00Z',
      leftAtUtc: null,
      durationSeconds: null
    },
    {
      displayName: 'Mehmet Demir',
      joinedAtUtc: '2026-12-27T08:02:00Z',
      leftAtUtc: '2026-12-27T08:20:00Z',
      durationSeconds: 1080
    }
  ];
}

function freshSmokeState() {
  return {
    loggedIn: false,
    position: 2,
    started: false,
    joined: false,
    left: false,
    quizJoined: false,
    quizAnswerIndex: null
  };
}

const SMOKE_QUIZ_QUESTION = Object.freeze({
  id: 'q-1',
  order: 1,
  totalQuestions: 1,
  text: 'Yüksekte çalışmada ilk adım nedir?',
  options: ['Yaşam hattına bağlanmak', 'Hızlı hareket etmek', 'Eldiven çıkarmak'],
  isOpen: true,
  durationSeconds: 20,
  remainingSeconds: 20,
  correctAnswer: null
});

function smokeQuizView(state) {
  return {
    activeSessionId: 'qz-1',
    activeStartedAtUtc: '2026-12-27T09:00:00Z',
    hasJoined: state.smoke.quizJoined,
    currentQuestion: state.smoke.quizJoined ? { ...SMOKE_QUIZ_QUESTION } : null,
    myAnswerOptionIndex: state.smoke.quizAnswerIndex,
    myAnswerCorrect: state.smoke.quizAnswerIndex === null ? null : true,
    lastFinished: null
  };
}

function sessionView(scenario, state, overrides = {}) {
  const session = {
    id: 'tr-1',
    title: 'Yüksekte çalışma güvenliği',
    description: 'Günün toolbox konusu.',
    equipment: [
      { id: 'eq-1', name: 'Emniyet kemeri' },
      { id: 'eq-2', name: 'Baret' }
    ],
    startedAtUtc: '2026-12-27T08:00:00Z',
    participants: participants(),
    presentation: presentation('Text')
  };
  if (scenario === 'smoke-trainer-presentation') {
    session.presentation = presentation('Text', { position: state.smoke.position, total: 3 });
  } else if (scenario === 'trainer-first-content') {
    session.presentation = presentation('Text', { position: 1, total: 3 });
  } else if (scenario === 'trainer-last-content') {
    session.presentation = presentation('Text', { position: 3, total: 3 });
  } else if (scenario === 'trainer-advance-error') {
    session.presentation = presentation('Text', { position: 2, total: 3 });
  } else if (scenario === 'participant-active') {
    session.presentation = presentation('Image', { position: 1, total: 2 });
  } else if (scenario === 'participant-overflow') {
    session.presentation = presentation('Text', {
      title: state.title || LONG_TITLE,
      body: state.body || LONG_BODY
    });
  } else if (scenario === 'participant-left') {
    session.presentation = presentation('Text');
  } else if (state.title || state.body) {
    session.presentation = {
      ...session.presentation,
      title: state.title || session.presentation.title,
      body: state.body || session.presentation.body
    };
  }
  return { ...session, ...overrides };
}

function buildTrainingCurrent(scenario, state) {
  if (scenario === 'trainer-server-error') {
    return { status: 500, body: { title: 'Sunucu hatası (görsel doğrulama stub).', status: 500 } };
  }
  if (scenario === 'smoke-trainer-start') {
    return {
      status: 200,
      body: { active: state.smoke.started ? sessionView(scenario, state) : null, lastEnded: null }
    };
  }
  if (scenario === 'smoke-trainer-presentation') {
    return { status: 200, body: { active: sessionView(scenario, state), lastEnded: null } };
  }
  if (scenario === 'trainer-start-form') {
    return { status: 200, body: { active: null, lastEnded: null } };
  }
  if (scenario === 'trainer-ended-summary') {
    return {
      status: 200,
      body: {
        active: null,
        lastEnded: {
          id: 'tr-1',
          title: 'Yüksekte çalışma güvenliği',
          description: 'Günün toolbox konusu.',
          equipment: [
            { id: 'eq-1', name: 'Emniyet kemeri' },
            { id: 'eq-2', name: 'Baret' }
          ],
          startedAtUtc: '2026-12-27T08:00:00Z',
          endedAtUtc: '2026-12-27T08:30:00Z',
          participants: participants()
        }
      }
    };
  }
  if (
    [
      'trainer-presentation',
      'trainer-first-content',
      'trainer-last-content',
      'trainer-advance-error',
      'trainer-media-open',
      'trainer-media-floor'
    ].includes(scenario)
  ) {
    return { status: 200, body: { active: sessionView(scenario, state), lastEnded: null } };
  }
  return { status: 200, body: { active: null, lastEnded: null } };
}

function buildParticipationCurrent(scenario, state) {
  const joinedAt = '2026-12-27T08:05:00Z';
  const activeSession = (presentationItem) => ({
    id: 'tr-1',
    title: 'Yüksekte çalışma güvenliği',
    description: 'Günün toolbox konusu.',
    equipment: [
      { id: 'eq-1', name: 'Emniyet kemeri' },
      { id: 'eq-2', name: 'Baret' }
    ],
    startedAtUtc: '2026-12-27T08:00:00Z',
    presentation: presentationItem
  });

  if (scenario === 'smoke-participant-join') {
    const joinedView = state.smoke.joined && !state.smoke.left;
    return {
      activeSession: activeSession(joinedView ? presentation('Text') : null),
      myParticipation: state.smoke.joined
        ? {
            sessionId: 'tr-1',
            joinedAtUtc: joinedAt,
            leftAtUtc: state.smoke.left ? '2026-12-27T08:15:00Z' : null,
            isOpen: !state.smoke.left
          }
        : null,
      lastFinished: null
    };
  }
  if (scenario === 'participant-nojoin') {
    return { activeSession: activeSession(null), myParticipation: null, lastFinished: null };
  }
  if (scenario === 'participant-left') {
    return {
      activeSession: activeSession(presentation('Text')),
      myParticipation: {
        sessionId: 'tr-1',
        joinedAtUtc: joinedAt,
        leftAtUtc: '2026-12-27T08:15:00Z',
        isOpen: false
      },
      lastFinished: null
    };
  }
  if (scenario === 'participant-ended') {
    return {
      activeSession: null,
      myParticipation: null,
      lastFinished: {
        sessionId: 'tr-1',
        title: 'Yüksekte çalışma güvenliği',
        joinedAtUtc: joinedAt,
        leftAtUtc: '2026-12-27T08:25:00Z',
        durationSeconds: 1200
      }
    };
  }
  if (scenario === 'participant-no-presentation') {
    return {
      activeSession: activeSession(null),
      myParticipation: { sessionId: 'tr-1', joinedAtUtc: joinedAt, leftAtUtc: null, isOpen: true },
      lastFinished: null
    };
  }
  if (scenario === 'participant-loading') {
    return {
      activeSession: activeSession(presentation('Text')),
      myParticipation: { sessionId: 'tr-1', joinedAtUtc: joinedAt, leftAtUtc: null, isOpen: true },
      lastFinished: null
    };
  }
  if (scenario === 'participant-active' || scenario === 'participant-overflow') {
    const view = sessionView(scenario, state);
    return {
      activeSession: activeSession(view.presentation),
      myParticipation: { sessionId: 'tr-1', joinedAtUtc: joinedAt, leftAtUtc: null, isOpen: true },
      lastFinished: null
    };
  }
  if (
    [
      'participant-media-audio-blocked',
      'participant-floor-granted',
      'participant-floor-revoked'
    ].includes(scenario)
  ) {
    const view = sessionView(scenario, state);
    return {
      activeSession: activeSession(view.presentation),
      myParticipation: { sessionId: 'tr-1', joinedAtUtc: joinedAt, leftAtUtc: null, isOpen: true },
      lastFinished: null
    };
  }
  return { activeSession: null, myParticipation: null, lastFinished: null };
}

function buildSignageScreen(scenario, state) {
  const defaultContent = contentItem('Text', 'c-1', 'Güvenlik önce gelir');
  const payload = {
    counterConfigured: true,
    daysWithoutAccident: 214,
    infoText: 'Güvenlik her zaman önce gelir.',
    weather: null,
    contents: [defaultContent],
    alert: null,
    broadcast: null
  };

  if (scenario === 'signage-training-broadcast') {
    payload.broadcast = { quiz: null, training: trainingBlock(presentation('Image', { position: 2, total: 3 })) };
  } else if (scenario === 'signage-media-open') {
    payload.broadcast = {
      quiz: null,
      training: {
        ...trainingBlock(presentation('Image', { position: 2, total: 3 })),
        media: mediaToken(scenario)
      }
    };
  } else if (scenario === 'signage-no-presentation') {
    payload.broadcast = { quiz: null, training: trainingBlock(null) };
  } else if (scenario === 'signage-text-content') {
    payload.contents = [contentItem('Text', 'c-1', 'Güvenlik önce gelir')];
  } else if (scenario === 'signage-image-content') {
    payload.contents = [contentItem('Image', 'c-2', 'Görüntü içeriği')];
  } else if (scenario === 'signage-webpage-content') {
    payload.contents = [contentItem('WebPage', 'c-3', 'Web sayfası içeriği')];
  } else if (scenario === 'signage-quiz-priority') {
    payload.broadcast = {
      quiz: quizBlock(),
      training: trainingBlock(presentation('Text'))
    };
  } else if (scenario === 'signage-weather-content') {
    payload.weather = {
      description: 'Parçalı bulutlu',
      temperatureC: 13,
      details: [
        { key: 'humidity', label: 'Nem', value: '%48' },
        { key: 'wind-speed', label: 'Rüzgâr', value: '12 km/sa' }
      ]
    };
  } else if (scenario === 'signage-alert-priority') {
    payload.alert = {
      level: 'Warning',
      title: 'Bakım uyarısı',
      message: 'Hattında planlı bakım yapılacak; çalışma alanından uzaklaşın.',
      sentAtUtc: '2026-12-27T09:00:00Z',
      expiresAtUtc: '2026-12-27T12:00:00Z',
      remainingSeconds: 600
    };
    payload.broadcast = {
      quiz: quizBlock(),
      training: trainingBlock(presentation('Text'))
    };
  }
  return payload;
}

function mapLegacyMode(params, currentState) {
  const mode = params.get('mode');
  if (!mode) {
    return undefined;
  }
  const role = params.get('role') || currentState.role || 'Admin';
  if (mode === 'error') return 'trainer-server-error';
  if (mode === 'nojoin') return 'participant-nojoin';
  if (role === 'Participant') return 'participant-active';
  if (mode === 'none') return 'trainer-start-form';
  return 'trainer-presentation';
}

function createVisualServer(options = {}) {
  const distDir = path.resolve(options.distDir || DEFAULT_DIST);
  const indexPath = path.join(distDir, 'index.html');
  if (!fs.existsSync(indexPath)) {
    throw new Error(
      `frontend/dist bulunamadı (index.html yok): ${distDir}. Önce "npm --prefix frontend run build" çalıştırın.`
    );
  }

  const firstScenario = scenarios[0];
  const state = {
    scenario: (options.state && options.state.scenario) || firstScenario.state,
    role: (options.state && options.state.role) || null,
    title: (options.state && options.state.title) || null,
    body: (options.state && options.state.body) || null,
    smoke: freshSmokeState()
  };
  if (!VALID_STATE_KEYS.includes(state.scenario)) {
    throw new Error(`Bilinmeyen senaryo durumu: ${state.scenario}`);
  }

  const pendingTimers = new Set();

  function setState(key, overrides = {}) {
    if (!VALID_STATE_KEYS.includes(key)) {
      return false;
    }
    state.scenario = key;
    state.title = overrides.title || null;
    state.body = overrides.body || null;
    state.role = overrides.role || null;
    state.smoke = freshSmokeState();
    return true;
  }

  function sendJson(res, status, body, headers = {}) {
    const payload = JSON.stringify(body);
    res.writeHead(status, {
      'Content-Type': 'application/json; charset=utf-8',
      'Cache-Control': 'no-store',
      ...headers
    });
    res.end(payload);
  }

  function sendDelayed(res, delayMs, respond) {
    if (res.destroyed || res.writableEnded) {
      return;
    }
    const timer = setTimeout(() => {
      pendingTimers.delete(timer);
      if (res.destroyed || res.writableEnded) {
        return;
      }
      respond();
    }, delayMs);
    timer.unref();
    pendingTimers.add(timer);
    res.on('close', () => {
      clearTimeout(timer);
      pendingTimers.delete(timer);
    });
  }

  function readJsonBody(req) {
    return new Promise((resolve) => {
      const chunks = [];
      req.on('data', (chunk) => chunks.push(chunk));
      req.on('end', () => {
        if (chunks.length === 0) {
          resolve({});
          return;
        }
        try {
          resolve(JSON.parse(Buffer.concat(chunks).toString('utf8')));
        } catch {
          resolve({});
        }
      });
      req.on('error', () => resolve({}));
    });
  }

  function serveFile(res, filePath) {
    fs.readFile(filePath, (error, data) => {
      if (error) {
        sendJson(res, 404, { title: 'Stub dosyası bulunamadı.', status: 404 });
        return;
      }
      const ext = path.extname(filePath).toLowerCase();
      res.writeHead(200, {
        'Content-Type': MIME_TYPES[ext] || 'application/octet-stream',
        'Cache-Control': 'no-store'
      });
      res.end(data);
    });
  }

  // Medya senaryolarında deterministik stub'ı aynı-kökenli betikle yükler (CSP script-src 'self').
  function serveIndex(res, filePath) {
    if (!mediaPresetFor(state.scenario)) {
      serveFile(res, filePath);
      return;
    }
    fs.readFile(filePath, 'utf8', (error, html) => {
      if (error) {
        sendJson(res, 404, { title: 'Stub dosyası bulunamadı.', status: 404 });
        return;
      }
      const tag = '<script src="/__visual-media.js"></script>';
      const injected = /<\/head>/i.test(html)
        ? html.replace(/<\/head>/i, `${tag}\n</head>`)
        : `${tag}\n${html}`;
      res.writeHead(200, {
        'Content-Type': 'text/html; charset=utf-8',
        'Cache-Control': 'no-store'
      });
      res.end(injected);
    });
  }

  async function handle(req, res) {
    const url = new URL(req.url || '/', 'http://127.0.0.1');
    const pathname = url.pathname;

    if (pathname === '/__set') {
      const scenarioParam = url.searchParams.get('scenario');
      if (scenarioParam !== null) {
        const overrides = {
          title: url.searchParams.get('title'),
          body: url.searchParams.get('body'),
          role: url.searchParams.get('role')
        };
        if (!setState(scenarioParam, overrides)) {
          sendJson(res, 400, {
            title: `Bilinmeyen senaryo: ${scenarioParam}`,
            status: 400,
            allowed: VALID_STATE_KEYS
          });
          return;
        }
        sendJson(res, 200, { ok: true, scenario: state.scenario });
        return;
      }
      const legacyKey = mapLegacyMode(url.searchParams, state);
      if (legacyKey) {
        setState(legacyKey, {
          title: url.searchParams.get('title'),
          body: url.searchParams.get('body'),
          role: url.searchParams.get('role')
        });
      } else {
        state.title = url.searchParams.get('title') || state.title;
        state.body = url.searchParams.get('body') || state.body;
      }
      sendJson(res, 200, { ok: true, scenario: state.scenario });
      return;
    }

    if (pathname === '/__stub/webpage') {
      res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8', 'Cache-Control': 'no-store' });
      res.end(STUB_WEBPAGE);
      return;
    }

    if (pathname === '/__visual-media.js') {
      const preset = mediaPresetFor(state.scenario);
      res.writeHead(200, {
        'Content-Type': 'text/javascript; charset=utf-8',
        'Cache-Control': 'no-store'
      });
      res.end(
        preset
          ? `window.__KS_VISUAL_MEDIA__ = ${JSON.stringify(preset).replace(/</g, '\\u003c')};\n`
          : '/* visual media stub not active */\n'
      );
      return;
    }

    if (pathname === '/api/auth/login' && req.method === 'POST') {
      await readJsonBody(req);
      if (state.scenario === 'smoke-login') {
        state.smoke.loggedIn = true;
        sendJson(res, 200, {
          user: {
            id: 'verify-1',
            username: 'verify',
            displayName: 'Verify Kullanıcısı',
            role: state.role || 'Admin',
            mustChangePassword: false
          },
          mustChangePassword: false
        });
        return;
      }
      sendJson(res, 404, { title: `Stub uç noktası yok: ${pathname}`, status: 404 });
      return;
    }

    if (pathname === '/api/auth/me') {
      if (state.scenario === 'smoke-login' && !state.smoke.loggedIn) {
        sendJson(res, 401, { title: 'Oturum açık değil.', status: 401 });
        return;
      }
      const role = state.role || 'Admin';
      sendJson(res, 200, {
        id: 'verify-1',
        username: 'verify',
        displayName: 'Verify Kullanıcısı',
        role,
        mustChangePassword: false
      });
      return;
    }

    if (pathname === '/api/auth/antiforgery') {
      sendJson(res, 200, { token: 'verify-stub-token' });
      return;
    }

    if (pathname === '/api/health') {
      sendJson(res, 200, { status: 'healthy', timestampUtc: '2026-12-27T08:00:00Z' });
      return;
    }

    if (pathname === '/api/training/equipment') {
      sendJson(res, 200, [
        { id: 'eq-1', name: 'Emniyet kemeri' },
        { id: 'eq-2', name: 'Baret' },
        { id: 'eq-3', name: 'Güvenlik ayakkabısı' }
      ]);
      return;
    }

    if (pathname === '/api/signage/contents') {
      sendJson(res, 200, [
        contentItem('Text', 'c-1', 'Güvenlik önce gelir'),
        contentItem('Image', 'c-2', 'Görüntü içeriği'),
        contentItem('WebPage', 'c-3', 'Web sayfası içeriği')
      ]);
      return;
    }

    if (pathname === '/api/training/sessions/current') {
      const result = buildTrainingCurrent(state.scenario, state);
      sendJson(res, result.status, result.body);
      return;
    }

    if (pathname === '/api/training/sessions' && req.method === 'POST') {
      await readJsonBody(req);
      if (state.scenario === 'smoke-trainer-start') {
        state.smoke.started = true;
        sendJson(res, 200, sessionView(state.scenario, state));
        return;
      }
      sendJson(res, 404, { title: `Stub uç noktası yok: ${pathname}`, status: 404 });
      return;
    }

    if (
      pathname === '/api/training/sessions/active/presentation/next' ||
      pathname === '/api/training/sessions/active/presentation/previous'
    ) {
      await readJsonBody(req);
      if (state.scenario === 'trainer-advance-error') {
        sendJson(res, 409, {
          title: 'Sunum ilerletilemedi. Lütfen tekrar deneyin.',
          status: 409
        });
        return;
      }
      if (state.scenario === 'smoke-trainer-presentation') {
        const direction = pathname.endsWith('/next') ? 1 : -1;
        state.smoke.position = Math.min(3, Math.max(1, state.smoke.position + direction));
      }
      const view = sessionView(state.scenario, state);
      sendJson(res, 200, view);
      return;
    }

    if (pathname === '/api/training/participation/current') {
      if (state.scenario === 'participant-loading') {
        sendDelayed(res, 15000, () => {
          sendJson(res, 200, buildParticipationCurrent(state.scenario, state));
        });
        return;
      }
      sendJson(res, 200, buildParticipationCurrent(state.scenario, state));
      return;
    }

    if (
      (pathname === '/api/training/participation/join' ||
        pathname === '/api/training/participation/leave') &&
      req.method === 'POST'
    ) {
      await readJsonBody(req);
      if (state.scenario === 'smoke-participant-join') {
        const join = pathname.endsWith('/join');
        state.smoke.joined = true;
        state.smoke.left = !join;
        sendJson(res, 200, {
          sessionId: 'tr-1',
          joinedAtUtc: '2026-12-27T08:05:00Z',
          leftAtUtc: join ? null : '2026-12-27T08:15:00Z',
          isOpen: join
        });
        return;
      }
      sendJson(res, 404, { title: `Stub uç noktası yok: ${pathname}`, status: 404 });
      return;
    }

    if (pathname === '/api/quiz/live/participant/current' && state.scenario === 'smoke-participant-quiz') {
      sendJson(res, 200, smokeQuizView(state));
      return;
    }

    if (
      pathname === '/api/quiz/live/participant/join' &&
      req.method === 'POST' &&
      state.scenario === 'smoke-participant-quiz'
    ) {
      await readJsonBody(req);
      state.smoke.quizJoined = true;
      sendJson(res, 200, smokeQuizView(state));
      return;
    }

    if (
      pathname === '/api/quiz/live/participant/answers' &&
      req.method === 'POST' &&
      state.scenario === 'smoke-participant-quiz'
    ) {
      const body = await readJsonBody(req);
      state.smoke.quizAnswerIndex =
        typeof body.selectedOptionIndex === 'number' ? body.selectedOptionIndex : 0;
      sendJson(res, 200, smokeQuizView(state));
      return;
    }

    if (pathname === '/api/training/media/current') {
      sendJson(res, 200, mediaCurrentView(state.scenario));
      return;
    }

    if (pathname.startsWith('/api/training/media/') && req.method !== 'GET') {
      await readJsonBody(req);
      if (mediaPresetFor(state.scenario)) {
        if (pathname.endsWith('/token')) {
          sendJson(res, 200, mediaToken(state.scenario));
          return;
        }
        if (pathname.endsWith('/consent/check') && state.scenario === 'participant-floor-revoked') {
          sendJson(res, 200, { ...mediaCurrentView(state.scenario), floorStatus: 'none' });
          return;
        }
        if (pathname.endsWith('/channel/close')) {
          sendJson(res, 200, { ...mediaCurrentView(state.scenario), channelOpen: false });
          return;
        }
        sendJson(res, 200, mediaCurrentView(state.scenario));
        return;
      }
      sendJson(res, 503, {
        title: 'Medya hizmeti şu an kullanılamıyor. Lütfen daha sonra tekrar deneyin.',
        status: 503,
        code: 'media_unavailable'
      });
      return;
    }

    if (pathname === '/api/signage/screen') {
      sendJson(res, 200, buildSignageScreen(state.scenario, state));
      return;
    }

    if (pathname === '/api/signage/weather/settings') {
      if (state.scenario === 'weather-settings-location') {
        sendJson(res, 200, {
          details: ['humidity', 'wind-speed'],
          location: { name: 'İstanbul', latitude: 41.0083, longitude: 28.9784 }
        });
      } else {
        sendJson(res, 200, { details: [], location: null });
      }
      return;
    }

    if (pathname === '/api/signage/weather/locations') {
      sendJson(res, 200, { results: [] });
      return;
    }

    if (pathname === '/file' || /^\/api\/.+\/file$/.test(pathname)) {
      res.writeHead(200, { 'Content-Type': 'image/png', 'Cache-Control': 'no-store' });
      res.end(TINY_PNG);
      return;
    }

    if (pathname.startsWith('/api/') || pathname.startsWith('/hubs/')) {
      sendJson(res, 404, { title: `Stub uç noktası yok: ${pathname}`, status: 404 });
      return;
    }

    if (req.method !== 'GET' && req.method !== 'HEAD') {
      sendJson(res, 405, { title: 'Stub yalnız GET destekler.', status: 405 });
      return;
    }

    const relative = pathname === '/' ? 'index.html' : pathname.replace(/^\/+/, '');
    const candidate = path.resolve(distDir, relative);
    const insideDist = candidate === distDir || candidate.startsWith(distDir + path.sep);
    if (insideDist && fs.existsSync(candidate) && fs.statSync(candidate).isFile()) {
      if (req.method === 'HEAD') {
        const ext = path.extname(candidate).toLowerCase();
        res.writeHead(200, { 'Content-Type': MIME_TYPES[ext] || 'application/octet-stream' });
        res.end();
        return;
      }
      if (relative === 'index.html') {
        serveIndex(res, candidate);
        return;
      }
      serveFile(res, candidate);
      return;
    }

    // SPA fallback: uzantısız yollar index.html'e düşer.
    if (!path.extname(pathname)) {
      serveIndex(res, indexPath);
      return;
    }

    sendJson(res, 404, { title: `Stub dosyası yok: ${pathname}`, status: 404 });
  }

  const server = http.createServer((req, res) => {
    void handle(req, res).catch((error) => {
      if (!res.headersSent) {
        sendJson(res, 500, { title: `Stub hatası: ${error && error.message ? error.message : error}`, status: 500 });
      } else if (!res.writableEnded) {
        res.end();
      }
    });
  });

  let closed = false;
  function close() {
    if (closed) {
      return Promise.resolve();
    }
    closed = true;
    for (const timer of pendingTimers) {
      clearTimeout(timer);
    }
    pendingTimers.clear();
    if (typeof server.closeAllConnections === 'function') {
      server.closeAllConnections();
    }
    return new Promise((resolve) => {
      if (!server.listening) {
        resolve();
        return;
      }
      server.close(() => resolve());
    });
  }

  return { server, state, setState, close };
}

module.exports = { createVisualServer, STATE_KEYS };
