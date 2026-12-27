import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { TrainingConnectionHandlers } from '../../shared/api/trainingHub';
import { TrainingParticipantPage } from './TrainingParticipantPage';

const hub = vi.hoisted(() => ({
  handlers: null as TrainingConnectionHandlers | null,
  stops: 0
}));

vi.mock('../../shared/api/trainingHub', () => ({
  createTrainingConnection: vi.fn((handlers: TrainingConnectionHandlers) => {
    hub.handlers = handlers;
    return {
      start: vi.fn(async () => {}),
      stop: vi.fn(async () => {
        hub.stops += 1;
      })
    };
  })
}));

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

const activeSession = {
  id: 'session-1',
  title: 'Yangın güvenliği',
  description: 'Tahliye yolları ve söndürücü kullanımı',
  equipment: [
    { id: 'fire-extinguisher', name: 'Yangın söndürücü' },
    { id: 'ppe', name: 'Kişisel koruyucu donanım (KKD)' }
  ],
  startedAtUtc: '2026-12-18T10:00:00Z',
  presentation: null as unknown
};

const noState = { activeSession: null, myParticipation: null, lastFinished: null };

interface ApiHandlers {
  current: () => Response | Promise<Response>;
  join?: () => Response | Promise<Response>;
  leave?: () => Response | Promise<Response>;
}

function stubApi(handlers: ApiHandlers) {
  return vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input);
    const method = init?.method ?? 'GET';
    if (url.endsWith('/api/auth/antiforgery')) return jsonResponse({ token: 'token' });
    if (url.endsWith('/api/training/participation/current') && method === 'GET') {
      return handlers.current();
    }
    if (url.endsWith('/api/training/participation/join') && method === 'POST') {
      return handlers.join?.() ?? jsonResponse({}, 500);
    }
    if (url.endsWith('/api/training/participation/leave') && method === 'POST') {
      return handlers.leave?.() ?? jsonResponse({}, 500);
    }
    return jsonResponse({}, 404);
  });
}

describe('TrainingParticipantPage', () => {
  afterEach(() => {
    hub.handlers = null;
    hub.stops = 0;
    vi.useRealTimers();
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('renders loading, no active training and error states', async () => {
    vi.stubGlobal('fetch', vi.fn(() => new Promise<Response>(() => {})));
    const loadingView = render(<TrainingParticipantPage />);
    expect(screen.getByRole('heading', { name: 'Canlı Eğitim' })).toBeInTheDocument();
    expect(screen.getByRole('status')).toHaveTextContent('Yükleniyor...');
    loadingView.unmount();

    vi.stubGlobal('fetch', stubApi({ current: () => jsonResponse(noState) }));
    const emptyView = render(<TrainingParticipantPage />);
    expect(await screen.findByText('Şu anda aktif eğitim yok')).toBeInTheDocument();
    emptyView.unmount();

    vi.stubGlobal(
      'fetch',
      stubApi({ current: () => jsonResponse({ title: 'Sunucu hatası oluştu.' }, 500) })
    );
    render(<TrainingParticipantPage />);
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Sunucu hatası oluştu.'));
  });

  it('shows active session and updates live when session starts', async () => {
    let payload: unknown = noState;
    const fetchMock = stubApi({ current: () => jsonResponse(payload) });
    vi.stubGlobal('fetch', fetchMock);

    render(<TrainingParticipantPage />);
    expect(await screen.findByText('Şu anda aktif eğitim yok')).toBeInTheDocument();
    await waitFor(() => expect(hub.handlers).not.toBeNull());

    payload = { activeSession, myParticipation: null, lastFinished: null };
    act(() => {
      hub.handlers!.onSessionChanged({
        id: activeSession.id,
        title: activeSession.title,
        description: activeSession.description,
        equipmentIds: ['fire-extinguisher', 'ppe'],
        startedAtUtc: activeSession.startedAtUtc,
        presentationPosition: null,
        presentationTotal: null
      });
    });

    expect(await screen.findByRole('heading', { name: 'Yangın güvenliği' })).toBeInTheDocument();
    expect(screen.getByText('Tahliye yolları ve söndürücü kullanımı')).toBeInTheDocument();
    expect(screen.getByText(/Yangın söndürücü, Kişisel koruyucu donanım \(KKD\)/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Eğitime katıl' })).toBeInTheDocument();
    expect(screen.queryByText('Şu anda aktif eğitim yok')).not.toBeInTheDocument();
  });

  it('joins and leaves the active session', async () => {
    let resolveJoin: ((response: Response) => void) | null = null;
    let resolveLeave: ((response: Response) => void) | null = null;
    const fetchMock = stubApi({
      current: () => jsonResponse({ activeSession, myParticipation: null, lastFinished: null }),
      join: () =>
        new Promise<Response>((resolve) => {
          resolveJoin = resolve;
        }),
      leave: () =>
        new Promise<Response>((resolve) => {
          resolveLeave = resolve;
        })
    });
    vi.stubGlobal('fetch', fetchMock);

    const view = render(<TrainingParticipantPage />);
    const joinButton = await screen.findByRole('button', { name: 'Eğitime katıl' });
    fireEvent.click(joinButton);

    const joiningButton = await screen.findByRole('button', { name: 'Katılınıyor...' });
    expect(joiningButton).toBeDisabled();

    resolveJoin!(
      jsonResponse({
        sessionId: 'session-1',
        joinedAtUtc: '2026-12-18T10:05:00Z',
        leftAtUtc: null,
        isOpen: true
      })
    );

    expect(await screen.findByText('Eğitime katıldınız.', { selector: 'p' })).toBeInTheDocument();
    const leaveButton = screen.getByRole('button', { name: 'Ayrıl' });
    fireEvent.click(leaveButton);

    const leavingButton = await screen.findByRole('button', { name: 'Ayrılıyor...' });
    expect(leavingButton).toBeDisabled();

    resolveLeave!(
      jsonResponse({
        sessionId: 'session-1',
        joinedAtUtc: '2026-12-18T10:05:00Z',
        leftAtUtc: '2026-12-18T10:08:00Z',
        isOpen: false
      })
    );

    expect(await screen.findByText('Eğitimden ayrıldınız.', { selector: 'p' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Eğitime katıl' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Ayrıl' })).not.toBeInTheDocument();

    const joinCall = fetchMock.mock.calls.find(
      ([input, init]) =>
        String(input).endsWith('/api/training/participation/join') && init?.method === 'POST'
    );
    expect((joinCall?.[1]?.headers as Headers).get('X-XSRF-TOKEN')).toBe('token');
    const leaveCall = fetchMock.mock.calls.find(
      ([input, init]) =>
        String(input).endsWith('/api/training/participation/leave') && init?.method === 'POST'
    );
    expect((leaveCall?.[1]?.headers as Headers).get('X-XSRF-TOKEN')).toBe('token');
    view.unmount();

    // Katılım reddedilirse Türkçe hata duyurulur ve katıl düğmesi kalır.
    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () => jsonResponse({ activeSession, myParticipation: null, lastFinished: null }),
        join: () => jsonResponse({ title: 'Bu oturuma zaten katıldınız.' }, 409)
      })
    );
    render(<TrainingParticipantPage />);
    fireEvent.click(await screen.findByRole('button', { name: 'Eğitime katıl' }));
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Bu oturuma zaten katıldınız.'));
    expect(screen.getByRole('button', { name: 'Eğitime katıl' })).toBeInTheDocument();
  });

  it('shows own duration when the session ends', async () => {
    let payload: unknown = {
      activeSession,
      myParticipation: {
        sessionId: 'session-1',
        joinedAtUtc: '2026-12-18T10:05:00Z',
        leftAtUtc: null,
        isOpen: true
      },
      lastFinished: null
    };
    vi.stubGlobal('fetch', stubApi({ current: () => jsonResponse(payload) }));

    render(<TrainingParticipantPage />);
    expect(await screen.findByText('Eğitime katıldınız.', { selector: 'p' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Ayrıl' })).toBeInTheDocument();
    await waitFor(() => expect(hub.handlers).not.toBeNull());

    payload = {
      activeSession: null,
      myParticipation: null,
      lastFinished: {
        sessionId: 'session-1',
        title: 'Yangın güvenliği',
        joinedAtUtc: '2026-12-18T10:05:00Z',
        leftAtUtc: '2026-12-18T10:05:42Z',
        durationSeconds: 42
      }
    };
    act(() => {
      hub.handlers!.onSessionChanged(null);
    });

    expect(await screen.findByRole('heading', { name: 'Eğitim sona erdi' })).toBeInTheDocument();
    expect(screen.getByText('42 saniye')).toBeInTheDocument();
    expect(screen.getByText(/Toplam katılım süreniz/)).toBeInTheDocument();
    expect(screen.getByText('Yangın güvenliği')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Ayrıl' })).not.toBeInTheDocument();
    expect(screen.queryByText('Ayşe Yılmaz')).not.toBeInTheDocument();
  });

  it('resyncs state after hub reconnect', async () => {
    let payload: unknown = noState;
    let currentCalls = 0;
    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () => {
          currentCalls += 1;
          return jsonResponse(payload);
        }
      })
    );

    const view = render(<TrainingParticipantPage />);
    expect(await screen.findByText('Şu anda aktif eğitim yok')).toBeInTheDocument();
    await waitFor(() => expect(hub.handlers).not.toBeNull());

    payload = { activeSession, myParticipation: null, lastFinished: null };
    const callsBeforeReconnect = currentCalls;
    act(() => {
      hub.handlers!.onReconnected?.();
    });

    expect(await screen.findByRole('heading', { name: 'Yangın güvenliği' })).toBeInTheDocument();
    expect(currentCalls).toBeGreaterThan(callsBeforeReconnect);
    view.unmount();
    expect(hub.stops).toBeGreaterThan(0);
  });

  it('falls back to periodic REST refresh while the hub is disconnected and stops after reconnect', async () => {
    let payload: unknown = noState;
    let currentCalls = 0;
    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () => {
          currentCalls += 1;
          return jsonResponse(payload);
        }
      })
    );

    const view = render(<TrainingParticipantPage />);
    expect(await screen.findByText('Şu anda aktif eğitim yok')).toBeInTheDocument();
    await waitFor(() => expect(hub.handlers).not.toBeNull());

    const onDisconnected = (hub.handlers as unknown as { onDisconnected?: () => void })
      .onDisconnected;
    expect(onDisconnected).toBeTypeOf('function');

    vi.useFakeTimers();
    try {
      payload = { activeSession, myParticipation: null, lastFinished: null };
      const callsBeforeDisconnect = currentCalls;
      await act(async () => {
        onDisconnected!();
        await vi.advanceTimersByTimeAsync(0);
      });
      expect(currentCalls).toBe(callsBeforeDisconnect + 1);
      expect(screen.getByRole('heading', { name: 'Yangın güvenliği' })).toBeInTheDocument();

      payload = {
        activeSession: null,
        myParticipation: null,
        lastFinished: {
          sessionId: 'session-1',
          title: 'Yangın güvenliği',
          joinedAtUtc: '2026-12-18T10:05:00Z',
          leftAtUtc: '2026-12-18T10:05:42Z',
          durationSeconds: 42
        }
      };
      const callsAfterDisconnect = currentCalls;
      await act(async () => {
        await vi.advanceTimersByTimeAsync(30_000);
      });
      expect(currentCalls).toBe(callsAfterDisconnect + 1);
      expect(screen.getByRole('heading', { name: 'Eğitim sona erdi' })).toBeInTheDocument();
      expect(screen.getByText('42 saniye')).toBeInTheDocument();

      payload = { activeSession, myParticipation: null, lastFinished: null };
      const callsBeforeReconnect = currentCalls;
      await act(async () => {
        hub.handlers!.onReconnected?.();
        await vi.advanceTimersByTimeAsync(0);
      });
      expect(currentCalls).toBe(callsBeforeReconnect + 1);
      expect(screen.getByRole('heading', { name: 'Yangın güvenliği' })).toBeInTheDocument();

      const callsAfterReconnect = currentCalls;
      await act(async () => {
        await vi.advanceTimersByTimeAsync(60_000);
      });
      expect(currentCalls).toBe(callsAfterReconnect);
    } finally {
      vi.useRealTimers();
    }

    view.unmount();
    expect(hub.stops).toBeGreaterThan(0);
  });

  const openParticipation = {
    sessionId: 'session-1',
    joinedAtUtc: '2026-12-18T10:05:00Z',
    leftAtUtc: null,
    isOpen: true
  };

  function participantPresentation(overrides: Record<string, unknown> = {}): Record<string, unknown> {
    return {
      position: 1,
      total: 2,
      type: 'Text',
      title: 'Paylaşılan slayt',
      body: 'Sunum gövdesi',
      url: null,
      mediaUrl: null,
      ...overrides
    };
  }

  it('shows the current presentation only for joined open participation', async () => {
    let payload: unknown = {
      activeSession: { ...activeSession, presentation: participantPresentation() },
      myParticipation: openParticipation,
      lastFinished: null
    };
    vi.stubGlobal('fetch', stubApi({ current: () => jsonResponse(payload) }));

    const joinedView = render(<TrainingParticipantPage />);
    const card = await screen.findByTestId('participant-presentation');
    expect(within(card).getByRole('heading', { name: 'Sunum içeriği' })).toBeInTheDocument();
    expect(within(card).getByTestId('participant-presentation-position')).toHaveTextContent('1 / 2');
    expect(within(card).getByRole('heading', { name: 'Paylaşılan slayt' })).toBeInTheDocument();
    expect(within(card).getByText('Sunum gövdesi')).toBeInTheDocument();
    expect(card).toHaveStyle({ overflowX: 'auto' });
    // Katılımcı sunumu değiştiremez: sunum kartında kontrol yoktur.
    expect(within(card).queryAllByRole('button')).toHaveLength(0);
    expect(within(card).queryAllByRole('textbox')).toHaveLength(0);
    joinedView.unmount();

    // Katılmamış: bugünkü katılım ekranı, sunum yok.
    payload = { activeSession: { ...activeSession, presentation: null }, myParticipation: null, lastFinished: null };
    const notJoinedView = render(<TrainingParticipantPage />);
    expect(await screen.findByRole('button', { name: 'Eğitime katıl' })).toBeInTheDocument();
    expect(screen.queryByTestId('participant-presentation')).not.toBeInTheDocument();
    expect(screen.queryByText('Paylaşılan slayt')).not.toBeInTheDocument();
    notJoinedView.unmount();

    // Ayrılmış: sunum kaybolur, ayrılma durumu görünür.
    payload = {
      activeSession: { ...activeSession, presentation: null },
      myParticipation: { ...openParticipation, leftAtUtc: '2026-12-18T10:08:00Z', isOpen: false },
      lastFinished: null
    };
    render(<TrainingParticipantPage />);
    expect(await screen.findByText('Eğitimden ayrıldınız.', { selector: 'p' })).toBeInTheDocument();
    expect(screen.queryByTestId('participant-presentation')).not.toBeInTheDocument();
  });

  it('renders every presentation content type for a joined participant', async () => {
    const playSpy = vi.spyOn(HTMLMediaElement.prototype, 'play').mockRejectedValue(new Error('blocked'));
    const cases: {
      type: string;
      overrides: Record<string, unknown>;
      assert: (card: HTMLElement) => void;
    }[] = [
      {
        type: 'Text',
        overrides: {},
        assert: (card) => expect(within(card).getByText('Sunum gövdesi')).toBeInTheDocument()
      },
      {
        type: 'Slide',
        overrides: { type: 'Slide', title: 'Slayt içerik', body: 'Slayt gövdesi', mediaUrl: '/media/slide.png' },
        assert: (card) => {
          expect(within(card).getByText('Slayt gövdesi')).toBeInTheDocument();
          expect(within(card).getByRole('img', { name: 'Slayt içerik' })).toHaveAttribute(
            'src',
            '/media/slide.png'
          );
        }
      },
      {
        type: 'Image',
        overrides: { type: 'Image', title: 'Görsel içerik', body: null, mediaUrl: '/media/image.png' },
        assert: (card) =>
          expect(within(card).getByRole('img', { name: 'Görsel içerik' })).toHaveAttribute(
            'src',
            '/media/image.png'
          )
      },
      {
        type: 'Video',
        overrides: { type: 'Video', title: 'Video içerik', body: null, mediaUrl: '/media/video.mp4' },
        assert: (card) => {
          const video = card.querySelector('video') as HTMLVideoElement;
          expect(video).not.toBeNull();
          expect(video).toHaveAttribute('src', '/media/video.mp4');
          expect(video.muted).toBe(true);
        }
      },
      {
        type: 'Pdf',
        overrides: { type: 'Pdf', title: 'PDF içerik', body: null, mediaUrl: '/media/file.pdf' },
        assert: (card) =>
          expect(within(card).getByTitle('PDF içerik')).toHaveAttribute('src', '/media/file.pdf')
      },
      {
        type: 'WebPage',
        overrides: { type: 'WebPage', title: 'Web içerik', body: null, url: 'https://example.com' },
        assert: (card) => {
          const frame = within(card).getByTitle('Web içerik');
          expect(frame).toHaveAttribute('src', 'https://example.com');
          expect(frame).toHaveAttribute('sandbox', '');
          expect(frame).toHaveAttribute('referrerpolicy', 'no-referrer');
        }
      }
    ];

    for (const testCase of cases) {
      vi.stubGlobal(
        'fetch',
        stubApi({
          current: () =>
            jsonResponse({
              activeSession: {
                ...activeSession,
                presentation: participantPresentation(testCase.overrides)
              },
              myParticipation: openParticipation,
              lastFinished: null
            })
        })
      );
      const view = render(<TrainingParticipantPage />);
      const card = await screen.findByTestId('participant-presentation');
      testCase.assert(card);
      view.unmount();
    }

    // Video reddedilen autoplay'de oynatıcı kontrollerini gösterir (R-7).
    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () =>
          jsonResponse({
            activeSession: {
              ...activeSession,
              presentation: participantPresentation({
                type: 'Video',
                title: 'Kontrol videolu',
                body: null,
                mediaUrl: '/media/video.mp4'
              })
            },
            myParticipation: openParticipation,
            lastFinished: null
          })
      })
    );
    render(<TrainingParticipantPage />);
    const video = await screen.findByLabelText('Kontrol videolu');
    await waitFor(() => expect((video as HTMLVideoElement).controls).toBe(true));
    expect(playSpy).toHaveBeenCalled();
  });

  it('reloads the presentation when the trainer advances (SessionChanged signal)', async () => {
    let position = 1;
    const fetchMock = stubApi({
      current: () =>
        jsonResponse({
          activeSession: {
            ...activeSession,
            presentation: participantPresentation(
              position === 1
                ? {}
                : { position: 2, title: 'İkinci slayt', body: 'İkinci gövde' }
            )
          },
          myParticipation: openParticipation,
          lastFinished: null
        })
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<TrainingParticipantPage />);
    const card = await screen.findByTestId('participant-presentation');
    expect(within(card).getByTestId('participant-presentation-position')).toHaveTextContent('1 / 2');
    expect(within(card).getByText('Sunum gövdesi')).toBeInTheDocument();

    position = 2;
    act(() => {
      hub.handlers!.onSessionChanged({
        id: 'session-1',
        title: 'Yangın güvenliği',
        description: 'Tahliye yolları ve söndürücü kullanımı',
        equipmentIds: ['fire-extinguisher', 'ppe'],
        startedAtUtc: activeSession.startedAtUtc,
        presentationPosition: 2,
        presentationTotal: 2
      });
    });

    expect(await within(card).findByRole('heading', { name: 'İkinci slayt' })).toBeInTheDocument();
    expect(within(card).getByTestId('participant-presentation-position')).toHaveTextContent('2 / 2');
  });
});
