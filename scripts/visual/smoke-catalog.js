'use strict';

// Tarayıcı smoke adımı: 8 kritik akış × 3 viewport = 24 koşu (spec 0037 R-2).
// `state` mock-server.js'in sunacağı senaryo durumudur; `markers` başlangıç
// görünürlük işaretçileridir (metin veya CSS seçicisi); `steps` temel etkileşim
// adımlarıdır: fill { label, value }, check { label }, click { text },
// expectText { text }, expectAbsent { text }.
const VIEWPORTS = Object.freeze([
  { id: '1440', label: 'pano', width: 1440, height: 900, mobile: false },
  { id: '390', label: 'mobil', width: 390, height: 844, mobile: true },
  { id: '1920', label: 'signage', width: 1920, height: 1080, mobile: false }
]);

const REQUIRED_VIEWPORT_IDS = Object.freeze(['1440', '390', '1920']);

const SMOKE_STATE_KEYS = Object.freeze([
  'smoke-login',
  'smoke-trainer-presentation',
  'smoke-trainer-start',
  'smoke-participant-join',
  'smoke-participant-quiz'
]);

const SMOKE_FLOWS = [
  {
    id: 'J-1',
    title: 'Giriş ve rol ana sayfası',
    state: 'smoke-login',
    role: 'Admin',
    url: '/login',
    interactive: true,
    markers: [{ text: 'Giriş yap' }],
    steps: [
      { type: 'fill', label: 'Kullanıcı adı', value: 'verify' },
      { type: 'fill', label: 'Parola', value: 'Gorsel-Smoke-2026' },
      { type: 'click', text: 'Giriş yap' },
      { type: 'expectText', text: 'Hoş geldiniz' }
    ]
  },
  {
    id: 'J-2',
    title: 'Eğitmen canlı eğitim sunumu',
    state: 'smoke-trainer-presentation',
    role: 'Admin',
    url: '/training',
    interactive: true,
    markers: [{ text: '2 / 3' }],
    steps: [
      { type: 'click', text: 'Sonraki' },
      { type: 'expectText', text: '3 / 3' },
      { type: 'click', text: 'Önceki' },
      { type: 'expectText', text: '2 / 3' }
    ]
  },
  {
    id: 'J-3',
    title: 'Eğitmen yeni oturum başlatma',
    state: 'smoke-trainer-start',
    role: 'Admin',
    url: '/training',
    interactive: true,
    markers: [{ text: 'Yeni eğitim oturumu' }],
    steps: [
      { type: 'fill', label: 'Eğitim konusu', value: 'Yüksekte çalışma güvenliği' },
      { type: 'check', label: 'Emniyet kemeri' },
      { type: 'click', text: 'Eğitimi başlat' },
      { type: 'expectText', text: 'Aktif eğitim oturumu' }
    ]
  },
  {
    id: 'J-4',
    title: 'Katılımcı eğitime katıl/ayrıl',
    state: 'smoke-participant-join',
    role: 'Participant',
    url: '/training/join',
    interactive: true,
    markers: [{ text: 'Eğitime katıl' }],
    steps: [
      { type: 'click', text: 'Eğitime katıl' },
      { type: 'expectText', text: 'Ayrıl' },
      { type: 'click', text: 'Ayrıl' },
      { type: 'expectText', text: 'Eğitimden ayrıldınız' }
    ]
  },
  {
    id: 'J-5',
    title: 'Katılımcı canlı sınav cevabı',
    state: 'smoke-participant-quiz',
    role: 'Participant',
    url: '/quiz/live/join',
    interactive: true,
    markers: [{ text: 'Sınava katıl' }],
    steps: [
      { type: 'click', text: 'Sınava katıl' },
      { type: 'expectText', text: 'Yüksekte çalışmada ilk adım nedir?' },
      { type: 'check', label: 'Yaşam hattına bağlanmak' },
      { type: 'click', text: 'Cevapla' },
      { type: 'expectText', text: 'Cevabınız alındı' }
    ]
  },
  {
    id: 'J-6',
    title: 'Katılımcı medyası "Sesi aç"',
    state: 'participant-media-audio-blocked',
    role: 'Participant',
    url: '/training/join',
    interactive: true,
    media: true,
    markers: [
      { text: 'Sesi aç' },
      { selector: '[data-testid="participant-trainer-video"]' }
    ],
    steps: [
      { type: 'click', text: 'Sesi aç' },
      { type: 'expectAbsent', text: 'Sesi aç' }
    ]
  },
  {
    id: 'J-7',
    title: 'Signage canlı yayın görünümü',
    state: 'signage-training-broadcast',
    role: 'Viewer',
    url: '/screen',
    interactive: false,
    markers: [{ text: 'Canlı Eğitim' }],
    steps: []
  },
  {
    id: 'J-8',
    title: 'Signage medyası "Sesi aç"',
    state: 'signage-media-open',
    role: 'Viewer',
    url: '/screen',
    interactive: true,
    media: true,
    markers: [
      { text: 'Sesi aç' },
      { selector: '[data-testid="signage-trainer-video"]' }
    ],
    steps: [
      { type: 'click', text: 'Sesi aç' },
      { type: 'expectAbsent', text: 'Sesi aç' }
    ]
  }
];

// Katalogdan bağımsız zorunlu listeler: bir akış veya viewport katalogdan
// çıkarılırsa smoke.test.js kırmızıya döner.
const REQUIRED_FLOW_IDS = Object.freeze(['J-1', 'J-2', 'J-3', 'J-4', 'J-5', 'J-6', 'J-7', 'J-8']);

function smokeRuns(flows = SMOKE_FLOWS, viewports = VIEWPORTS) {
  const runs = [];
  for (const flow of flows) {
    for (const viewport of viewports) {
      runs.push({ runId: `${flow.id}@${viewport.id}`, flow, viewport });
    }
  }
  return runs;
}

module.exports = {
  VIEWPORTS,
  REQUIRED_VIEWPORT_IDS,
  SMOKE_FLOWS,
  REQUIRED_FLOW_IDS,
  SMOKE_STATE_KEYS,
  smokeRuns
};
