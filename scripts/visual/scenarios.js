'use strict';

// Deterministic stub states served by mock-server.js via /__set?scenario=<key>.
const STATE_KEYS = Object.freeze([
  'trainer-presentation',
  'trainer-start-form',
  'participant-active',
  'signage-training-broadcast',
  'participant-nojoin',
  'signage-no-presentation',
  'trainer-server-error',
  'trainer-first-content',
  'trainer-last-content',
  'trainer-advance-error',
  'trainer-ended-summary',
  'participant-loading',
  'participant-left',
  'participant-ended',
  'participant-no-presentation',
  'signage-text-content',
  'signage-image-content',
  'signage-webpage-content',
  'signage-quiz-priority',
  'signage-alert-priority',
  'participant-overflow'
]);

// One scenario per screen/state in the spec's User experience. `state` selects
// the stub response set; `expectedText` is the visible marker the capture run
// asserts; `action.clickText` clicks the visible button with that text before
// the screenshot; `measure` prints viewport overflow metrics.
const scenarios = [
  {
    name: 'S-1-trainer-presentation',
    state: 'trainer-presentation',
    role: 'Admin',
    url: '/training',
    width: 1440,
    height: 900,
    expectedText: 'Aktif eğitim oturumu'
  },
  {
    name: 'S-2-trainer-start-form',
    state: 'trainer-start-form',
    role: 'Admin',
    url: '/training',
    width: 1440,
    height: 900,
    expectedText: 'Yeni eğitim oturumu'
  },
  {
    name: 'S-3-participant-mobile-390',
    state: 'participant-active',
    role: 'Participant',
    url: '/training/join',
    width: 390,
    height: 844,
    mobile: true,
    measure: true,
    expectedText: 'Ayrıl'
  },
  {
    name: 'S-4-signage-training-broadcast',
    state: 'signage-training-broadcast',
    role: 'Viewer',
    url: '/screen',
    width: 1920,
    height: 1080,
    expectedText: 'Canlı Eğitim'
  },
  {
    name: 'S-5-participant-overflow-stress-390',
    state: 'participant-overflow',
    role: 'Participant',
    url: '/training/join',
    width: 390,
    height: 844,
    mobile: true,
    measure: true,
    title:
      'Yüksekte çalışma güvenliği, kişisel koruyucu donanım kullanımı ve acil durum tahliye prosedürleri hakkında kapsamlı bilgilendirme',
    body:
      'Bu eğitim oturumunda yüksekte çalışma sırasında alınması gereken tüm güvenlik önlemleri, kişisel koruyucu donanımların doğru kullanımı, acil durum tahliye yolları, toplanma alanları ve ilk yardım müdahaleleri ayrıntılı biçimde ele alınmaktadır. Katılımcıların eğitim boyunca dikkat etmesi gereken kurallar ve yapılması yasak davranışlar örneklerle açıklanmaktadır.',
    expectedText: 'Ayrıl'
  },
  {
    name: 'S-6-participant-nojoin',
    state: 'participant-nojoin',
    role: 'Participant',
    url: '/training/join',
    width: 390,
    height: 844,
    mobile: true,
    expectedText: 'Eğitime katıl'
  },
  {
    name: 'S-7-signage-no-presentation',
    state: 'signage-no-presentation',
    role: 'Viewer',
    url: '/screen',
    width: 1920,
    height: 1080,
    expectedText: 'Canlı Eğitim'
  },
  {
    name: 'S-8-trainer-server-error',
    state: 'trainer-server-error',
    role: 'Admin',
    url: '/training',
    width: 1440,
    height: 900,
    expectedText: 'Sunucu hatası'
  },
  {
    name: 'S-9-trainer-first-content',
    state: 'trainer-first-content',
    role: 'Admin',
    url: '/training',
    width: 1440,
    height: 900,
    expectedText: 'Aktif eğitim oturumu'
  },
  {
    name: 'S-10-trainer-last-content',
    state: 'trainer-last-content',
    role: 'Admin',
    url: '/training',
    width: 1440,
    height: 900,
    expectedText: 'Aktif eğitim oturumu'
  },
  {
    name: 'S-11-trainer-advance-error',
    state: 'trainer-advance-error',
    role: 'Admin',
    url: '/training',
    width: 1440,
    height: 900,
    action: { clickText: 'Sonraki' },
    expectedText: 'ilerletilemedi'
  },
  {
    name: 'S-12-trainer-ended-summary',
    state: 'trainer-ended-summary',
    role: 'Admin',
    url: '/training',
    width: 1440,
    height: 900,
    expectedText: 'Eğitim özeti'
  },
  {
    name: 'S-13-participant-loading',
    state: 'participant-loading',
    role: 'Participant',
    url: '/training/join',
    width: 390,
    height: 844,
    mobile: true,
    expectedText: 'Yükleniyor'
  },
  {
    name: 'S-14-participant-left',
    state: 'participant-left',
    role: 'Participant',
    url: '/training/join',
    width: 390,
    height: 844,
    mobile: true,
    expectedText: 'Eğitimden ayrıldınız'
  },
  {
    name: 'S-15-participant-ended',
    state: 'participant-ended',
    role: 'Participant',
    url: '/training/join',
    width: 390,
    height: 844,
    mobile: true,
    expectedText: 'Eğitim sona erdi'
  },
  {
    name: 'S-16-participant-no-presentation',
    state: 'participant-no-presentation',
    role: 'Participant',
    url: '/training/join',
    width: 390,
    height: 844,
    mobile: true,
    expectedText: 'Ayrıl'
  },
  {
    name: 'S-17-signage-text-content',
    state: 'signage-text-content',
    role: 'Viewer',
    url: '/screen',
    width: 1920,
    height: 1080,
    expectedText: 'Güvenlik önce gelir'
  },
  {
    name: 'S-18-signage-image-content',
    state: 'signage-image-content',
    role: 'Viewer',
    url: '/screen',
    width: 1920,
    height: 1080,
    expectedText: 'Görüntü içeriği'
  },
  {
    name: 'S-19-signage-webpage-content',
    state: 'signage-webpage-content',
    role: 'Viewer',
    url: '/screen',
    width: 1920,
    height: 1080,
    expectedText: 'Web sayfası içeriği'
  },
  {
    name: 'S-20-signage-quiz-priority',
    state: 'signage-quiz-priority',
    role: 'Viewer',
    url: '/screen',
    width: 1920,
    height: 1080,
    expectedText: 'Doğru cevap'
  },
  {
    name: 'S-21-signage-alert-priority',
    state: 'signage-alert-priority',
    role: 'Viewer',
    url: '/screen',
    width: 1920,
    height: 1080,
    expectedText: 'Bakım uyarısı'
  }
];

const REQUIRED_SCENARIO_NAMES = Object.freeze(scenarios.map((scenario) => scenario.name));

module.exports = { scenarios, REQUIRED_SCENARIO_NAMES, STATE_KEYS };
