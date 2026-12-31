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
  'participant-overflow',
  'weather-settings-location',
  'signage-weather-content',
  'trainer-media-open',
  'trainer-media-floor',
  'participant-media-audio-blocked',
  'participant-floor-granted',
  'participant-floor-revoked',
  'signage-media-open'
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
    expectedText: '1 / 3'
  },
  {
    name: 'S-10-trainer-last-content',
    state: 'trainer-last-content',
    role: 'Admin',
    url: '/training',
    width: 1440,
    height: 900,
    expectedText: '3 / 3'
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
  },
  {
    name: 'S-22-weather-settings-location',
    state: 'weather-settings-location',
    role: 'Admin',
    url: '/signage/weather',
    width: 1440,
    height: 900,
    expectedText: 'Seçili konum: İstanbul'
  },
  {
    name: 'S-35-weather-settings-location-390',
    state: 'weather-settings-location',
    role: 'Admin',
    url: '/signage/weather',
    width: 390,
    height: 844,
    mobile: true,
    measure: true,
    expectedText: 'Seçili konum: İstanbul'
  },
  {
    name: 'S-23-signage-weather',
    state: 'signage-weather-content',
    role: 'Viewer',
    url: '/screen',
    width: 1920,
    height: 1080,
    expectedText: 'Parçalı bulutlu'
  },
  {
    name: 'S-24-trainer-media-open-1440',
    state: 'trainer-media-open',
    role: 'Admin',
    url: '/training',
    width: 1440,
    height: 900,
    measure: true,
    expectedText: 'Kamera açık',
    scrollTo: '[data-testid="training-media-admin"]',
    media: { local: { key: 'main', kinds: ['video', 'audio'] } }
  },
  {
    name: 'S-25-trainer-media-floor-1440',
    state: 'trainer-media-floor',
    role: 'Admin',
    url: '/training',
    width: 1440,
    height: 900,
    measure: true,
    expectedText: 'Söz verilen katılımcılar',
    scrollTo: '[data-testid="training-media-admin"]',
    media: {
      remote: [
        { key: 'floor:user-ayse', kind: 'video' },
        { key: 'floor:user-ayse', kind: 'audio' },
        { key: 'floor:user-mehmet', kind: 'video' },
        { key: 'floor:user-mehmet', kind: 'audio' }
      ]
    }
  },
  {
    name: 'S-26-trainer-media-open-390',
    state: 'trainer-media-open',
    role: 'Admin',
    url: '/training',
    width: 390,
    height: 844,
    mobile: true,
    measure: true,
    expectedText: 'Kamera açık',
    scrollTo: '[data-testid="training-media-admin"]',
    media: { local: { key: 'main', kinds: ['video', 'audio'] } }
  },
  {
    name: 'S-27-trainer-media-floor-390',
    state: 'trainer-media-floor',
    role: 'Admin',
    url: '/training',
    width: 390,
    height: 844,
    mobile: true,
    measure: true,
    expectedText: 'Söz verilen katılımcılar',
    scrollTo: '[data-testid="training-media-admin"]',
    media: {
      remote: [
        { key: 'floor:user-ayse', kind: 'video' },
        { key: 'floor:user-ayse', kind: 'audio' },
        { key: 'floor:user-mehmet', kind: 'video' },
        { key: 'floor:user-mehmet', kind: 'audio' }
      ]
    }
  },
  {
    name: 'S-28-participant-media-audio-blocked-390',
    state: 'participant-media-audio-blocked',
    role: 'Participant',
    url: '/training/join',
    width: 390,
    height: 844,
    mobile: true,
    measure: true,
    expectedText: 'Sesi aç',
    scrollTo: '[data-testid="training-media-participant"]',
    media: {
      remote: [
        { key: 'main', kind: 'video' },
        { key: 'main', kind: 'audio' }
      ],
      audioBlocked: true
    }
  },
  {
    name: 'S-29-participant-media-audio-blocked-1440',
    state: 'participant-media-audio-blocked',
    role: 'Participant',
    url: '/training/join',
    width: 1440,
    height: 900,
    measure: true,
    expectedText: 'Sesi aç',
    scrollTo: '[data-testid="training-media-participant"]',
    media: {
      remote: [
        { key: 'main', kind: 'video' },
        { key: 'main', kind: 'audio' }
      ],
      audioBlocked: true
    }
  },
  {
    name: 'S-30-participant-floor-granted-390',
    state: 'participant-floor-granted',
    role: 'Participant',
    url: '/training/join',
    width: 390,
    height: 844,
    mobile: true,
    measure: true,
    expectedText: 'Söz verildi',
    scrollTo: '[data-testid="training-media-participant"]',
    media: {
      local: { key: 'floor', kinds: ['video'] },
      remote: [
        { key: 'main', kind: 'video' },
        { key: 'main', kind: 'audio' }
      ],
      audioBlocked: true
    }
  },
  {
    name: 'S-31-participant-floor-granted-1440',
    state: 'participant-floor-granted',
    role: 'Participant',
    url: '/training/join',
    width: 1440,
    height: 900,
    measure: true,
    expectedText: 'Söz verildi',
    scrollTo: '[data-testid="training-media-participant"]',
    media: {
      local: { key: 'floor', kinds: ['video'] },
      remote: [
        { key: 'main', kind: 'video' },
        { key: 'main', kind: 'audio' }
      ],
      audioBlocked: true
    }
  },
  {
    name: 'S-32-participant-floor-revoked-390',
    state: 'participant-floor-revoked',
    role: 'Participant',
    url: '/training/join',
    width: 390,
    height: 844,
    mobile: true,
    measure: true,
    action: { clickText: 'Kamerayı aç' },
    expectedText: 'Sözünüz kesildi.',
    scrollTo: '[data-testid="training-media-participant"]',
    media: {
      remote: [
        { key: 'main', kind: 'video' },
        { key: 'main', kind: 'audio' }
      ],
      audioBlocked: true
    }
  },
  {
    name: 'S-33-participant-floor-revoked-1440',
    state: 'participant-floor-revoked',
    role: 'Participant',
    url: '/training/join',
    width: 1440,
    height: 900,
    measure: true,
    action: { clickText: 'Kamerayı aç' },
    expectedText: 'Sözünüz kesildi.',
    scrollTo: '[data-testid="training-media-participant"]',
    media: {
      remote: [
        { key: 'main', kind: 'video' },
        { key: 'main', kind: 'audio' }
      ],
      audioBlocked: true
    }
  },
  {
    name: 'S-34-signage-media-open-1920',
    state: 'signage-media-open',
    role: 'Viewer',
    url: '/screen',
    width: 1920,
    height: 1080,
    expectedText: 'Sesi aç',
    scrollTo: '[data-testid="signage-trainer-media"]',
    media: {
      remote: [
        { key: 'signage', kind: 'video' },
        { key: 'signage', kind: 'audio' }
      ],
      audioBlocked: true
    }
  }
];

// Independent of the catalog entries: renaming or dropping a required scenario must fail the
// catalog test in harness.test.js instead of silently following scenarios.map(...).
const REQUIRED_SCENARIO_NAMES = Object.freeze([
  'S-1-trainer-presentation',
  'S-2-trainer-start-form',
  'S-3-participant-mobile-390',
  'S-4-signage-training-broadcast',
  'S-5-participant-overflow-stress-390',
  'S-6-participant-nojoin',
  'S-7-signage-no-presentation',
  'S-8-trainer-server-error',
  'S-9-trainer-first-content',
  'S-10-trainer-last-content',
  'S-11-trainer-advance-error',
  'S-12-trainer-ended-summary',
  'S-13-participant-loading',
  'S-14-participant-left',
  'S-15-participant-ended',
  'S-16-participant-no-presentation',
  'S-17-signage-text-content',
  'S-18-signage-image-content',
  'S-19-signage-webpage-content',
  'S-20-signage-quiz-priority',
  'S-21-signage-alert-priority',
  'S-22-weather-settings-location',
  'S-23-signage-weather',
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
  'S-34-signage-media-open-1920',
  'S-35-weather-settings-location-390'
]);

module.exports = { scenarios, REQUIRED_SCENARIO_NAMES, STATE_KEYS };
