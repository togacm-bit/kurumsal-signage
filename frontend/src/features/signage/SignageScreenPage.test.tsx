import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { SignageScreenPage } from './SignageScreenPage';

interface ScreenAlertPayload {
  level: 'Info' | 'Warning' | 'Critical';
  title: string;
  message: string;
  sentAtUtc: string;
  expiresAtUtc: string;
  remainingSeconds: number;
}

interface AlertHubHandlers {
  onAlertChanged: (alert: ScreenAlertPayload | null) => void;
  onScreenChanged?: () => void;
  onReconnected?: () => void;
}

const alertHubMock = vi.hoisted(() => ({
  handlers: null as AlertHubHandlers | null,
  start: vi.fn(async () => {}),
  stop: vi.fn(async () => {})
}));

vi.mock('../../shared/api/alertHub', () => ({
  createSignageAlertConnection: vi.fn((handlers: AlertHubHandlers) => {
    alertHubMock.handlers = handlers;
    return { start: alertHubMock.start, stop: alertHubMock.stop };
  })
}));

interface QuizHubHandlers {
  onPublicStateChanged?: (state: unknown) => void;
  onReconnected?: () => void;
}

interface TrainingHubHandlers {
  onSessionChanged?: (session: unknown) => void;
  onParticipantsChanged?: (participants: unknown[]) => void;
  onMediaChanged?: () => void;
  onReconnected?: () => void;
}

const quizHubMock = vi.hoisted(() => ({
  handlers: null as QuizHubHandlers | null,
  start: vi.fn(async () => {}),
  stop: vi.fn(async () => {})
}));

const trainingHubMock = vi.hoisted(() => ({
  handlers: null as TrainingHubHandlers | null,
  start: vi.fn(async () => {}),
  stop: vi.fn(async () => {})
}));

vi.mock('../../shared/api/quizLiveHub', () => ({
  createQuizLiveConnection: vi.fn((handlers: QuizHubHandlers) => {
    quizHubMock.handlers = handlers;
    return { start: quizHubMock.start, stop: quizHubMock.stop };
  })
}));

vi.mock('../../shared/api/trainingHub', () => ({
  createTrainingConnection: vi.fn((handlers: TrainingHubHandlers) => {
    trainingHubMock.handlers = handlers;
    return { start: trainingHubMock.start, stop: trainingHubMock.stop };
  })
}));

const adapterMock = vi.hoisted(() => {
  interface AdapterOptions {
    requestToken?: (request: unknown) => Promise<{ token: string }>;
    onRemoteTrack?: (event: unknown) => void;
    onRemoteTrackRemoved?: (event: unknown) => void;
    onState?: (event: unknown) => void;
    onError?: (error: unknown) => void;
  }
  class FakeAdapter {
    options: AdapterOptions;
    openKeys = new Set<string>();
    openCalls: Array<{ key: string; spec: Record<string, unknown> }> = [];
    requestedTokens: string[] = [];
    closeAllCalls = 0;

    constructor(options: AdapterOptions) {
      this.options = options;
      state.instances.push(this);
    }

    isOpen(key: string) {
      return this.openKeys.has(key);
    }

    keys() {
      return [...this.openKeys];
    }

    async open(key: string, spec: Record<string, unknown>) {
      this.openCalls.push({ key, spec });
      this.openKeys.add(key);
      if (this.options.requestToken) {
        const token = await this.options.requestToken({ room: spec.room });
        this.requestedTokens.push(token.token);
      }
      this.options.onState?.({ key, status: 'connected' });
    }

    async setSources() {}

    async refreshAll() {}

    async close(key: string) {
      this.openKeys.delete(key);
    }

    async closeAll() {
      this.closeAllCalls += 1;
      this.openKeys.clear();
    }

    emitRemoteTrack(event: unknown) {
      this.options.onRemoteTrack?.(event);
    }

    emitRemoteTrackRemoved(event: unknown) {
      this.options.onRemoteTrackRemoved?.(event);
    }

    emitState(status: string) {
      this.options.onState?.({ key: 'signage', status });
    }
  }
  const state = { instances: [] as FakeAdapter[] };
  return { FakeAdapter, state };
});

vi.mock('../../shared/media/liveKitAdapter', () => ({
  LiveKitMediaAdapter: adapterMock.FakeAdapter
}));

function emitAlert(alert: ScreenAlertPayload | null) {
  act(() => {
    alertHubMock.handlers?.onAlertChanged(alert);
  });
}

async function emitQuizStateChanged() {
  await act(async () => {
    quizHubMock.handlers?.onPublicStateChanged?.(null);
  });
}

async function emitTrainingSessionChanged() {
  await act(async () => {
    trainingHubMock.handlers?.onSessionChanged?.(null);
  });
}

function liveQuestion(overrides: Partial<Record<string, unknown>> = {}): Record<string, unknown> {
  return {
    id: 'q1',
    order: 1,
    totalQuestions: 3,
    text: 'Koruyucu eldiven ne zaman giyilir?',
    options: ['Her zaman', 'Sadece kaynak işinde'],
    isOpen: true,
    durationSeconds: 20,
    remainingSeconds: 20,
    correctAnswer: null,
    ...overrides
  };
}

function liveQuiz(question: Record<string, unknown> | null = liveQuestion()): Record<string, unknown> {
  return {
    sessionId: 's1',
    startedAtUtc: '2026-12-20T10:00:00Z',
    currentQuestion: question
  };
}

function liveTraining(overrides: Partial<Record<string, unknown>> = {}): Record<string, unknown> {
  return {
    id: 't1',
    title: 'Yangın güvenliği',
    description: 'Kısa bilgilendirme',
    equipmentNames: ['Yangın söndürücü', 'Kişisel koruyucu donanım (KKD)'],
    startedAtUtc: '2026-12-20T10:00:00Z',
    ...overrides
  };
}

function liveBroadcast(overrides: Partial<Record<string, unknown>> = {}): Record<string, unknown> {
  return { quiz: null, training: null, ...overrides };
}

function screenAlert(overrides: Partial<ScreenAlertPayload> = {}): ScreenAlertPayload {
  return {
    level: 'Warning',
    title: 'Bakım uyarısı',
    message: 'Hattında bakım yapılacak.',
    sentAtUtc: '2026-12-15T10:30:00Z',
    expiresAtUtc: '2026-12-15T10:31:00Z',
    remainingSeconds: 30,
    ...overrides
  };
}

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

function screenPayload(overrides: Partial<Record<string, unknown>> = {}): Record<string, unknown> {
  return {
    counterConfigured: true,
    daysWithoutAccident: 42,
    infoText: 'Güvenli ve sağlıklı günler dileriz.',
    weather: null,
    contents: [],
    alert: null,
    ...overrides
  };
}

function content(overrides: Partial<Record<string, unknown>> = {}): Record<string, unknown> {
  return {
    id: 'c1',
    type: 'Text',
    title: 'Duyuru',
    body: 'Duyuru gövdesi',
    url: null,
    durationSeconds: 10,
    mediaUrl: null,
    ...overrides
  };
}

function stubScreenFetch(body: unknown = screenPayload(), status = 200) {
  return vi.fn(async () => jsonResponse(body, status));
}

function stubMatchMedia(portrait: boolean) {
  vi.stubGlobal('matchMedia', vi.fn(() => ({
    matches: portrait,
    addEventListener: vi.fn(),
    removeEventListener: vi.fn()
  })));
}

describe('SignageScreenPage', () => {
  beforeEach(() => {
    // shouldAdvanceTime: testing-library'nin bekleme döngüsü gerçek zamanla ilerlesin;
    // bileşen interval'leri advanceTimersByTimeAsync ile tetiklenir.
    vi.useFakeTimers({ shouldAdvanceTime: true });
    vi.setSystemTime(new Date('2026-12-15T10:30:00Z'));
    alertHubMock.handlers = null;
    alertHubMock.start.mockClear();
    alertHubMock.stop.mockClear();
    quizHubMock.handlers = null;
    quizHubMock.start.mockClear();
    quizHubMock.stop.mockClear();
    trainingHubMock.handlers = null;
    trainingHubMock.start.mockClear();
    trainingHubMock.stop.mockClear();
    adapterMock.state.instances = [];
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('shows the counter value, the Istanbul clock and the info text', async () => {
    vi.stubGlobal('fetch', stubScreenFetch());

    render(<SignageScreenPage />);

    expect(await screen.findByTestId('days-without-accident')).toHaveTextContent('42');
    expect(screen.getByText('Kazasız Gün')).toBeInTheDocument();
    expect(screen.getByText('Güvenli ve sağlıklı günler dileriz.')).toBeInTheDocument();
    // 10:30 UTC = 13:30 Europe/Istanbul.
    expect(screen.getByTestId('screen-clock')).toHaveTextContent('13:30');
  });

  it('shows the loading state while the screen data is being fetched', () => {
    // Yanıt gelmeden önce: açık yükleme durumu (plan 0003, I-2 — spec'in listelediği state).
    vi.stubGlobal('fetch', vi.fn(() => new Promise<Response>(() => {})));

    render(<SignageScreenPage />);

    expect(screen.getByRole('status')).toHaveTextContent('Yükleniyor...');
  });

  it('shows the unconfigured state when the counter is not set up', async () => {
    vi.stubGlobal(
      'fetch',
      stubScreenFetch(screenPayload({ counterConfigured: false, daysWithoutAccident: null }))
    );

    render(<SignageScreenPage />);

    expect(await screen.findByText('Sayaç yapılandırılmadı')).toBeInTheDocument();
  });

  it('shows an explicit error state when the screen data cannot be fetched', async () => {
    vi.stubGlobal('fetch', stubScreenFetch({}, 500));

    render(<SignageScreenPage />);

    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent(
      'Ekran bilgileri alınamadı, yeniden deneniyor.'
    ));
  });

  it('does not render the weather widget when there is no weather data', async () => {
    vi.stubGlobal('fetch', stubScreenFetch());

    render(<SignageScreenPage />);

    await screen.findByTestId('days-without-accident');
    expect(screen.queryByLabelText('Hava durumu')).not.toBeInTheDocument();
    expect(screen.queryByRole('group', { name: 'Hava durumu' })).not.toBeInTheDocument();
  });

  it('shows the weather widget when the screen payload includes weather', async () => {
    vi.stubGlobal(
      'fetch',
      stubScreenFetch(
        screenPayload({ weather: { description: 'Parçalı bulutlu', temperatureC: 13 } })
      )
    );

    render(<SignageScreenPage />);

    const widget = await screen.findByRole('group', { name: 'Hava durumu' });
    expect(widget).toHaveTextContent('Parçalı bulutlu · 13°C');
  });

  it('does not call an external weather service directly', async () => {
    const fetchMock = vi.fn(async (_input: RequestInfo | URL, _init?: RequestInit) =>
      jsonResponse(
        screenPayload({ weather: { description: 'Açık', temperatureC: 20 } })
      )
    );
    vi.stubGlobal('fetch', fetchMock);

    render(<SignageScreenPage />);

    expect(await screen.findByRole('group', { name: 'Hava durumu' })).toHaveTextContent(
      'Açık · 20°C'
    );
    expect(fetchMock).toHaveBeenCalled();
    for (const [input] of fetchMock.mock.calls) {
      expect(String(input)).toBe('/api/signage/screen');
    }
  });

  it('refreshes weather on the next poll', async () => {
    let weather: { description: string; temperatureC: number } | null = null;
    vi.stubGlobal(
      'fetch',
      vi.fn(async () => jsonResponse(screenPayload({ weather })))
    );

    render(<SignageScreenPage />);
    expect(await screen.findByTestId('days-without-accident')).toHaveTextContent('42');
    expect(screen.queryByRole('group', { name: 'Hava durumu' })).not.toBeInTheDocument();

    weather = { description: 'Yağmurlu', temperatureC: 11 };
    await act(async () => {
      vi.setSystemTime(new Date('2026-12-16T05:00:00Z'));
      await vi.advanceTimersByTimeAsync(60_000);
    });

    expect(screen.getByRole('group', { name: 'Hava durumu' })).toHaveTextContent(
      'Yağmurlu · 11°C'
    );
  });

  it('renders weather in landscape and portrait', async () => {
    for (const portrait of [false, true]) {
      stubMatchMedia(portrait);
      vi.stubGlobal(
        'fetch',
        stubScreenFetch(screenPayload({ weather: { description: 'Açık', temperatureC: 20 } }))
      );

      const view = render(<SignageScreenPage />);
      expect(await screen.findByRole('group', { name: 'Hava durumu' })).toHaveTextContent(
        'Açık · 20°C'
      );
      expect(screen.getByLabelText('Ekran kenar alanı')).toBeInTheDocument();
      expect(screen.getByRole('main')).toHaveAttribute(
        'data-orientation',
        portrait ? 'portrait' : 'landscape'
      );
      view.unmount();
    }
  });

  it('renders a readable layout in landscape and portrait orientations', async () => {
    for (const portrait of [false, true]) {
      stubMatchMedia(portrait);
      vi.stubGlobal('fetch', stubScreenFetch());

      const view = render(<SignageScreenPage />);
      expect(await screen.findByTestId('days-without-accident')).toBeInTheDocument();
      expect(screen.getByLabelText('Ekran kenar alanı')).toBeInTheDocument();
      expect(screen.getByLabelText('Ekran bilgi metni')).toBeInTheDocument();
      expect(screen.getByRole('main')).toHaveAttribute(
        'data-orientation',
        portrait ? 'portrait' : 'landscape'
      );
      view.unmount();
    }
  });

  it('refreshes the counter on a new calendar day via polling', async () => {
    let days = 42;
    vi.stubGlobal(
      'fetch',
      vi.fn(async () => jsonResponse(screenPayload({ daysWithoutAccident: days })))
    );

    render(<SignageScreenPage />);
    expect(await screen.findByTestId('days-without-accident')).toHaveTextContent('42');

    // Yeni takvim günü başlar; sunucu artık bir fazlasını döner, açık ekran polling ile alır.
    days = 43;
    await act(async () => {
      vi.setSystemTime(new Date('2026-12-16T05:00:00Z'));
      await vi.advanceTimersByTimeAsync(60_000);
    });
    expect(screen.getByTestId('days-without-accident')).toHaveTextContent('43');
  });

  it('stops polling when the screen is unmounted', async () => {
    // Unmount sonrası interval temizlenir; ilerleyen zaman artık fetch tetiklemez
    // (plan 0003, I-3 — 7/24 açık ekranda bellek/fetch şişmesi, plan I-6).
    const fetchMock = stubScreenFetch();
    vi.stubGlobal('fetch', fetchMock);

    const view = render(<SignageScreenPage />);
    expect(await screen.findByTestId('days-without-accident')).toHaveTextContent('42');
    view.unmount();

    await act(async () => {
      await vi.advanceTimersByTimeAsync(120_000);
    });
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it('shows active contents in order and rotates after each duration', async () => {
    vi.stubGlobal(
      'fetch',
      stubScreenFetch(
        screenPayload({
          infoText: 'Gizlenen bilgi metni',
          contents: [
            content({ id: 'a', title: 'Birinci', body: 'Birinci gövde', durationSeconds: 5 }),
            content({ id: 'b', title: 'İkinci', body: 'İkinci gövde', durationSeconds: 15 })
          ]
        })
      )
    );

    render(<SignageScreenPage />);

    expect(await screen.findByText('Birinci gövde')).toBeInTheDocument();
    expect(screen.queryByText('Gizlenen bilgi metni')).not.toBeInTheDocument();

    // 5 saniyelik içerik süresi dolmadan değişmez.
    await act(async () => {
      await vi.advanceTimersByTimeAsync(4_000);
    });
    expect(screen.getByText('Birinci gövde')).toBeInTheDocument();

    await act(async () => {
      await vi.advanceTimersByTimeAsync(1_000);
    });
    expect(await screen.findByText('İkinci gövde')).toBeInTheDocument();
    expect(screen.queryByText('Birinci gövde')).not.toBeInTheDocument();

    // 15 saniye sonra son içerikten ilkine dönülür.
    await act(async () => {
      await vi.advanceTimersByTimeAsync(14_000);
    });
    expect(screen.getByText('İkinci gövde')).toBeInTheDocument();

    await act(async () => {
      await vi.advanceTimersByTimeAsync(1_000);
    });
    expect(await screen.findByText('Birinci gövde')).toBeInTheDocument();
  });

  it('keeps long content duration across screen polls', async () => {
    const fetchMock = stubScreenFetch(
      screenPayload({
        contents: [
          content({ id: 'a', title: 'Uzun birinci', body: 'Birinci gövde', durationSeconds: 120 }),
          content({ id: 'b', title: 'Uzun ikinci', body: 'İkinci gövde', durationSeconds: 120 })
        ]
      })
    );
    vi.stubGlobal('fetch', fetchMock);

    render(<SignageScreenPage />);
    expect(await screen.findByText('Birinci gövde')).toBeInTheDocument();

    // 60. saniyedeki poll aynı içerik imzasıyla gelir; döngü başa almaz, sayaç devam eder.
    await act(async () => {
      await vi.advanceTimersByTimeAsync(60_000);
    });
    expect(fetchMock).toHaveBeenCalledTimes(2);
    expect(screen.getByText('Birinci gövde')).toBeInTheDocument();

    await act(async () => {
      await vi.advanceTimersByTimeAsync(59_000);
    });
    expect(screen.getByText('Birinci gövde')).toBeInTheDocument();

    await act(async () => {
      await vi.advanceTimersByTimeAsync(1_000);
    });
    expect(await screen.findByText('İkinci gövde')).toBeInTheDocument();
  });

  it('renders all content types correctly', async () => {
    const cases: { item: Record<string, unknown>; assert: () => Promise<void> | void }[] = [
      {
        item: content({ id: 't', type: 'Text', title: 'Metin başlığı', body: 'Metin gövdesi' }),
        assert: async () => {
          expect(await screen.findByRole('heading', { name: 'Metin başlığı' })).toBeInTheDocument();
          expect(screen.getByText('Metin gövdesi')).toBeInTheDocument();
        }
      },
      {
        item: content({
          id: 'i',
          type: 'Image',
          title: 'Görsel başlık',
          body: null,
          mediaUrl: '/api/signage/contents/i/file'
        }),
        assert: async () => {
          const image = await screen.findByRole('img', { name: 'Görsel başlık' });
          expect(image).toHaveAttribute('src', '/api/signage/contents/i/file');
        }
      },
      {
        item: content({
          id: 'v',
          type: 'Video',
          title: 'Video başlık',
          body: null,
          mediaUrl: '/api/signage/contents/v/file'
        }),
        assert: async () => {
          const video = (await screen.findByLabelText('Video başlık')) as HTMLVideoElement;
          expect(video.tagName).toBe('VIDEO');
          expect(video).toHaveAttribute('src', '/api/signage/contents/v/file');
          expect(video.muted).toBe(true);
          expect(video).toHaveAttribute('autoplay');
          expect(video).toHaveAttribute('playsinline');
        }
      },
      {
        item: content({
          id: 's',
          type: 'Slide',
          title: 'Slayt başlığı',
          body: 'Slayt gövdesi',
          mediaUrl: '/api/signage/contents/s/file'
        }),
        assert: async () => {
          expect(await screen.findByRole('heading', { name: 'Slayt başlığı' })).toBeInTheDocument();
          expect(screen.getByText('Slayt gövdesi')).toBeInTheDocument();
          expect(screen.getByRole('img', { name: 'Slayt başlığı' })).toHaveAttribute(
            'src',
            '/api/signage/contents/s/file'
          );
        }
      },
      {
        item: content({
          id: 'p',
          type: 'Pdf',
          title: 'PDF başlık',
          body: null,
          mediaUrl: '/api/signage/contents/p/file'
        }),
        assert: async () => {
          const frame = await screen.findByTitle('PDF başlık');
          expect(frame.tagName).toBe('IFRAME');
          expect(frame).toHaveAttribute('src', '/api/signage/contents/p/file');
          expect(frame).not.toHaveAttribute('sandbox');
        }
      },
      {
        item: content({
          id: 'w',
          type: 'WebPage',
          title: 'Web başlık',
          body: null,
          url: 'https://example.com/isg',
          mediaUrl: null
        }),
        assert: async () => {
          const frame = await screen.findByTitle('Web başlık');
          expect(frame.tagName).toBe('IFRAME');
          expect(frame).toHaveAttribute('src', 'https://example.com/isg');
          expect(frame).toHaveAttribute('sandbox', '');
          expect(frame).toHaveAttribute('referrerpolicy', 'no-referrer');
        }
      }
    ];

    for (const testCase of cases) {
      vi.stubGlobal('fetch', stubScreenFetch(screenPayload({ contents: [testCase.item] })));
      const view = render(<SignageScreenPage />);
      await testCase.assert();
      view.unmount();
    }
  });

  it('renders web content in a sandboxed iframe', async () => {
    vi.stubGlobal(
      'fetch',
      stubScreenFetch(
        screenPayload({
          contents: [
            content({
              id: 'w1',
              type: 'WebPage',
              title: 'İSG portalı',
              body: null,
              url: 'https://example.com/isg',
              durationSeconds: 10,
              mediaUrl: null
            })
          ]
        })
      )
    );

    render(<SignageScreenPage />);

    const frame = await screen.findByTitle('İSG portalı');
    expect(frame).toHaveAttribute('sandbox', '');
    expect(frame).toHaveAttribute('referrerpolicy', 'no-referrer');
    expect(frame).toHaveAttribute('src', 'https://example.com/isg');
  });

  it('skips image and video content that fails to load', async () => {
    vi.stubGlobal(
      'fetch',
      stubScreenFetch(
        screenPayload({
          contents: [
            content({
              id: 'img',
              type: 'Image',
              title: 'Bozuk görsel',
              body: null,
              mediaUrl: '/api/signage/contents/img/file'
            }),
            content({
              id: 'vid',
              type: 'Video',
              title: 'Bozuk video',
              body: null,
              mediaUrl: '/api/signage/contents/vid/file'
            }),
            content({ id: 'txt', type: 'Text', title: 'Metin', body: 'Sağlam içerik' })
          ]
        })
      )
    );

    render(<SignageScreenPage />);

    const image = await screen.findByRole('img', { name: 'Bozuk görsel' });
    fireEvent.error(image);

    // Görsel atlanır, sıradaki içerik (video) gösterilir.
    const video = (await screen.findByLabelText('Bozuk video')) as HTMLVideoElement;
    expect(screen.queryByRole('img', { name: 'Bozuk görsel' })).not.toBeInTheDocument();

    fireEvent.error(video);

    expect(await screen.findByText('Sağlam içerik')).toBeInTheDocument();
    expect(screen.queryByLabelText('Bozuk video')).not.toBeInTheDocument();
  });

  it('falls back to info text when there is no active content', async () => {
    vi.stubGlobal(
      'fetch',
      stubScreenFetch(screenPayload({ infoText: 'Aktif içerik yok', contents: [] }))
    );

    render(<SignageScreenPage />);

    expect(await screen.findByText('Aktif içerik yok')).toBeInTheDocument();
    expect(screen.queryByRole('img')).not.toBeInTheDocument();
    expect(document.querySelector('iframe')).toBeNull();
  });

  it('tolerates payload without contents', async () => {
    const legacyPayload = screenPayload({ infoText: 'Eski payload bilgi metni' });
    delete legacyPayload.contents;
    vi.stubGlobal('fetch', stubScreenFetch(legacyPayload));

    render(<SignageScreenPage />);

    expect(await screen.findByText('Eski payload bilgi metni')).toBeInTheDocument();
    expect(screen.getByRole('alert')).toBeEmptyDOMElement();
  });

  it('clears deleted content on the next poll', async () => {
    let contents = [
      content({ id: 'a', title: 'Kalacak', body: 'Kalacak gövde', durationSeconds: 10 }),
      content({ id: 'b', title: 'Silinecek', body: 'Silinecek gövde', durationSeconds: 10 })
    ];
    vi.stubGlobal(
      'fetch',
      vi.fn(async () => jsonResponse(screenPayload({ contents })))
    );

    render(<SignageScreenPage />);
    expect(await screen.findByText('Kalacak gövde')).toBeInTheDocument();

    await act(async () => {
      await vi.advanceTimersByTimeAsync(10_000);
    });
    expect(await screen.findByText('Silinecek gövde')).toBeInTheDocument();

    // Sunucu silinen içeriği artık dönmez; 60 sn'lik poll döngüden çıkarır.
    contents = contents.filter((item) => item.id === 'a');
    await act(async () => {
      await vi.advanceTimersByTimeAsync(50_000);
    });

    expect(await screen.findByText('Kalacak gövde')).toBeInTheDocument();
    expect(screen.queryByText('Silinecek gövde')).not.toBeInTheDocument();
  });

  it('falls back to info text when every content fails to load and retries on next poll', async () => {
    const fetchMock = stubScreenFetch(
      screenPayload({
        infoText: 'Yedek bilgi metni',
        contents: [
          content({
            id: 'img',
            type: 'Image',
            title: 'Bozuk görsel',
            body: null,
            mediaUrl: '/api/signage/contents/img/file'
          }),
          content({
            id: 'vid',
            type: 'Video',
            title: 'Bozuk video',
            body: null,
            mediaUrl: '/api/signage/contents/vid/file'
          })
        ]
      })
    );
    vi.stubGlobal('fetch', fetchMock);

    render(<SignageScreenPage />);

    fireEvent.error(await screen.findByRole('img', { name: 'Bozuk görsel' }));
    fireEvent.error(await screen.findByLabelText('Bozuk video'));

    expect(await screen.findByText('Yedek bilgi metni')).toBeInTheDocument();
    expect(screen.queryByRole('img', { name: 'Bozuk görsel' })).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Bozuk video')).not.toBeInTheDocument();

    // Sonraki poll başarısız kümeyi sıfırlar ve içerikleri yeniden dener.
    await act(async () => {
      await vi.advanceTimersByTimeAsync(60_000);
    });

    expect(await screen.findByLabelText('Bozuk video')).toBeInTheDocument();
    expect(screen.queryByText('Yedek bilgi metni')).not.toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledTimes(2);
  });

  it('shows alert card with level, title and message over the content', async () => {
    vi.stubGlobal(
      'fetch',
      stubScreenFetch(
        screenPayload({
          infoText: 'Gizlenen bilgi metni',
          weather: { description: 'Açık', temperatureC: 20 },
          contents: [content({ id: 'a', title: 'İçerik', body: 'İçerik gövdesi' })],
          alert: screenAlert({
            level: 'Warning',
            title: 'Bakım uyarısı',
            message: 'Hattında bakım yapılacak.'
          })
        })
      )
    );

    render(<SignageScreenPage />);

    const card = await screen.findByTestId('screen-alert');
    expect(card).not.toHaveAttribute('role');
    await waitFor(() =>
      expect(screen.getByRole('alert')).toHaveTextContent('Hattında bakım yapılacak.')
    );
    expect(card).toHaveAttribute('data-level', 'Warning');
    expect(within(card).getByText('Uyarı')).toBeInTheDocument();
    expect(within(card).getByText('Bakım uyarısı')).toBeInTheDocument();
    expect(within(card).getByText('Hattında bakım yapılacak.')).toBeInTheDocument();
    expect(screen.queryByText('İçerik gövdesi')).not.toBeInTheDocument();
    expect(screen.queryByText('Gizlenen bilgi metni')).not.toBeInTheDocument();

    // Kenar alan (sayaç, saat, hava durumu) değişmeden görünür.
    expect(screen.getByTestId('days-without-accident')).toHaveTextContent('42');
    expect(screen.getByTestId('screen-clock')).toHaveTextContent('13:30');
    expect(screen.getByRole('group', { name: 'Hava durumu' })).toHaveTextContent('Açık · 20°C');
  });

  it('renders alert text as plain text without interpreting HTML', async () => {
    const htmlMessage = '<b>kalın</b> <script>alert(1)</script>';
    const htmlTitle = '<img src=x onerror=alert(1)>';
    vi.stubGlobal(
      'fetch',
      stubScreenFetch(
        screenPayload({
          alert: screenAlert({ title: htmlTitle, message: htmlMessage })
        })
      )
    );

    render(<SignageScreenPage />);

    const card = await screen.findByTestId('screen-alert');
    expect(within(card).getByText(htmlTitle)).toBeInTheDocument();
    expect(within(card).getByText(htmlMessage)).toBeInTheDocument();
    expect(card.querySelector('b')).toBeNull();
    expect(card.querySelector('script')).toBeNull();
    expect(card.querySelector('img')).toBeNull();
  });

  it('shows a hub alert above the screen error state', async () => {
    vi.stubGlobal('fetch', stubScreenFetch({}, 500));

    render(<SignageScreenPage />);
    expect(await screen.findByText('Ekran bilgileri alınamadı, yeniden deneniyor.', { selector: 'p' })).toBeInTheDocument();

    emitAlert(screenAlert({ level: 'Critical', title: 'Tahliye', message: 'Binayı terk edin.' }));

    const card = await screen.findByTestId('screen-alert');
    expect(within(card).getByText('Tahliye')).toBeInTheDocument();
    expect(within(card).getByText('Acil')).toBeInTheDocument();
    expect(screen.getByText('Ekran bilgileri alınamadı, yeniden deneniyor.', { selector: 'p' })).toBeInTheDocument();
  });

  it('pauses content rotation during alert and resumes with remaining time', async () => {
    vi.stubGlobal(
      'fetch',
      stubScreenFetch(
        screenPayload({
          contents: [
            content({ id: 'a', title: 'Birinci', body: 'Birinci gövde', durationSeconds: 10 }),
            content({ id: 'b', title: 'İkinci', body: 'İkinci gövde', durationSeconds: 10 })
          ]
        })
      )
    );

    render(<SignageScreenPage />);
    expect(await screen.findByText('Birinci gövde')).toBeInTheDocument();

    // 6 saniye geçer, 4 saniye kaldı; uyarı gelir ve döngü duraklar.
    await act(async () => {
      await vi.advanceTimersByTimeAsync(6_000);
    });
    emitAlert(screenAlert({ title: 'Duraklatıcı', remainingSeconds: 20 }));
    expect(await screen.findByTestId('screen-alert')).toBeInTheDocument();
    expect(screen.queryByText('Birinci gövde')).not.toBeInTheDocument();

    // Uyarı görünürken 10 saniye geçse de içerik süresi işlemez.
    await act(async () => {
      await vi.advanceTimersByTimeAsync(10_000);
    });
    expect(screen.getByTestId('screen-alert')).toBeInTheDocument();
    expect(screen.queryByText('İkinci gövde')).not.toBeInTheDocument();

    // Erken kaldırma: aynı içerik kalan 4 saniyesiyle devam eder.
    emitAlert(null);
    expect(await screen.findByText('Birinci gövde')).toBeInTheDocument();

    await act(async () => {
      await vi.advanceTimersByTimeAsync(3_000);
    });
    expect(screen.getByText('Birinci gövde')).toBeInTheDocument();

    await act(async () => {
      await vi.advanceTimersByTimeAsync(1_000);
    });
    expect(await screen.findByText('İkinci gövde')).toBeInTheDocument();
  });

  it('resumes info text fallback when alert clears with no active content', async () => {
    vi.stubGlobal(
      'fetch',
      stubScreenFetch(screenPayload({ infoText: 'Yedek bilgi metni', contents: [] }))
    );

    render(<SignageScreenPage />);
    expect(await screen.findByText('Yedek bilgi metni')).toBeInTheDocument();

    emitAlert(screenAlert({ title: 'Geçici uyarı', remainingSeconds: 10 }));
    expect(await screen.findByTestId('screen-alert')).toBeInTheDocument();
    expect(screen.queryByText('Yedek bilgi metni')).not.toBeInTheDocument();

    await act(async () => {
      await vi.advanceTimersByTimeAsync(10_000);
    });

    expect(await screen.findByText('Yedek bilgi metni')).toBeInTheDocument();
    expect(screen.queryByTestId('screen-alert')).not.toBeInTheDocument();
  });

  it('hides the alert when its countdown ends and when cleared by hub', async () => {
    vi.stubGlobal(
      'fetch',
      stubScreenFetch(screenPayload({ infoText: 'Normal akış', contents: [] }))
    );

    render(<SignageScreenPage />);
    await screen.findByText('Normal akış');

    emitAlert(screenAlert({ title: 'Kısa uyarı', remainingSeconds: 5 }));
    expect(await screen.findByText('Kısa uyarı')).toBeInTheDocument();

    await act(async () => {
      await vi.advanceTimersByTimeAsync(5_000);
    });
    expect(screen.queryByTestId('screen-alert')).not.toBeInTheDocument();
    expect(screen.getByText('Normal akış')).toBeInTheDocument();

    emitAlert(
      screenAlert({
        title: 'Kaldırılacak uyarı',
        sentAtUtc: '2026-12-15T10:31:00Z',
        remainingSeconds: 30
      })
    );
    expect(await screen.findByText('Kaldırılacak uyarı')).toBeInTheDocument();

    emitAlert(null);
    expect(screen.queryByTestId('screen-alert')).not.toBeInTheDocument();
    expect(screen.getByText('Normal akış')).toBeInTheDocument();
  });

  it('ignores a stale screen payload after the alert is cleared', async () => {
    const clearedAlert = screenAlert({
      title: 'Kalkmış uyarı',
      sentAtUtc: '2026-12-15T10:30:05Z',
      remainingSeconds: 30
    });
    let payload = screenPayload({ infoText: 'Normal akış', contents: [] });
    vi.stubGlobal(
      'fetch',
      vi.fn(async () => jsonResponse(payload))
    );

    render(<SignageScreenPage />);
    await screen.findByText('Normal akış');

    emitAlert(clearedAlert);
    expect(await screen.findByText('Kalkmış uyarı')).toBeInTheDocument();
    emitAlert(null);
    expect(screen.queryByTestId('screen-alert')).not.toBeInTheDocument();

    // 60 sn poll, kaldırılmış uyarıyı hâlâ taşıyan bayat bir payload döner: yok sayılır.
    payload = screenPayload({
      infoText: 'Normal akış',
      contents: [],
      alert: clearedAlert
    });
    await act(async () => {
      await vi.advanceTimersByTimeAsync(60_000);
    });

    expect(screen.queryByTestId('screen-alert')).not.toBeInTheDocument();
    expect(screen.getByText('Normal akış')).toBeInTheDocument();
  });

  it('shows a shorter new alert sent after an early-cancelled longer alert', async () => {
    const longerAlert = screenAlert({
      level: 'Info',
      title: 'Uzun uyarı',
      sentAtUtc: '2026-12-15T10:30:05Z',
      expiresAtUtc: '2026-12-15T10:35:05Z',
      remainingSeconds: 300
    });
    const shorterNewAlert = screenAlert({
      level: 'Critical',
      title: 'Kısa yeni uyarı',
      message: 'Acele edin.',
      sentAtUtc: '2026-12-15T10:30:20Z',
      expiresAtUtc: '2026-12-15T10:30:50Z',
      remainingSeconds: 30
    });

    let payload = screenPayload({ infoText: 'Normal akış', contents: [] });
    vi.stubGlobal(
      'fetch',
      vi.fn(async () => jsonResponse(payload))
    );

    render(<SignageScreenPage />);
    await screen.findByText('Normal akış');

    emitAlert(longerAlert);
    expect(await screen.findByText('Uzun uyarı')).toBeInTheDocument();

    // Erken kaldırma.
    emitAlert(null);
    expect(screen.queryByTestId('screen-alert')).not.toBeInTheDocument();

    // Daha kısa süreli (daha erken biten) yeni uyarı sonraki payload ile gelir; bastırılmaz.
    payload = screenPayload({ infoText: 'Normal akış', contents: [], alert: shorterNewAlert });
    await act(async () => {
      await vi.advanceTimersByTimeAsync(60_000);
    });

    expect(await screen.findByText('Kısa yeni uyarı')).toBeInTheDocument();
    expect(screen.getByText('Acele edin.')).toBeInTheDocument();
    expect(screen.queryByText('Uzun uyarı')).not.toBeInTheDocument();
  });

  it('renders long alert text and all level labels', async () => {
    const cases: { level: ScreenAlertPayload['level']; label: string }[] = [
      { level: 'Info', label: 'Bilgi' },
      { level: 'Warning', label: 'Uyarı' },
      { level: 'Critical', label: 'Acil' }
    ];

    for (const testCase of cases) {
      const longTitle = 'B'.repeat(120);
      const longMessage = 'M'.repeat(500);
      vi.stubGlobal(
        'fetch',
        stubScreenFetch(
          screenPayload({
            alert: screenAlert({ level: testCase.level, title: longTitle, message: longMessage })
          })
        )
      );

      const view = render(<SignageScreenPage />);
      const card = await screen.findByTestId('screen-alert');
      expect(card).toHaveAttribute('data-level', testCase.level);
      expect(within(card).getByText(testCase.label)).toBeInTheDocument();
      expect(within(card).getByText(longTitle)).toBeInTheDocument();
      expect(within(card).getByText(longMessage)).toBeInTheDocument();
      const titleEl = within(card).getByText(longTitle);
      expect(titleEl).toHaveStyle({ overflowWrap: 'anywhere', whiteSpace: 'pre-wrap' });
      view.unmount();
    }
  });

  it('ignores screen payload that arrives after a hub event while fetching', async () => {
    let resolvePoll: ((response: Response) => void) | null = null;
    let calls = 0;
    const fetchMock = vi.fn(async () => {
      calls += 1;
      if (calls === 1) {
        return jsonResponse(screenPayload({ infoText: 'İlk veri', contents: [] }));
      }

      return new Promise<Response>((resolve) => {
        resolvePoll = resolve;
      });
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<SignageScreenPage />);
    expect(await screen.findByText('İlk veri')).toBeInTheDocument();

    // 60 sn poll başlar ve yanıtı beklerken hub'dan yeni uyarı gelir.
    await act(async () => {
      await vi.advanceTimersByTimeAsync(60_000);
    });
    expect(resolvePoll).not.toBeNull();

    emitAlert(
      screenAlert({
        title: 'Hub uyarısı',
        sentAtUtc: '2026-12-15T10:32:00Z',
        remainingSeconds: 30
      })
    );
    expect(await screen.findByText('Hub uyarısı')).toBeInTheDocument();

    // Fetch sırasında alınmış, uyarısız gecikmiş payload gelir: uyarıyı ezmez.
    await act(async () => {
      resolvePoll!(
        jsonResponse(screenPayload({ infoText: 'Gecikmiş veri', contents: [], alert: null }))
      );
    });

    expect(screen.getByTestId('screen-alert')).toBeInTheDocument();
    expect(screen.getByText('Hub uyarısı')).toBeInTheDocument();
    // Payload'ın uyarısız hali uygulanmış olsaydı kart kalkar ve bilgi metni görünürdü.
    expect(screen.queryByText('Gecikmiş veri')).not.toBeInTheDocument();
  });

  it('resyncs screen data after hub reconnect', async () => {
    let payload = screenPayload({ infoText: 'Eski veri', contents: [] });
    const fetchMock = vi.fn(async () => jsonResponse(payload));
    vi.stubGlobal('fetch', fetchMock);

    render(<SignageScreenPage />);
    expect(await screen.findByText('Eski veri')).toBeInTheDocument();

    payload = screenPayload({ infoText: 'Taze veri', contents: [], alert: null });

    await act(async () => {
      alertHubMock.handlers?.onReconnected?.();
    });

    expect(await screen.findByText('Taze veri')).toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledTimes(2);
  });

  it('stops the alert hub connection on unmount', async () => {
    vi.stubGlobal('fetch', stubScreenFetch());

    const view = render(<SignageScreenPage />);
    expect(await screen.findByTestId('days-without-accident')).toBeInTheDocument();
    expect(alertHubMock.start).toHaveBeenCalledTimes(1);

    view.unmount();

    expect(alertHubMock.stop).toHaveBeenCalledTimes(1);
  });

  it('renders open live quiz question with order, options and countdown without interaction', async () => {
    vi.stubGlobal(
      'fetch',
      stubScreenFetch(
        screenPayload({
          infoText: 'Normal yayın',
          contents: [content({ id: 'a', title: 'Duyuru', body: 'Duyuru gövdesi' })],
          broadcast: liveBroadcast({ quiz: liveQuiz() })
        })
      )
    );

    render(<SignageScreenPage />);

    const quiz = await screen.findByTestId('screen-live-quiz');
    expect(within(quiz).getByRole('heading', { level: 2, name: 'Canlı Sınav' })).toBeInTheDocument();
    expect(within(quiz).getByTestId('live-quiz-order')).toHaveTextContent('Soru 1 / 3');
    expect(within(quiz).getByTestId('live-quiz-text')).toHaveTextContent(
      'Koruyucu eldiven ne zaman giyilir?'
    );
    expect(within(quiz).getByTestId('live-quiz-option-A')).toHaveTextContent('A) Her zaman');
    expect(within(quiz).getByTestId('live-quiz-option-B')).toHaveTextContent('B) Sadece kaynak işinde');
    expect(within(quiz).getByTestId('live-quiz-remaining')).toHaveTextContent('Kalan süre: 20 sn');
    expect(within(quiz).getByTestId('live-quiz-remaining')).not.toHaveAttribute('aria-label');
    expect(within(quiz).queryByTestId('live-quiz-correct-marker')).not.toBeInTheDocument();
    expect(within(quiz).queryAllByRole('button')).toHaveLength(0);
    expect(within(quiz).queryAllByRole('radio')).toHaveLength(0);
    expect(screen.queryByText('Duyuru gövdesi')).not.toBeInTheDocument();

    await act(async () => {
      await vi.advanceTimersByTimeAsync(1_000);
    });
    expect(within(quiz).getByTestId('live-quiz-remaining')).toHaveTextContent('19 sn');
  });

  it('counts down and reloads closed question with marked correct answer', async () => {
    let payload = screenPayload({
      broadcast: liveBroadcast({ quiz: liveQuiz(liveQuestion({ remainingSeconds: 2 })) })
    });
    vi.stubGlobal('fetch', vi.fn(async () => jsonResponse(payload)));

    render(<SignageScreenPage />);

    expect(await screen.findByTestId('live-quiz-remaining')).toHaveTextContent('2 sn');
    await act(async () => {
      await vi.advanceTimersByTimeAsync(1_000);
    });
    expect(screen.getByTestId('live-quiz-remaining')).toHaveTextContent('1 sn');

    payload = screenPayload({
      broadcast: liveBroadcast({
        quiz: liveQuiz(
          liveQuestion({ isOpen: false, remainingSeconds: 0, correctAnswer: 'B' })
        )
      })
    });
    await act(async () => {
      await vi.advanceTimersByTimeAsync(1_000);
    });

    expect(await screen.findByTestId('live-quiz-correct-marker')).toHaveTextContent('Doğru cevap');
    expect(screen.getByTestId('live-quiz-option-B')).toHaveAttribute('data-correct', 'true');
    expect(screen.getByTestId('live-quiz-option-A')).toHaveAttribute('data-correct', 'false');
    expect(within(screen.getByTestId('live-quiz-option-B')).getByText('Doğru cevap')).toBeInTheDocument();
    // AC-2: doğru seçenek renkten bağımsız biçimsel olarak da ayrışır (4px çerçeve + kalın yazı).
    const correctStyle = screen.getByTestId('live-quiz-option-B').getAttribute('style') ?? '';
    const wrongStyle = screen.getByTestId('live-quiz-option-A').getAttribute('style') ?? '';
    expect(correctStyle).toContain('border: 4px solid var(--ks-color-feedback-success-border)');
    expect(correctStyle).toContain('font-weight: var(--ks-font-weight-bold)');
    expect(wrongStyle).toContain('border: 2px solid var(--ks-color-border-control)');
    expect(wrongStyle).toContain('font-weight: var(--ks-font-weight-regular)');
    expect(screen.queryByTestId('live-quiz-remaining')).not.toBeInTheDocument();
  });

  it('next question replaces and quiz end removes the live view', async () => {
    let payload = screenPayload({ broadcast: liveBroadcast({ quiz: liveQuiz() }) });
    vi.stubGlobal('fetch', vi.fn(async () => jsonResponse(payload)));

    render(<SignageScreenPage />);
    expect(await screen.findByTestId('live-quiz-text')).toHaveTextContent(
      'Koruyucu eldiven ne zaman giyilir?'
    );

    payload = screenPayload({
      broadcast: liveBroadcast({
        quiz: liveQuiz(
          liveQuestion({ id: 'q2', order: 2, text: 'İkinci soru metni', remainingSeconds: 30 })
        )
      })
    });
    await emitQuizStateChanged();

    expect(await screen.findByTestId('live-quiz-text')).toHaveTextContent('İkinci soru metni');
    expect(screen.getByTestId('live-quiz-order')).toHaveTextContent('Soru 2 / 3');
    expect(screen.getByTestId('live-quiz-remaining')).toHaveTextContent('30 sn');

    payload = screenPayload({ infoText: 'Normal yayına dönüldü', broadcast: liveBroadcast() });
    await emitQuizStateChanged();

    expect(await screen.findByText('Normal yayına dönüldü')).toBeInTheDocument();
    expect(screen.queryByTestId('screen-live-quiz')).not.toBeInTheDocument();
  });

  it('renders live training with title, optional description, equipment names and Istanbul start time', async () => {
    vi.stubGlobal(
      'fetch',
      stubScreenFetch(screenPayload({ broadcast: liveBroadcast({ training: liveTraining() }) }))
    );

    const first = render(<SignageScreenPage />);

    const training = await screen.findByTestId('screen-live-training');
    expect(
      within(training).getByRole('heading', { level: 2, name: 'Canlı Eğitim' })
    ).toBeInTheDocument();
    expect(within(training).getByTestId('live-training-title')).toHaveTextContent(
      'Yangın güvenliği'
    );
    expect(within(training).getByTestId('live-training-description')).toHaveTextContent(
      'Kısa bilgilendirme'
    );
    expect(within(training).getByTestId('live-training-equipment')).toHaveTextContent(
      'Ekipmanlar: Yangın söndürücü, Kişisel koruyucu donanım (KKD)'
    );
    expect(within(training).getByTestId('live-training-equipment')).not.toHaveAttribute(
      'aria-label'
    );
    // 20.12.2026 10:00 UTC = 13:00 Europe/Istanbul.
    expect(within(training).getByTestId('live-training-started-at')).toHaveTextContent(
      'Başlangıç: 20.12.2026 13:00'
    );
    expect(within(training).getByTestId('live-training-started-at')).not.toHaveAttribute(
      'aria-label'
    );
    first.unmount();

    vi.stubGlobal(
      'fetch',
      stubScreenFetch(
        screenPayload({
          broadcast: liveBroadcast({ training: liveTraining({ description: null }) })
        })
      )
    );
    render(<SignageScreenPage />);

    expect(await screen.findByTestId('screen-live-training')).toBeInTheDocument();
    expect(screen.queryByTestId('live-training-description')).not.toBeInTheDocument();
  });

  it('prioritises alert over live broadcast and quiz over training', async () => {
    let payload = screenPayload({
      alert: screenAlert({ title: 'Acil duyuru' }),
      broadcast: liveBroadcast({ quiz: liveQuiz(), training: liveTraining() })
    });
    vi.stubGlobal('fetch', vi.fn(async () => jsonResponse(payload)));

    render(<SignageScreenPage />);

    expect(await screen.findByTestId('screen-alert')).toHaveTextContent('Acil duyuru');
    expect(screen.queryByTestId('screen-live-quiz')).not.toBeInTheDocument();
    expect(screen.queryByTestId('screen-live-training')).not.toBeInTheDocument();

    emitAlert(null);

    expect(await screen.findByTestId('screen-live-quiz')).toBeInTheDocument();
    expect(screen.queryByTestId('screen-live-training')).not.toBeInTheDocument();

    payload = screenPayload({
      broadcast: liveBroadcast({ quiz: null, training: liveTraining() })
    });
    await emitQuizStateChanged();

    expect(await screen.findByTestId('screen-live-training')).toBeInTheDocument();
    expect(screen.queryByTestId('screen-live-quiz')).not.toBeInTheDocument();
  });

  it('pauses content rotation while live broadcast is visible and resumes remaining time', async () => {
    let payload = screenPayload({
      contents: [
        content({ id: 'a', title: 'Birinci', body: 'Birinci gövde', durationSeconds: 10 }),
        content({ id: 'b', title: 'İkinci', body: 'İkinci gövde', durationSeconds: 10 })
      ]
    });
    vi.stubGlobal('fetch', vi.fn(async () => jsonResponse(payload)));

    render(<SignageScreenPage />);
    expect(await screen.findByText('Birinci gövde')).toBeInTheDocument();

    // 6 saniye geçer, 4 saniye kaldı; canlı yayın gelir ve döngü duraklar.
    await act(async () => {
      await vi.advanceTimersByTimeAsync(6_000);
    });
    payload = screenPayload({
      contents: [
        content({ id: 'a', title: 'Birinci', body: 'Birinci gövde', durationSeconds: 10 }),
        content({ id: 'b', title: 'İkinci', body: 'İkinci gövde', durationSeconds: 10 })
      ],
      broadcast: liveBroadcast({ quiz: liveQuiz(liveQuestion({ remainingSeconds: 60 })) })
    });
    await emitQuizStateChanged();

    expect(await screen.findByTestId('screen-live-quiz')).toBeInTheDocument();
    expect(screen.queryByText('Birinci gövde')).not.toBeInTheDocument();

    await act(async () => {
      await vi.advanceTimersByTimeAsync(10_000);
    });
    expect(screen.getByTestId('screen-live-quiz')).toBeInTheDocument();
    expect(screen.queryByText('İkinci gövde')).not.toBeInTheDocument();

    // Yayın biter: aynı içerik kalan 4 saniyesiyle devam eder.
    payload = screenPayload({
      contents: [
        content({ id: 'a', title: 'Birinci', body: 'Birinci gövde', durationSeconds: 10 }),
        content({ id: 'b', title: 'İkinci', body: 'İkinci gövde', durationSeconds: 10 })
      ],
      broadcast: liveBroadcast()
    });
    await emitQuizStateChanged();

    expect(await screen.findByText('Birinci gövde')).toBeInTheDocument();
    await act(async () => {
      await vi.advanceTimersByTimeAsync(3_000);
    });
    expect(screen.getByText('Birinci gövde')).toBeInTheDocument();

    await act(async () => {
      await vi.advanceTimersByTimeAsync(1_000);
    });
    expect(await screen.findByText('İkinci gövde')).toBeInTheDocument();
  });

  it('refreshes screen state on quiz and training hub events', async () => {
    let payload = screenPayload({ infoText: 'İlk durum', contents: [] });
    const fetchMock = vi.fn(async () => jsonResponse(payload));
    vi.stubGlobal('fetch', fetchMock);

    render(<SignageScreenPage />);
    expect(await screen.findByText('İlk durum')).toBeInTheDocument();
    expect(quizHubMock.start).toHaveBeenCalledTimes(1);
    expect(trainingHubMock.start).toHaveBeenCalledTimes(1);

    payload = screenPayload({
      infoText: 'Sınav durumu',
      contents: [],
      broadcast: liveBroadcast({ quiz: liveQuiz() })
    });
    await emitQuizStateChanged();
    expect(await screen.findByTestId('screen-live-quiz')).toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledTimes(2);

    payload = screenPayload({
      contents: [],
      broadcast: liveBroadcast({ training: liveTraining() })
    });
    await emitTrainingSessionChanged();
    expect(await screen.findByTestId('screen-live-training')).toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledTimes(3);
  });

  it('keeps working when live hub connections fail and refreshes within the poll interval', async () => {
    let payload = screenPayload({ infoText: 'Hub olayı gelmedi', contents: [] });
    vi.stubGlobal('fetch', vi.fn(async () => jsonResponse(payload)));

    render(<SignageScreenPage />);
    expect(await screen.findByText('Hub olayı gelmedi')).toBeInTheDocument();

    payload = screenPayload({
      contents: [],
      broadcast: liveBroadcast({ quiz: liveQuiz() })
    });
    await act(async () => {
      await vi.advanceTimersByTimeAsync(60_000);
    });

    expect(await screen.findByTestId('screen-live-quiz')).toBeInTheDocument();
    expect(
      screen.queryByText('Ekran bilgileri alınamadı, yeniden deneniyor.')
    ).not.toBeInTheDocument();
  });

  it('keeps side panel and wraps long live broadcast text without overflow at 390px', async () => {
    vi.stubGlobal('innerWidth', 390);
    const longText = 'Çok uzun soru metni '.repeat(25);
    const longOption = 'Çok uzun seçenek metni '.repeat(10);
    vi.stubGlobal(
      'fetch',
      stubScreenFetch(
        screenPayload({
          weather: { description: 'Açık', temperatureC: 20 },
          broadcast: liveBroadcast({
            quiz: liveQuiz(liveQuestion({ text: longText, options: [longOption, 'Kısa seçenek'] }))
          })
        })
      )
    );

    render(<SignageScreenPage />);

    const quiz = await screen.findByTestId('screen-live-quiz');
    expect(screen.getByTestId('days-without-accident')).toHaveTextContent('42');
    expect(screen.getByTestId('screen-clock')).toHaveTextContent('13:30');
    expect(screen.getByRole('group', { name: 'Hava durumu' })).toHaveTextContent('Açık · 20°C');
    expect(within(quiz).getByTestId('live-quiz-text')).toHaveTextContent(longText.trim());
    expect(within(quiz).getByTestId('live-quiz-text')).toHaveStyle({
      whiteSpace: 'pre-wrap',
      overflowWrap: 'anywhere'
    });
    expect(within(quiz).getByTestId('live-quiz-option-A')).toHaveStyle({
      overflowWrap: 'anywhere',
      whiteSpace: 'pre-wrap'
    });
    expect(quiz).toHaveStyle({ maxWidth: '100%' });
  });

  it('supports portrait layout with live broadcast', async () => {
    stubMatchMedia(true);
    vi.stubGlobal(
      'fetch',
      stubScreenFetch(screenPayload({ broadcast: liveBroadcast({ training: liveTraining() }) }))
    );

    render(<SignageScreenPage />);

    expect(await screen.findByTestId('screen-live-training')).toBeInTheDocument();
    expect(screen.getByRole('main')).toHaveAttribute('data-orientation', 'portrait');
    expect(screen.getByLabelText('Ekran kenar alanı')).toBeInTheDocument();
  });

  it('renders live broadcast headings, text correct-answer marker and existing error states', async () => {
    vi.stubGlobal(
      'fetch',
      stubScreenFetch(
        screenPayload({
          broadcast: liveBroadcast({
            quiz: liveQuiz(
              liveQuestion({ isOpen: false, remainingSeconds: 0, correctAnswer: 'B' })
            )
          })
        })
      )
    );

    const first = render(<SignageScreenPage />);

    expect(
      await screen.findByRole('heading', { level: 2, name: 'Canlı Sınav' })
    ).toBeInTheDocument();
    expect(screen.getByTestId('live-quiz-correct-marker')).toHaveTextContent('Doğru cevap');
    expect(screen.getByTestId('live-quiz-option-B')).toHaveAttribute('data-correct', 'true');
    first.unmount();

    vi.stubGlobal(
      'fetch',
      stubScreenFetch(screenPayload({ broadcast: liveBroadcast({ training: liveTraining() }) }))
    );
    const second = render(<SignageScreenPage />);
    expect(
      await screen.findByRole('heading', { level: 2, name: 'Canlı Eğitim' })
    ).toBeInTheDocument();
    second.unmount();

    vi.stubGlobal('fetch', stubScreenFetch({ title: 'Sunucu hatası' }, 500));
    render(<SignageScreenPage />);
    const error = await screen.findByText('Ekran bilgileri alınamadı, yeniden deneniyor.', {
      selector: 'p'
    });
    expect(error).not.toHaveAttribute('role');
    expect(error).not.toHaveTextContent('Exception');
    expect(error).not.toHaveTextContent('at ');
    await waitFor(() =>
      expect(screen.getByRole('alert')).toHaveTextContent(
        'Ekran bilgileri alınamadı, yeniden deneniyor.'
      )
    );
  });

  it('refreshes weather details on the next poll', async () => {
    let weather: Record<string, unknown> = {
      description: 'Parçalı bulutlu',
      temperatureC: 13,
      details: []
    };
    vi.stubGlobal('fetch', vi.fn(async () => jsonResponse(screenPayload({ weather }))));

    render(<SignageScreenPage />);
    const widget = await screen.findByRole('group', { name: 'Hava durumu' });
    expect(widget).toHaveTextContent('Parçalı bulutlu · 13°C');
    expect(screen.queryByText('Nem: %48')).not.toBeInTheDocument();

    weather = {
      description: 'Parçalı bulutlu',
      temperatureC: 13,
      details: [
        { key: 'humidity', label: 'Nem', value: '%48' },
        { key: 'wind-direction', label: 'Rüzgâr yönü', value: 'KB' }
      ]
    };
    await act(async () => {
      await vi.advanceTimersByTimeAsync(60_000);
    });

    expect(await screen.findByText('Nem: %48')).toBeInTheDocument();
    expect(screen.getByText('Rüzgâr yönü: KB')).toBeInTheDocument();
  });

  it('renders weather details in landscape and portrait without overflow', async () => {
    const details = [
      { key: 'feels-like', label: 'Hissedilen', value: '15°C' },
      { key: 'humidity', label: 'Nem', value: '%48' },
      { key: 'wind-speed', label: 'Rüzgâr', value: '12 km/sa' },
      { key: 'wind-direction', label: 'Rüzgâr yönü', value: 'KB' },
      { key: 'precipitation', label: 'Yağış', value: '0,5 mm' }
    ];

    for (const portrait of [false, true]) {
      stubMatchMedia(portrait);
      vi.stubGlobal(
        'fetch',
        stubScreenFetch(
          screenPayload({ weather: { description: 'Parçalı bulutlu', temperatureC: 13, details } })
        )
      );

      const view = render(<SignageScreenPage />);
      const widget = await screen.findByRole('group', { name: 'Hava durumu' });
      expect(widget).toHaveTextContent('Parçalı bulutlu · 13°C');
      expect(within(widget).getAllByRole('listitem').map((item) => item.textContent)).toEqual([
        'Hissedilen: 15°C',
        'Nem: %48',
        'Rüzgâr: 12 km/sa',
        'Rüzgâr yönü: KB',
        'Yağış: 0,5 mm'
      ]);
      expect(within(widget).getByRole('list')).toHaveStyle({ overflowWrap: 'anywhere' });
      expect(screen.getByLabelText('Ekran kenar alanı')).toBeInTheDocument();
      expect(screen.getByRole('main')).toHaveAttribute(
        'data-orientation',
        portrait ? 'portrait' : 'landscape'
      );
      view.unmount();
    }
  });

  it('offers no answer controls on live quiz', async () => {
    vi.stubGlobal(
      'fetch',
      stubScreenFetch(screenPayload({ broadcast: liveBroadcast({ quiz: liveQuiz() }) }))
    );

    render(<SignageScreenPage />);

    const quiz = await screen.findByTestId('screen-live-quiz');
    expect(within(quiz).queryAllByRole('button')).toHaveLength(0);
    expect(within(quiz).queryAllByRole('radio')).toHaveLength(0);
    expect(within(quiz).queryAllByRole('checkbox')).toHaveLength(0);
    expect(within(quiz).queryAllByRole('textbox')).toHaveLength(0);
    expect(quiz.querySelectorAll('button, input, form, select, textarea')).toHaveLength(0);
  });

  function livePresentation(overrides: Partial<Record<string, unknown>> = {}): Record<string, unknown> {
    return {
      position: 1,
      total: 2,
      type: 'Text',
      title: 'Sunum başlığı',
      body: 'Sunum gövdesi',
      url: null,
      mediaUrl: null,
      ...overrides
    };
  }

  it('shows live training presentation with title and X/N while keeping training title', async () => {
    vi.stubGlobal(
      'fetch',
      stubScreenFetch(
        screenPayload({
          broadcast: liveBroadcast({
            training: liveTraining({ presentation: livePresentation() })
          })
        })
      )
    );

    render(<SignageScreenPage />);

    const training = await screen.findByTestId('screen-live-training');
    expect(within(training).getByTestId('live-training-title')).toHaveTextContent('Yangın güvenliği');
    expect(
      within(training).getByTestId('live-training-presentation-position')
    ).toHaveTextContent('Sunum içeriği: 1 / 2');
    const presentation = within(training).getByTestId('live-training-presentation');
    expect(within(presentation).getByRole('heading', { name: 'Sunum başlığı' })).toBeInTheDocument();
    expect(within(presentation).getByText('Sunum gövdesi')).toBeInTheDocument();
    // Sunum varken 0014 eğitim ayrıntıları (açıklama/ekipman) yerini sunuma bırakır.
    expect(within(training).queryByTestId('live-training-description')).not.toBeInTheDocument();
    expect(within(training).queryByTestId('live-training-equipment')).not.toBeInTheDocument();
  });

  it('renders image, pdf and sandboxed web page training presentation types', async () => {
    vi.stubGlobal(
      'fetch',
      stubScreenFetch(
        screenPayload({
          broadcast: liveBroadcast({
            training: liveTraining({
              presentation: livePresentation({
                type: 'Image',
                title: 'Görsel slayt',
                body: null,
                mediaUrl: '/api/training/presentation/t1/items/1/file'
              })
            })
          })
        })
      )
    );
    const imageView = render(<SignageScreenPage />);
    const image = (await screen.findByRole('img', { name: 'Görsel slayt' })) as HTMLImageElement;
    expect(image.tagName).toBe('IMG');
    expect(image).toHaveAttribute('src', '/api/training/presentation/t1/items/1/file');
    imageView.unmount();

    vi.stubGlobal(
      'fetch',
      stubScreenFetch(
        screenPayload({
          broadcast: liveBroadcast({
            training: liveTraining({
              presentation: livePresentation({
                position: 2,
                total: 2,
                type: 'Pdf',
                title: 'Talimat PDF',
                body: null,
                mediaUrl: '/api/training/presentation/t1/items/2/file'
              })
            })
          })
        })
      )
    );
    const pdfView = render(<SignageScreenPage />);
    const pdf = (await screen.findByTitle('Talimat PDF')) as HTMLIFrameElement;
    expect(pdf.tagName).toBe('IFRAME');
    expect(pdf).toHaveAttribute('src', '/api/training/presentation/t1/items/2/file');
    expect(pdf).not.toHaveAttribute('sandbox');
    pdfView.unmount();

    vi.stubGlobal(
      'fetch',
      stubScreenFetch(
        screenPayload({
          broadcast: liveBroadcast({
            training: liveTraining({
              presentation: livePresentation({
                type: 'WebPage',
                title: 'Web içerik',
                body: null,
                url: 'https://example.com/guvenlik'
              })
            })
          })
        })
      )
    );
    render(<SignageScreenPage />);
    const web = (await screen.findByTitle('Web içerik')) as HTMLIFrameElement;
    expect(web).toHaveAttribute('src', 'https://example.com/guvenlik');
    expect(web).toHaveAttribute('sandbox', '');
    expect(web).toHaveAttribute('referrerpolicy', 'no-referrer');
  });

  it('shows player controls when autoplay of a training presentation video is rejected', async () => {
    const playSpy = vi
      .spyOn(HTMLMediaElement.prototype, 'play')
      .mockRejectedValue(new Error('Autoplay blocked'));
    vi.stubGlobal(
      'fetch',
      stubScreenFetch(
        screenPayload({
          broadcast: liveBroadcast({
            training: liveTraining({
              presentation: livePresentation({
                type: 'Video',
                title: 'Eğitim videosu',
                body: null,
                mediaUrl: '/api/training/presentation/t1/items/1/file'
              })
            })
          })
        })
      )
    );

    render(<SignageScreenPage />);

    const video = (await screen.findByLabelText('Eğitim videosu')) as HTMLVideoElement;
    await waitFor(() => expect(video.controls).toBe(true));
    expect(video).toHaveAttribute('src', '/api/training/presentation/t1/items/1/file');
    expect(video.muted).toBe(true);
    expect(playSpy).toHaveBeenCalled();
  });

  it('keeps the 0014 live training view when presentation is null or empty', async () => {
    vi.stubGlobal(
      'fetch',
      stubScreenFetch(
        screenPayload({
          broadcast: liveBroadcast({ training: liveTraining({ presentation: null }) })
        })
      )
    );

    render(<SignageScreenPage />);

    const training = await screen.findByTestId('screen-live-training');
    expect(within(training).getByTestId('live-training-description')).toHaveTextContent(
      'Kısa bilgilendirme'
    );
    expect(within(training).getByTestId('live-training-equipment')).toBeInTheDocument();
    expect(within(training).queryByTestId('live-training-presentation')).not.toBeInTheDocument();
    expect(within(training).queryByTestId('live-training-presentation-position')).not.toBeInTheDocument();
    expect(training.querySelectorAll('video, img, iframe')).toHaveLength(0);
  });

  it('refreshes contents, settings, counter and weather on ScreenChanged without waiting for the 60 s poll', async () => {
    let payload = screenPayload({
      contents: [content({ id: 'c1', title: 'İlk içerik', body: 'İlk gövde' })]
    });
    const fetchMock = vi.fn(async () => jsonResponse(payload));
    vi.stubGlobal('fetch', fetchMock);

    render(<SignageScreenPage />);
    expect(await screen.findByText('İlk gövde')).toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledTimes(1);

    // Sunucuda içerik/ayar/sayaç/hava durumu değişti; ekran sinyali alır, 60 sn timer ilerlemez.
    payload = screenPayload({
      daysWithoutAccident: 1,
      weather: { description: 'Yağmurlu', temperatureC: 11 },
      contents: [content({ id: 'c2', title: 'Yeni içerik', body: 'Yeni gövde' })]
    });
    await act(async () => {
      alertHubMock.handlers?.onScreenChanged?.();
    });

    expect(await screen.findByText('Yeni gövde')).toBeInTheDocument();
    expect(screen.getByTestId('days-without-accident')).toHaveTextContent('1');
    expect(screen.getByRole('group', { name: 'Hava durumu' })).toHaveTextContent(
      'Yağmurlu · 11°C'
    );
    expect(fetchMock).toHaveBeenCalledTimes(2);
  });

  it('ignores a stale screen response when a newer refresh resolves first', async () => {
    let resolveFirst: (response: Response) => void = () => {};
    let resolveSecond: (response: Response) => void = () => {};
    const fetchMock = vi
      .fn()
      .mockImplementationOnce(
        () =>
          new Promise<Response>((resolve) => {
            resolveFirst = resolve;
          })
      )
      .mockImplementationOnce(
        () =>
          new Promise<Response>((resolve) => {
            resolveSecond = resolve;
          })
      );
    vi.stubGlobal('fetch', fetchMock);

    render(<SignageScreenPage />);
    expect(fetchMock).toHaveBeenCalledTimes(1);

    await act(async () => {
      alertHubMock.handlers?.onScreenChanged?.();
    });
    expect(fetchMock).toHaveBeenCalledTimes(2);

    await act(async () => {
      resolveSecond(
        jsonResponse(screenPayload({ contents: [content({ id: 'c2', body: 'Son gövde' })] }))
      );
    });
    expect(await screen.findByText('Son gövde')).toBeInTheDocument();

    // İlk (eski) istek sonradan döner; en son istek kazanır, eski içerik ekranı ezmez.
    await act(async () => {
      resolveFirst(
        jsonResponse(screenPayload({ contents: [content({ id: 'c1', body: 'Eski gövde' })] }))
      );
    });
    expect(screen.queryByText('Eski gövde')).not.toBeInTheDocument();
    expect(screen.getByText('Son gövde')).toBeInTheDocument();
  });

  it('renders trainer media with audio gesture fallback and never participant media', async () => {
    const media = {
      url: 'wss://livekit.factory.local',
      room: 'training-t1',
      token: 'signage-token',
      expiresAtUtc: '2026-12-20T10:02:00Z'
    };
    vi.stubGlobal(
      'fetch',
      stubScreenFetch(
        screenPayload({
          broadcast: liveBroadcast({
            training: {
              ...liveTraining(),
              media,
              participants: [{ displayName: 'Ayşe Yılmaz' }]
            }
          })
        })
      )
    );
    const playSpy = vi
      .spyOn(HTMLMediaElement.prototype, 'play')
      .mockRejectedValueOnce(new DOMException('blocked', 'NotAllowedError'))
      .mockResolvedValue(undefined);

    render(<SignageScreenPage />);
    expect(await screen.findByTestId('screen-live-training')).toBeInTheDocument();
    await waitFor(() => expect(adapterMock.state.instances.length).toBeGreaterThan(0));
    const adapter = adapterMock.state.instances[0];
    expect(adapter.openCalls).toEqual([{ key: 'signage', spec: { room: 'main', publishSources: [] } }]);

    const videoTrack = { id: 'trainer-video' } as unknown as MediaStreamTrack;
    act(() => {
      adapter.emitRemoteTrack({
        key: 'signage',
        identity: 'user-trainer',
        kind: 'video',
        track: videoTrack
      });
    });
    expect(await screen.findByTestId('signage-trainer-video')).toBeInTheDocument();
    expect((screen.getByTestId('signage-trainer-video') as HTMLVideoElement).muted).toBe(true);

    const audioTrack = { id: 'trainer-audio' } as unknown as MediaStreamTrack;
    act(() => {
      adapter.emitRemoteTrack({
        key: 'signage',
        identity: 'user-trainer',
        kind: 'audio',
        track: audioTrack
      });
    });
    fireEvent.click(await screen.findByRole('button', { name: 'Sesi aç' }));
    await waitFor(() =>
      expect(screen.queryByRole('button', { name: 'Sesi aç' })).not.toBeInTheDocument()
    );
    expect(playSpy).toHaveBeenCalledTimes(2);

    act(() => {
      adapter.emitRemoteTrackRemoved({ key: 'signage', kind: 'video' });
      adapter.emitRemoteTrackRemoved({ key: 'signage', kind: 'audio' });
    });
    await waitFor(() =>
      expect(screen.queryByTestId('signage-trainer-video')).not.toBeInTheDocument()
    );
    expect(screen.queryByTestId('signage-trainer-audio')).not.toBeInTheDocument();
    expect(screen.queryByText('Ayşe Yılmaz')).not.toBeInTheDocument();
    expect(
      adapter.openCalls.every(
        (call) =>
          call.spec.room === 'main' &&
          Array.isArray(call.spec.publishSources) &&
          (call.spec.publishSources as string[]).length === 0
      )
    ).toBe(true);
  });

  it('reconnects signage media with a fresh token after disconnect', async () => {
    let media = {
      url: 'wss://livekit.factory.local',
      room: 'training-t1',
      token: 'signage-token-1',
      expiresAtUtc: '2026-12-20T10:02:00Z'
    };
    let payload = screenPayload({
      broadcast: liveBroadcast({ training: { ...liveTraining(), media } })
    });
    vi.stubGlobal('fetch', vi.fn(async () => jsonResponse(payload)));

    render(<SignageScreenPage />);
    expect(await screen.findByTestId('screen-live-training')).toBeInTheDocument();
    await waitFor(() => expect(adapterMock.state.instances.length).toBeGreaterThan(0));
    const adapter = adapterMock.state.instances[0];
    await waitFor(() => expect(adapter.requestedTokens).toEqual(['signage-token-1']));

    act(() => {
      adapter.emitState('disconnected');
    });
    expect(await screen.findByText('Medya bağlantısı kurulamadı. Yeniden denenecek.', { selector: 'p' })).toBeInTheDocument();

    media = { ...media, token: 'signage-token-2', expiresAtUtc: '2026-12-20T10:04:00Z' };
    payload = screenPayload({
      broadcast: liveBroadcast({ training: { ...liveTraining(), media } })
    });
    await act(async () => {
      trainingHubMock.handlers?.onMediaChanged?.();
    });
    await waitFor(() => expect(adapter.requestedTokens).toContain('signage-token-2'));
    expect(adapter.openCalls.length).toBeGreaterThanOrEqual(2);
  });
});
