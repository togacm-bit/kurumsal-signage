import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { TrainingConnectionHandlers } from '../../shared/api/trainingHub';
import { TrainingAdminPage } from './TrainingAdminPage';

const hub = vi.hoisted(() => ({
  handlers: null as TrainingConnectionHandlers | null,
  starts: 0,
  stops: 0
}));

vi.mock('../../shared/api/trainingHub', () => ({
  createTrainingConnection: vi.fn((handlers: TrainingConnectionHandlers) => {
    hub.handlers = handlers;
    return {
      start: vi.fn(async () => {
        hub.starts += 1;
      }),
      stop: vi.fn(async () => {
        hub.stops += 1;
      })
    };
  })
}));

const adapterMock = vi.hoisted(() => {
  interface AdapterOptions {
    onLocalTrack?: (event: unknown) => void;
    onRemoteTrack?: (event: unknown) => void;
    onRemoteTrackRemoved?: (event: unknown) => void;
    onState?: (event: unknown) => void;
    onStateConflict?: (event: unknown) => void;
    onError?: (error: unknown) => void;
  }
  class FakeAdapter {
    options: AdapterOptions;
    openKeys = new Set<string>();
    openCalls: Array<{ key: string; spec: Record<string, unknown> }> = [];
    setSourcesCalls: Array<{ key: string; sources: string[] }> = [];
    closeCalls: string[] = [];
    callLog: string[] = [];
    refreshCalls: string[] = [];
    refreshStatus: 'connected' | 'disconnected' = 'connected';
    refreshAllCalls = 0;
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
      this.options.onState?.({ key, status: 'connected' });
    }

    async refresh(key: string) {
      this.refreshCalls.push(key);
      this.callLog.push(`refresh:${key}`);
      if (this.refreshStatus === 'disconnected') {
        this.options.onState?.({ key, status: 'connecting' });
      }
      this.options.onState?.({ key, status: this.refreshStatus });
    }

    nextSetSourcesError: unknown = null;
    sourcesByKey = new Map<string, string[]>();

    async setSources(key: string, sources: string[]) {
      this.setSourcesCalls.push({ key, sources });
      if (this.nextSetSourcesError) {
        const error = this.nextSetSourcesError;
        this.nextSetSourcesError = null;
        this.options.onError?.(error);
        return;
      }
      const previous = this.sourcesByKey.get(key) ?? [];
      for (const source of ['camera', 'microphone']) {
        const kind = source === 'camera' ? 'video' : 'audio';
        if (sources.includes(source) && !previous.includes(source)) {
          this.options.onLocalTrack?.({
            key,
            kind,
            track: { id: `${source}-track` } as unknown as MediaStreamTrack
          });
        } else if (!sources.includes(source) && previous.includes(source)) {
          this.options.onLocalTrack?.({ key, kind, track: null });
        }
      }
      this.sourcesByKey.set(key, [...sources]);
    }

    async refreshAll() {
      this.refreshAllCalls += 1;
      this.callLog.push('refreshAll');
    }

    async close(key: string) {
      this.closeCalls.push(key);
      this.callLog.push(`close:${key}`);
      this.openKeys.delete(key);
    }

    async closeAll() {
      this.closeAllCalls += 1;
      this.openKeys.clear();
      this.options.onState?.({ key: 'main', status: 'disconnected' });
    }

    emitError(error: unknown) {
      this.options.onError?.(error);
    }

    emitState(event: unknown) {
      this.options.onState?.(event);
    }

    emitStateConflict(key: string) {
      this.options.onStateConflict?.({ key });
    }

    emitLocalTrack(event: unknown) {
      this.options.onLocalTrack?.(event);
    }

    emitRemoteTrack(event: unknown) {
      this.options.onRemoteTrack?.(event);
    }

    emitRemoteTrackRemoved(event: unknown) {
      this.options.onRemoteTrackRemoved?.(event);
    }
  }
  const state = { instances: [] as FakeAdapter[] };
  return { FakeAdapter, state };
});

vi.mock('../../shared/media/liveKitAdapter', () => ({
  LiveKitMediaAdapter: adapterMock.FakeAdapter
}));

function expectTabOrder(expected: HTMLElement[]) {
  for (const element of expected) {
    expect(element).toBeVisible();
    expect(element).not.toHaveAttribute('tabindex', '-1');
    element.focus();
    expect(document.activeElement).toBe(element);
  }

  for (let index = 1; index < expected.length; index += 1) {
    const relation = expected[index - 1].compareDocumentPosition(expected[index]);
    expect(relation & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  }
}

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

const equipmentList = [
  { id: 'fire-extinguisher', name: 'Yangın söndürücü' },
  { id: 'ppe', name: 'Kişisel koruyucu donanım (KKD)' },
  { id: 'forklift', name: 'Forklift' }
];

interface ParticipantView {
  displayName: string;
  joinedAtUtc: string;
  leftAtUtc: string | null;
  durationSeconds: number | null;
}

interface SessionView {
  id: string;
  title: string;
  description: string | null;
  equipment: { id: string; name: string }[];
  startedAtUtc: string;
  participants: ParticipantView[];
  presentation: unknown | null;
}

interface SummaryView extends SessionView {
  endedAtUtc: string;
}

function activeSession(overrides: Partial<SessionView> = {}): SessionView {
  return {
    id: 'session-1',
    title: 'Yangın güvenliği',
    description: 'Tahliye yolları ve söndürücü kullanımı',
    equipment: [equipmentList[0]],
    startedAtUtc: '2026-12-18T10:00:00Z',
    participants: [],
    presentation: null,
    ...overrides
  };
}

function summary(overrides: Partial<SummaryView> = {}): SummaryView {
  return {
    ...activeSession(),
    id: 'session-1',
    endedAtUtc: '2026-12-18T10:05:30Z',
    participants: [
      {
        displayName: 'Ayşe Yılmaz',
        joinedAtUtc: '2026-12-18T10:00:00Z',
        leftAtUtc: '2026-12-18T10:05:30Z',
        durationSeconds: 330
      }
    ],
    ...overrides
  };
}

interface ApiHandlers {
  current: () => Response | Promise<Response>;
  equipment?: () => Response | Promise<Response>;
  contents?: () => Response | Promise<Response>;
  start?: (body: Record<string, unknown>) => Response | Promise<Response>;
  end?: () => Response | Promise<Response>;
  advance?: () => Response | Promise<Response>;
  retreat?: () => Response | Promise<Response>;
  mediaCurrent?: () => Response | Promise<Response>;
  openChannel?: () => Response | Promise<Response>;
  closeChannel?: () => Response | Promise<Response>;
  grantFloor?: (userId: string) => Response | Promise<Response>;
  revokeFloor?: (userId: string) => Response | Promise<Response>;
  consentCheck?: (mediaType: string) => Response | Promise<Response>;
}

const closedMedia = {
  sessionId: null,
  channelOpen: false,
  mediaAvailable: true,
  canManageChannel: true,
  isJoined: false,
  floorStatus: 'none',
  pendingRequests: [],
  grantedParticipants: [],
  consents: { audio: false, video: false }
};

function stubApi(handlers: ApiHandlers) {
  return vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input);
    const method = init?.method ?? 'GET';
    if (url.endsWith('/api/auth/antiforgery')) return jsonResponse({ token: 'token' });
    if (url.endsWith('/api/training/equipment') && method === 'GET') {
      return handlers.equipment?.() ?? jsonResponse(equipmentList);
    }
    if (url.endsWith('/api/training/sessions/current') && method === 'GET') {
      return handlers.current();
    }
    if (url.endsWith('/api/signage/contents') && method === 'GET') {
      return handlers.contents?.() ?? jsonResponse([]);
    }
    if (url.endsWith('/api/training/sessions') && method === 'POST') {
      const body = JSON.parse(String(init?.body)) as Record<string, unknown>;
      return handlers.start?.(body) ?? jsonResponse({}, 500);
    }
    if (url.endsWith('/api/training/sessions/active/end') && method === 'POST') {
      return handlers.end?.() ?? jsonResponse({}, 500);
    }
    if (url.endsWith('/api/training/sessions/active/presentation/next') && method === 'POST') {
      return handlers.advance?.() ?? jsonResponse({}, 500);
    }
    if (url.endsWith('/api/training/sessions/active/presentation/previous') && method === 'POST') {
      return handlers.retreat?.() ?? jsonResponse({}, 500);
    }
    if (url.endsWith('/api/training/media/current') && method === 'GET') {
      return handlers.mediaCurrent?.() ?? jsonResponse(closedMedia);
    }
    if (url.endsWith('/api/training/media/channel/open') && method === 'POST') {
      return handlers.openChannel?.() ?? jsonResponse({}, 500);
    }
    if (url.endsWith('/api/training/media/channel/close') && method === 'POST') {
      return handlers.closeChannel?.() ?? jsonResponse({}, 500);
    }
    if (url.endsWith('/api/training/media/floor/grant') && method === 'POST') {
      const body = JSON.parse(String(init?.body)) as { userId: string };
      return handlers.grantFloor?.(body.userId) ?? jsonResponse({}, 500);
    }
    if (url.endsWith('/api/training/media/floor/revoke') && method === 'POST') {
      const body = JSON.parse(String(init?.body)) as { userId: string };
      return handlers.revokeFloor?.(body.userId) ?? jsonResponse({}, 500);
    }
    if (url.endsWith('/api/training/media/consent/check') && method === 'POST') {
      const body = JSON.parse(String(init?.body)) as { mediaType: string };
      return handlers.consentCheck?.(body.mediaType) ?? jsonResponse({}, 500);
    }
    return jsonResponse({}, 404);
  });
}

describe('TrainingAdminPage', () => {
  afterEach(() => {
    hub.handlers = null;
    hub.starts = 0;
    hub.stops = 0;
    adapterMock.state.instances = [];
    vi.useRealTimers();
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('renders loading, no active session and error states', async () => {
    vi.stubGlobal('fetch', vi.fn(() => new Promise<Response>(() => {})));
    const loadingView = render(<TrainingAdminPage />);
    expect(screen.getByRole('heading', { name: 'Canlı Eğitim' })).toBeInTheDocument();
    expect(screen.getByRole('status')).toHaveTextContent('Yükleniyor...');
    loadingView.unmount();

    vi.stubGlobal(
      'fetch',
      stubApi({ current: () => jsonResponse({ active: null, lastEnded: null }) })
    );
    const emptyView = render(<TrainingAdminPage />);
    expect(await screen.findByRole('heading', { name: 'Yeni eğitim oturumu' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Canlı Eğitim' })).toHaveClass(
      'ks-page-header__title'
    );
    expect(screen.getByRole('heading', { name: 'Yeni eğitim oturumu' }).closest('.ks-panel')).not.toBeNull();
    expect(screen.getByRole('group', { name: 'Ekipmanlar' }).querySelector('.ks-checkbox-list')).not.toBeNull();
    expect(screen.getByRole('button', { name: 'Eğitimi başlat' })).toBeInTheDocument();
    emptyView.unmount();

    vi.stubGlobal(
      'fetch',
      stubApi({ current: () => jsonResponse({ active: null, lastEnded: summary() }) })
    );
    const summaryView = render(<TrainingAdminPage />);
    expect(await screen.findByRole('heading', { name: 'Eğitim özeti' })).toBeInTheDocument();
    expect(screen.getByText('Ayşe Yılmaz')).toBeInTheDocument();
    expect(screen.getByText('330')).toBeInTheDocument();
    summaryView.unmount();

    vi.stubGlobal(
      'fetch',
      stubApi({ current: () => jsonResponse({ title: 'Sunucu hatası oluştu.' }, 500) })
    );
    render(<TrainingAdminPage />);
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Sunucu hatası oluştu.'));
  });

  it('shows validation error in Turkish and keeps entered values', async () => {
    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () => jsonResponse({ active: null, lastEnded: null }),
        start: () => jsonResponse({ title: 'Eğitim konusu en fazla 120 karakter olabilir.' }, 400)
      })
    );

    render(<TrainingAdminPage />);
    await screen.findByRole('heading', { name: 'Yeni eğitim oturumu' });

    fireEvent.change(screen.getByLabelText('Eğitim konusu'), {
      target: { value: 'Korunacak konu' }
    });
    fireEvent.change(screen.getByLabelText('Açıklama (isteğe bağlı)'), {
      target: { value: 'Korunacak açıklama' }
    });
    fireEvent.click(screen.getByRole('checkbox', { name: 'Yangın söndürücü' }));
    fireEvent.click(screen.getByRole('button', { name: 'Eğitimi başlat' }));

    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent(
      'Eğitim konusu en fazla 120 karakter olabilir.'
    ));
    expect(screen.getByLabelText('Eğitim konusu')).toHaveValue('Korunacak konu');
    expect(screen.getByLabelText('Açıklama (isteğe bağlı)')).toHaveValue('Korunacak açıklama');
    expect(screen.getByRole('checkbox', { name: 'Yangın söndürücü' })).toBeChecked();
    expect(screen.getByRole('checkbox', { name: 'Forklift' })).not.toBeChecked();
  });

  it('has labeled fields and announces validation errors', async () => {
    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () => jsonResponse({ active: null, lastEnded: null }),
        start: () => jsonResponse({ title: 'En az bir ekipman seçmelisiniz.' }, 400)
      })
    );

    render(<TrainingAdminPage />);
    await screen.findByRole('heading', { name: 'Yeni eğitim oturumu' });

    expect(screen.getByLabelText('Eğitim konusu')).toHaveValue('');
    expect(screen.getByLabelText('Açıklama (isteğe bağlı)')).toHaveValue('');
    const group = screen.getByRole('group', { name: 'Ekipmanlar' });
    expect(within(group).getAllByRole('checkbox')).toHaveLength(equipmentList.length);
    for (const item of equipmentList) {
      expect(screen.getByRole('checkbox', { name: item.name })).toBeEnabled();
    }

    fireEvent.click(screen.getByRole('button', { name: 'Eğitimi başlat' }));
    const alert = screen.getByRole('alert');
    await waitFor(() => expect(alert).toHaveTextContent('En az bir ekipman seçmelisiniz.'));
  });

  it('starts a training session and shows it live', async () => {
    let capturedBody: Record<string, unknown> | null = null;
    let resolveStart: ((response: Response) => void) | null = null;
    const fetchMock = stubApi({
      current: () => jsonResponse({ active: null, lastEnded: null }),
      start: (body) => {
        capturedBody = body;
        return new Promise<Response>((resolve) => {
          resolveStart = resolve;
        });
      }
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<TrainingAdminPage />);
    await screen.findByRole('heading', { name: 'Yeni eğitim oturumu' });

    fireEvent.change(screen.getByLabelText('Eğitim konusu'), {
      target: { value: 'Yangın güvenliği' }
    });
    fireEvent.change(screen.getByLabelText('Açıklama (isteğe bağlı)'), {
      target: { value: 'Tahliye yolları ve söndürücü kullanımı' }
    });
    fireEvent.click(screen.getByRole('checkbox', { name: 'Yangın söndürücü' }));
    fireEvent.click(screen.getByRole('checkbox', { name: 'Kişisel koruyucu donanım (KKD)' }));
    fireEvent.click(screen.getByRole('button', { name: 'Eğitimi başlat' }));

    const startingButton = await screen.findByRole('button', { name: 'Başlatılıyor...' });
    expect(startingButton).toBeDisabled();
    expect(capturedBody).toEqual({
      title: 'Yangın güvenliği',
      description: 'Tahliye yolları ve söndürücü kullanımı',
      equipmentIds: ['fire-extinguisher', 'ppe'],
      contentIds: []
    });

    resolveStart!(
      jsonResponse(
        activeSession({
          equipment: [equipmentList[0], equipmentList[1]],
          participants: []
        })
      )
    );

    expect(
      await screen.findByRole('heading', { name: 'Aktif eğitim oturumu' })
    ).toBeInTheDocument();
    expect(screen.getByText('Eğitim başlatıldı.', { selector: 'p.ks-notice--success' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Yangın güvenliği' })).toBeInTheDocument();
    expect(screen.getByText(/Yangın söndürücü, Kişisel koruyucu donanım \(KKD\)/)).toBeInTheDocument();
    expect(screen.getByText('Henüz katılımcı yok')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Eğitimi bitir' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Eğitimi başlat' })).not.toBeInTheDocument();

    const startCall = fetchMock.mock.calls.find(
      ([input, init]) => String(input).endsWith('/api/training/sessions') && init?.method === 'POST'
    );
    const headers = startCall?.[1]?.headers as Headers;
    expect(headers.get('X-XSRF-TOKEN')).toBe('token');
  });

  it('keeps a logical keyboard order through the start form', async () => {
    vi.stubGlobal(
      'fetch',
      stubApi({ current: () => jsonResponse({ active: null, lastEnded: null }) })
    );

    render(<TrainingAdminPage />);
    const title = await screen.findByLabelText('Eğitim konusu');
    const description = screen.getByLabelText('Açıklama (isteğe bağlı)');
    const equipment = within(screen.getByRole('group', { name: 'Ekipmanlar' })).getAllByRole(
      'checkbox'
    );
    const start = screen.getByRole('button', { name: 'Eğitimi başlat' });

    expectTabOrder([title, description, ...equipment, start]);
  });

  it('shows participants live as they join and leave', async () => {
    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () => jsonResponse({ active: activeSession(), lastEnded: null })
      })
    );

    render(<TrainingAdminPage />);
    await screen.findByRole('heading', { name: 'Aktif eğitim oturumu' });
    expect(screen.getByText('Henüz katılımcı yok')).toBeInTheDocument();

    act(() => {
      hub.handlers!.onParticipantsChanged([
        {
          displayName: 'Ayşe Yılmaz',
          joinedAtUtc: '2026-12-18T10:05:30Z',
          leftAtUtc: null,
          durationSeconds: null
        }
      ]);
    });

    expect(screen.getByText(/Ayşe Yılmaz/)).toBeInTheDocument();
    expect(screen.getByText(/13:05:30/)).toBeInTheDocument();
    expect(screen.queryByText('Henüz katılımcı yok')).not.toBeInTheDocument();

    act(() => {
      hub.handlers!.onParticipantsChanged([
        {
          displayName: 'Ayşe Yılmaz',
          joinedAtUtc: '2026-12-18T10:05:30Z',
          leftAtUtc: null,
          durationSeconds: null
        },
        {
          displayName: 'Mehmet Kaya',
          joinedAtUtc: '2026-12-18T10:06:00Z',
          leftAtUtc: null,
          durationSeconds: null
        }
      ]);
    });
    expect(screen.getByText(/Mehmet Kaya/)).toBeInTheDocument();

    act(() => {
      hub.handlers!.onParticipantsChanged([]);
    });
    expect(screen.getByText('Henüz katılımcı yok')).toBeInTheDocument();
    expect(screen.queryByText(/Ayşe Yılmaz/)).not.toBeInTheDocument();
  });

  it('guards the active participant list against long unbroken names', async () => {
    const longName = 'A'.repeat(128);
    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () =>
          jsonResponse({
            active: activeSession({
              participants: [
                {
                  displayName: longName,
                  joinedAtUtc: '2026-12-18T10:05:30Z',
                  leftAtUtc: null,
                  durationSeconds: null
                }
              ]
            }),
            lastEnded: null
          })
      })
    );

    render(<TrainingAdminPage />);
    await screen.findByRole('heading', { name: 'Aktif eğitim oturumu' });

    const entry = screen.getByText(new RegExp(`${longName} — 13:05:30`));
    expect(entry.tagName).toBe('LI');
    expect(entry.closest('ul')).toHaveClass('ks-participant-list');
  });

  it('ends the session and shows the participation summary', async () => {
    let resolveEnd: ((response: Response) => void) | null = null;
    const fetchMock = stubApi({
      current: () =>
        jsonResponse({
          active: activeSession({
            participants: [
              {
                displayName: 'Ayşe Yılmaz',
                joinedAtUtc: '2026-12-18T10:00:00Z',
                leftAtUtc: null,
                durationSeconds: null
              }
            ]
          }),
          lastEnded: null
        }),
      end: () =>
        new Promise<Response>((resolve) => {
          resolveEnd = resolve;
        })
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<TrainingAdminPage />);
    await screen.findByRole('heading', { name: 'Aktif eğitim oturumu' });
    expect(screen.getByText(/Ayşe Yılmaz/)).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Eğitimi bitir' }));
    const endingButton = await screen.findByRole('button', { name: 'Bitiriliyor...' });
    expect(endingButton).toBeDisabled();

    resolveEnd!(jsonResponse(summary()));

    expect(await screen.findByRole('heading', { name: 'Eğitim özeti' })).toBeInTheDocument();
    expect(screen.getByText('Eğitim sona erdi.', { selector: 'p.ks-notice--success' })).toBeInTheDocument();
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Eğitim sona erdi.'));
    expect(screen.queryByRole('heading', { name: 'Aktif eğitim oturumu' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Eğitimi bitir' })).not.toBeInTheDocument();

    const table = screen.getByRole('table');
    expect(table).toHaveClass('ks-schedule');
    expect(within(table).getByText('Eğitim katılımcıları çizelgesi')).toBeInTheDocument();
    const headers = within(table)
      .getAllByRole('columnheader')
      .map((header) => header.textContent);
    expect(headers).toEqual(['Katılımcı', 'Katılım saati', 'Ayrılma saati', 'Toplam süre (sn)']);
    for (const header of within(table).getAllByRole('columnheader')) {
      expect(header).toHaveAttribute('scope', 'col');
    }

    const rows = within(table).getAllByRole('row');
    const cells = within(rows[1])
      .getAllByRole('cell')
      .map((cell) => cell.textContent);
    expect(cells).toEqual(['Ayşe Yılmaz', '13:00:00', '13:05:30', '330']);
    expect(
      within(rows[1])
        .getAllByRole('cell')
        .map((cell) => cell.getAttribute('data-label'))
    ).toEqual(['Katılımcı', 'Katılım saati', 'Ayrılma saati', 'Toplam süre (sn)']);

    const endCall = fetchMock.mock.calls.find(
      ([input, init]) =>
        String(input).endsWith('/api/training/sessions/active/end') && init?.method === 'POST'
    );
    expect((endCall?.[1]?.headers as Headers).get('X-XSRF-TOKEN')).toBe('token');
  });

  it('allows starting a new session after the previous one ended', async () => {
    const fetchMock = stubApi({
      current: () => jsonResponse({ active: null, lastEnded: summary({ title: 'Önceki oturum' }) }),
      start: () => jsonResponse(activeSession({ title: 'Yeni oturum', participants: [] }))
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<TrainingAdminPage />);
    await screen.findByRole('heading', { name: 'Eğitim özeti' });
    expect(screen.getByRole('heading', { name: 'Önceki oturum' })).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Yeni eğitim başlat' }));
    expect(await screen.findByRole('heading', { name: 'Yeni eğitim oturumu' })).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Eğitim özeti' })).not.toBeInTheDocument();

    fireEvent.change(screen.getByLabelText('Eğitim konusu'), {
      target: { value: 'Yeni oturum' }
    });
    fireEvent.click(screen.getByRole('checkbox', { name: 'Yangın söndürücü' }));
    fireEvent.click(screen.getByRole('button', { name: 'Eğitimi başlat' }));

    expect(
      await screen.findByRole('heading', { name: 'Aktif eğitim oturumu' })
    ).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Yeni oturum' })).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Eğitim özeti' })).not.toBeInTheDocument();
  });

  it('resyncs state after hub reconnect', async () => {
    let currentPayload: unknown = { active: activeSession({ title: 'İlk oturum' }), lastEnded: null };
    let currentCalls = 0;
    const fetchMock = stubApi({
      current: () => {
        currentCalls += 1;
        return jsonResponse(currentPayload);
      }
    });
    vi.stubGlobal('fetch', fetchMock);

    const view = render(<TrainingAdminPage />);
    expect(await screen.findByRole('heading', { name: 'İlk oturum' })).toBeInTheDocument();
    await waitFor(() => expect(hub.handlers).not.toBeNull());

    currentPayload = { active: activeSession({ title: 'Güncellenmiş oturum' }), lastEnded: null };
    act(() => {
      hub.handlers!.onSessionChanged({
        id: 'session-1',
        title: 'Güncellenmiş oturum',
        description: null,
        equipmentIds: ['fire-extinguisher'],
        startedAtUtc: '2026-12-18T10:00:00Z',
        presentationPosition: null,
        presentationTotal: null
      });
    });
    expect(await screen.findByRole('heading', { name: 'Güncellenmiş oturum' })).toBeInTheDocument();

    currentPayload = { active: null, lastEnded: summary({ title: 'Bitmiş oturum' }) };
    const callsBeforeReconnect = currentCalls;
    act(() => {
      hub.handlers!.onReconnected?.();
    });
    expect(await screen.findByRole('heading', { name: 'Eğitim özeti' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Bitmiş oturum' })).toBeInTheDocument();
    expect(currentCalls).toBeGreaterThan(callsBeforeReconnect);

    view.unmount();
    expect(hub.stops).toBeGreaterThan(0);
  });

  it('falls back to periodic REST refresh while the hub is disconnected and stops after reconnect', async () => {
    let currentPayload: unknown = { active: activeSession({ title: 'İlk oturum' }), lastEnded: null };
    let currentCalls = 0;
    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () => {
          currentCalls += 1;
          return jsonResponse(currentPayload);
        }
      })
    );

    const view = render(<TrainingAdminPage />);
    expect(await screen.findByRole('heading', { name: 'İlk oturum' })).toBeInTheDocument();
    await waitFor(() => expect(hub.handlers).not.toBeNull());

    const onDisconnected = (hub.handlers as unknown as { onDisconnected?: () => void })
      .onDisconnected;
    expect(onDisconnected).toBeTypeOf('function');

    vi.useFakeTimers();
    try {
      currentPayload = { active: activeSession({ title: 'Kesintide güncel' }), lastEnded: null };
      const callsBeforeDisconnect = currentCalls;
      await act(async () => {
        onDisconnected!();
        await vi.advanceTimersByTimeAsync(0);
      });
      expect(currentCalls).toBe(callsBeforeDisconnect + 1);
      expect(screen.getByRole('heading', { name: 'Kesintide güncel' })).toBeInTheDocument();

      currentPayload = { active: activeSession({ title: 'Periyodik güncel' }), lastEnded: null };
      const callsAfterDisconnect = currentCalls;
      await act(async () => {
        await vi.advanceTimersByTimeAsync(29_999);
      });
      expect(currentCalls).toBe(callsAfterDisconnect);

      await act(async () => {
        await vi.advanceTimersByTimeAsync(1);
      });
      expect(currentCalls).toBe(callsAfterDisconnect + 1);
      expect(screen.getByRole('heading', { name: 'Periyodik güncel' })).toBeInTheDocument();

      currentPayload = {
        active: activeSession({ title: 'Yeniden bağlanınca güncel' }),
        lastEnded: null
      };
      const callsBeforeReconnect = currentCalls;
      await act(async () => {
        hub.handlers!.onReconnected?.();
        await vi.advanceTimersByTimeAsync(0);
      });
      expect(currentCalls).toBe(callsBeforeReconnect + 1);
      expect(
        screen.getByRole('heading', { name: 'Yeniden bağlanınca güncel' })
      ).toBeInTheDocument();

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

  function contentSummary(id: string, title: string, isActive = true): Record<string, unknown> {
    return {
      id,
      type: 'Text',
      title,
      body: `${title} gövdesi`,
      url: null,
      durationSeconds: 10,
      isActive,
      sortOrder: 1,
      mediaUrl: null,
      mediaContentType: null,
      mediaSizeBytes: null,
      updatedAtUtc: '2026-12-22T10:00:00Z'
    };
  }

  function presentation(overrides: Record<string, unknown> = {}): Record<string, unknown> {
    return {
      position: 1,
      total: 3,
      type: 'Text',
      title: 'Slayt bir',
      body: 'Gövde bir',
      url: null,
      mediaUrl: null,
      ...overrides
    };
  }

  it('selects active presentation contents in click order, removes them and sends contentIds on start', async () => {
    let capturedBody: Record<string, unknown> | null = null;
    const fetchMock = stubApi({
      current: () => jsonResponse({ active: null, lastEnded: null }),
      contents: () =>
        jsonResponse([
          contentSummary('c1', 'Birinci içerik'),
          contentSummary('c2', 'İkinci içerik'),
          contentSummary('c3', 'Pasif içerik', false)
        ]),
      start: (body) => {
        capturedBody = body;
        return jsonResponse(activeSession({ equipment: [equipmentList[0]] }));
      }
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<TrainingAdminPage />);
    const selection = await screen.findByTestId('presentation-selection');
    expect(selection).toHaveClass('ks-fieldset', 'ks-field--full');
    expect(selection.querySelector('.ks-choice-list')).not.toBeNull();
    expect(within(selection).queryByRole('button', { name: 'Pasif içerik' })).not.toBeInTheDocument();
    expect(within(selection).getByTestId('presentation-selection-count')).toHaveTextContent('0 / 50 seçildi');
    expect(within(selection).getByText('Henüz içerik seçilmedi.')).toBeInTheDocument();

    fireEvent.click(within(selection).getByRole('button', { name: 'İkinci içerik' }));
    fireEvent.click(within(selection).getByRole('button', { name: 'Birinci içerik' }));
    expect(within(selection).getByTestId('presentation-selection-count')).toHaveTextContent('2 / 50 seçildi');
    const selectedItems = within(selection)
      .getByTestId('presentation-selected-list')
      .querySelectorAll('li');
    expect(Array.from(selectedItems).map((item) => item.textContent)).toEqual([
      '1. İkinci içerik Kaldır',
      '2. Birinci içerik Kaldır'
    ]);
    expect(within(selection).getByRole('button', { name: 'İkinci içerik' })).toBeDisabled();

    fireEvent.click(within(selection).getByRole('button', { name: 'Birinci içerik' }));
    // Seçim sırasını korumak için kaldırma düğmesi etiketlidir.
    fireEvent.click(within(selection).getByRole('button', { name: 'Kaldır Birinci içerik' }));
    expect(within(selection).getByTestId('presentation-selection-count')).toHaveTextContent('1 / 50 seçildi');

    fireEvent.change(screen.getByLabelText('Eğitim konusu'), { target: { value: 'Sunumlu eğitim' } });
    fireEvent.click(screen.getByRole('checkbox', { name: 'Yangın söndürücü' }));
    fireEvent.click(screen.getByRole('button', { name: 'Eğitimi başlat' }));

    await screen.findByRole('heading', { name: 'Aktif eğitim oturumu' });
    expect(capturedBody).toMatchObject({ title: 'Sunumlu eğitim', contentIds: ['c2'] });
  });

  it('keeps entered values and selection when start is rejected with a Turkish error', async () => {
    const fetchMock = stubApi({
      current: () => jsonResponse({ active: null, lastEnded: null }),
      contents: () => jsonResponse([contentSummary('c1', 'Birinci içerik')]),
      start: () => jsonResponse({ title: 'Seçilen içeriklerden biri bulunamadı veya aktif değil.' }, 400)
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<TrainingAdminPage />);
    const selection = await screen.findByTestId('presentation-selection');
    fireEvent.click(within(selection).getByRole('button', { name: 'Birinci içerik' }));
    fireEvent.change(screen.getByLabelText('Eğitim konusu'), { target: { value: 'Korunacak konu' } });
    fireEvent.change(screen.getByLabelText('Açıklama (isteğe bağlı)'), {
      target: { value: 'Korunacak açıklama' }
    });
    fireEvent.click(screen.getByRole('checkbox', { name: 'Yangın söndürücü' }));
    fireEvent.click(screen.getByRole('button', { name: 'Eğitimi başlat' }));

    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent(
      'Seçilen içeriklerden biri bulunamadı veya aktif değil.'
    ));
    expect(screen.getByLabelText('Eğitim konusu')).toHaveValue('Korunacak konu');
    expect(screen.getByLabelText('Açıklama (isteğe bağlı)')).toHaveValue('Korunacak açıklama');
    expect(screen.getByRole('checkbox', { name: 'Yangın söndürücü' })).toBeChecked();
    expect(within(selection).getByTestId('presentation-selection-count')).toHaveTextContent('1 / 50 seçildi');
    expect(screen.getByRole('button', { name: 'Birinci içerik' })).toBeDisabled();
  });

  it('advances and retreats the trainer presentation card with X/N and boundary-disabled buttons', async () => {
    let currentPayload: unknown = {
      active: activeSession({ presentation: presentation() }),
      lastEnded: null
    };
    const fetchMock = stubApi({
      current: () => jsonResponse(currentPayload),
      advance: () => {
        currentPayload = {
          active: activeSession({ presentation: presentation({ position: 2, title: 'Slayt iki', body: 'Gövde iki' }) }),
          lastEnded: null
        };
        return jsonResponse((currentPayload as { active: unknown }).active);
      },
      retreat: () => {
        currentPayload = {
          active: activeSession({ presentation: presentation() }),
          lastEnded: null
        };
        return jsonResponse((currentPayload as { active: unknown }).active);
      }
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<TrainingAdminPage />);
    const card = await screen.findByTestId('trainer-presentation');
    expect(within(card).getByRole('heading', { name: 'Sunum içeriği' })).toBeInTheDocument();
    const position = within(card).getByTestId('trainer-presentation-position');
    expect(position).toHaveTextContent('1 / 3');
    expect(position).not.toHaveAttribute('aria-live');
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('1 / 3'));
    expect(within(card).getByRole('heading', { name: 'Slayt bir' })).toBeInTheDocument();
    expect(within(card).getByText('Gövde bir')).toBeInTheDocument();
    expect(
      within(card).getByRole('heading', { name: 'Slayt bir' }).closest('.ks-presentation-frame')
    ).not.toBeNull();
    expect(within(card).getByRole('button', { name: 'Önceki' })).toBeDisabled();
    expect(within(card).getByRole('button', { name: 'Sonraki' })).toBeEnabled();

    fireEvent.click(within(card).getByRole('button', { name: 'Sonraki' }));
    expect(await within(card).findByText('Slayt iki')).toBeInTheDocument();
    expect(within(card).getByTestId('trainer-presentation-position')).toHaveTextContent('2 / 3');
    await waitFor(() =>
      expect(screen.getByRole('status')).toHaveTextContent('Sunum içeriği güncellendi: 2 / 3')
    );
    expect(within(card).getByRole('button', { name: 'Önceki' })).toBeEnabled();
    expect(within(card).getByRole('button', { name: 'Sonraki' })).toBeEnabled();

    fireEvent.click(within(card).getByRole('button', { name: 'Önceki' }));
    expect(await within(card).findByText('Slayt bir')).toBeInTheDocument();
    expect(within(card).getByTestId('trainer-presentation-position')).toHaveTextContent('1 / 3');
    expect(within(card).getByRole('button', { name: 'Önceki' })).toBeDisabled();
  });

  it('disables Previous and Next while a presentation change is in flight', async () => {
    let resolveAdvance: ((response: Response) => void) | null = null;
    let resolveRetreat: ((response: Response) => void) | null = null;
    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () =>
          jsonResponse({
            active: activeSession({ presentation: presentation() }),
            lastEnded: null
          }),
        advance: () =>
          new Promise<Response>((resolve) => {
            resolveAdvance = resolve;
          }),
        retreat: () =>
          new Promise<Response>((resolve) => {
            resolveRetreat = resolve;
          })
      })
    );

    render(<TrainingAdminPage />);
    const card = await screen.findByTestId('trainer-presentation');
    fireEvent.click(within(card).getByRole('button', { name: 'Sonraki' }));

    expect(within(card).getByRole('button', { name: 'Önceki' })).toBeDisabled();
    expect(within(card).getByRole('button', { name: 'Sonraki' })).toBeDisabled();
    await waitFor(() => expect(resolveAdvance).not.toBeNull());

    resolveAdvance!(
      jsonResponse(
        activeSession({
          presentation: presentation({ position: 2, title: 'Slayt iki', body: 'Gövde iki' })
        })
      )
    );
    expect(await within(card).findByText('Slayt iki')).toBeInTheDocument();
    expect(within(card).getByRole('button', { name: 'Önceki' })).toBeEnabled();
    expect(within(card).getByRole('button', { name: 'Sonraki' })).toBeEnabled();

    fireEvent.click(within(card).getByRole('button', { name: 'Önceki' }));
    expect(within(card).getByRole('button', { name: 'Önceki' })).toBeDisabled();
    expect(within(card).getByRole('button', { name: 'Sonraki' })).toBeDisabled();
    await waitFor(() => expect(resolveRetreat).not.toBeNull());

    resolveRetreat!(
      jsonResponse(activeSession({ presentation: presentation({ position: 1, title: 'Slayt bir' }) }))
    );
    expect(await within(card).findByText('Slayt bir')).toBeInTheDocument();
    expect(within(card).getByRole('button', { name: 'Önceki' })).toBeDisabled();
    expect(within(card).getByRole('button', { name: 'Sonraki' })).toBeEnabled();
  });

  it('disables Next on the last presentation item and keeps the 0009 view without presentation', async () => {
    let currentPayload: unknown = {
      active: activeSession({ presentation: presentation({ position: 3, title: 'Son slayt' }) }),
      lastEnded: null
    };
    const fetchMock = stubApi({ current: () => jsonResponse(currentPayload) });
    vi.stubGlobal('fetch', fetchMock);

    const view = render(<TrainingAdminPage />);
    const card = await screen.findByTestId('trainer-presentation');
    expect(within(card).getByTestId('trainer-presentation-position')).toHaveTextContent('3 / 3');
    expect(within(card).getByRole('button', { name: 'Sonraki' })).toBeDisabled();
    expect(within(card).getByRole('button', { name: 'Önceki' })).toBeEnabled();
    view.unmount();

    currentPayload = { active: activeSession({ presentation: null }), lastEnded: null };
    render(<TrainingAdminPage />);
    expect(await screen.findByRole('heading', { name: 'Yangın güvenliği' })).toBeInTheDocument();
    expect(screen.queryByTestId('trainer-presentation')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Sonraki' })).not.toBeInTheDocument();
    expect(screen.getByText(/Yangın söndürücü/)).toBeInTheDocument();
  });

  it('refreshes the current position and shows a Turkish alert on 409 conflict', async () => {
    let currentCalls = 0;
    const fetchMock = stubApi({
      current: () => {
        currentCalls += 1;
        return jsonResponse({
          active: activeSession({
            presentation:
              currentCalls === 1
                ? presentation()
                : presentation({ position: 2, title: 'Tazelenen slayt' })
          }),
          lastEnded: null
        });
      },
      advance: () =>
        jsonResponse(
          { title: 'Sunum konumu başka bir işlemle değişti, lütfen güncel durumu yenileyin.' },
          409
        )
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<TrainingAdminPage />);
    const card = await screen.findByTestId('trainer-presentation');
    expect(within(card).getByTestId('trainer-presentation-position')).toHaveTextContent('1 / 3');

    fireEvent.click(within(card).getByRole('button', { name: 'Sonraki' }));

    await waitFor(() =>
      expect(screen.getByRole('alert')).toHaveTextContent(
        'Sunum konumu başka bir işlemle değişti, lütfen güncel durumu yenileyin.'
      )
    );
    const visibleError = within(card).getByText(
      'Sunum konumu başka bir işlemle değişti, lütfen güncel durumu yenileyin.',
      { selector: 'p.ks-notice--error' }
    );
    expect(visibleError).not.toHaveAttribute('role');
    expect(await within(card).findByText('Tazelenen slayt')).toBeInTheDocument();
    expect(within(card).getByTestId('trainer-presentation-position')).toHaveTextContent('2 / 3');
    expect(currentCalls).toBeGreaterThanOrEqual(2);
  });

  it('shows player controls in the trainer card when video autoplay is rejected', async () => {
    const playSpy = vi
      .spyOn(HTMLMediaElement.prototype, 'play')
      .mockRejectedValue(new Error('Autoplay blocked'));
    const fetchMock = stubApi({
      current: () =>
        jsonResponse({
          active: activeSession({
            presentation: presentation({
              type: 'Video',
              title: 'Eğitim videosu',
              body: null,
              mediaUrl: '/api/training/presentation/session-1/items/1/file'
            })
          }),
          lastEnded: null
        })
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<TrainingAdminPage />);
    const card = await screen.findByTestId('trainer-presentation');
    const video = (await within(card).findByLabelText('Eğitim videosu')) as HTMLVideoElement;
    await waitFor(() => expect(video.controls).toBe(true));
    expect(video.muted).toBe(true);
    expect(video).toHaveAttribute('playsinline');
    expect(playSpy).toHaveBeenCalled();
  });

  it('shows the empty presentation contents state and contents load error', async () => {
    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () => jsonResponse({ active: null, lastEnded: null }),
        contents: () => jsonResponse([])
      })
    );
    const emptyView = render(<TrainingAdminPage />);
    const emptySelection = await screen.findByTestId('presentation-selection');
    expect(within(emptySelection).getByText('Kütüphanede aktif içerik yok.')).toBeInTheDocument();
    expect(
      within(emptySelection).getByText('Kütüphanede aktif içerik yok.').closest('.ks-empty-state')
    ).not.toBeNull();
    emptyView.unmount();

    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () => jsonResponse({ active: null, lastEnded: null }),
        contents: () => jsonResponse({ title: 'İçerikler alınamadı.' }, 500)
      })
    );
    render(<TrainingAdminPage />);
    const errorSelection = await screen.findByTestId('presentation-selection');
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('İçerikler alınamadı.'));
    const visibleContentsError = within(errorSelection).getByText('İçerikler alınamadı.', {
      selector: 'p.ks-notice--error'
    });
    expect(visibleContentsError).not.toHaveAttribute('role');
    expect(
      within(errorSelection).queryByText('Kütüphanede aktif içerik yok.')
    ).not.toBeInTheDocument();
  });

  it('caps presentation content selection at 50', async () => {
    const contents = Array.from({ length: 51 }, (_, index) =>
      contentSummary(`c${index}`, `İçerik ${index}`)
    );
    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () => jsonResponse({ active: null, lastEnded: null }),
        contents: () => jsonResponse(contents)
      })
    );

    render(<TrainingAdminPage />);
    const selection = await screen.findByTestId('presentation-selection');
    const contentButtons = within(selection).getAllByRole('button');
    expect(contentButtons).toHaveLength(51);
    for (let index = 0; index < 50; index += 1) {
      fireEvent.click(contentButtons[index]);
    }
    expect(within(selection).getByTestId('presentation-selection-count')).toHaveTextContent(
      '50 / 50 seçildi'
    );
    expect(
      within(selection).getByTestId('presentation-selected-list').querySelectorAll('li')
    ).toHaveLength(50);

    const overflowButton = contentButtons[50];
    expect(overflowButton).toHaveTextContent('İçerik 50');
    expect(overflowButton).toHaveAttribute('aria-pressed', 'false');
    fireEvent.click(overflowButton);
    expect(within(selection).getByTestId('presentation-selection-count')).toHaveTextContent(
      '50 / 50 seçildi'
    );
    expect(
      within(selection).getByTestId('presentation-selected-list').querySelectorAll('li')
    ).toHaveLength(50);
  });

  it('pins field limits and clears the form and selection after starting a session', async () => {
    let state: { active: unknown | null; lastEnded: unknown | null } = {
      active: null,
      lastEnded: null
    };
    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () => jsonResponse(state),
        contents: () => jsonResponse([contentSummary('c1', 'Birinci içerik')]),
        start: (body) => {
          const started = activeSession({
            title: String(body.title),
            description: String(body.description),
            equipment: [equipmentList[0]]
          });
          state = { active: started, lastEnded: null };
          return jsonResponse(started, 201);
        },
        end: () => {
          const ended = summary({ title: 'Temizlenecek konu' });
          state = { active: null, lastEnded: ended };
          return jsonResponse(ended);
        }
      })
    );

    render(<TrainingAdminPage />);
    await screen.findByRole('heading', { name: 'Yeni eğitim oturumu' });
    expect(screen.getByLabelText('Eğitim konusu')).toHaveAttribute('maxlength', '120');
    expect(screen.getByLabelText('Açıklama (isteğe bağlı)')).toHaveAttribute('maxlength', '500');

    fireEvent.change(screen.getByLabelText('Eğitim konusu'), {
      target: { value: 'Temizlenecek konu' }
    });
    fireEvent.change(screen.getByLabelText('Açıklama (isteğe bağlı)'), {
      target: { value: 'Temizlenecek açıklama' }
    });
    fireEvent.click(screen.getByRole('checkbox', { name: 'Yangın söndürücü' }));
    const selection = await screen.findByTestId('presentation-selection');
    fireEvent.click(within(selection).getByRole('button', { name: 'Birinci içerik' }));
    expect(within(selection).getByTestId('presentation-selection-count')).toHaveTextContent(
      '1 / 50 seçildi'
    );
    fireEvent.click(screen.getByRole('button', { name: 'Eğitimi başlat' }));
    await screen.findByRole('heading', { name: 'Aktif eğitim oturumu' });

    fireEvent.click(screen.getByRole('button', { name: 'Eğitimi bitir' }));
    fireEvent.click(await screen.findByRole('button', { name: 'Yeni eğitim başlat' }));
    await screen.findByRole('heading', { name: 'Yeni eğitim oturumu' });
    expect(screen.getByLabelText('Eğitim konusu')).toHaveValue('');
    expect(screen.getByLabelText('Açıklama (isteğe bağlı)')).toHaveValue('');
    expect(screen.getByRole('checkbox', { name: 'Yangın söndürücü' })).not.toBeChecked();
    const freshSelection = await screen.findByTestId('presentation-selection');
    expect(within(freshSelection).getByTestId('presentation-selection-count')).toHaveTextContent(
      '0 / 50 seçildi'
    );
    expect(
      within(freshSelection).queryByTestId('presentation-selected-list')
    ).not.toBeInTheDocument();
  });

  it('opens and closes media channel with consent-gated camera and microphone controls', async () => {
    let media: Record<string, unknown> = {
      ...closedMedia,
      sessionId: 'session-1',
      canManageChannel: true
    };
    const fetchMock = stubApi({
      current: () => jsonResponse({ active: activeSession(), lastEnded: null }),
      mediaCurrent: () => jsonResponse(media),
      openChannel: () => {
        media = {
          ...media,
          channelOpen: true,
          consents: { audio: false, video: true }
        };
        return jsonResponse(media);
      },
      closeChannel: () => {
        media = { ...closedMedia, sessionId: 'session-1' };
        return jsonResponse(media);
      },
      consentCheck: (mediaType) => {
        if (mediaType === 'video') {
          return jsonResponse({ ...media, consents: { audio: false, video: true } });
        }
        return jsonResponse(
          {
            title: 'Bu medya türü için açık rıza gerekli. Açık Rıza ekranından izin verin.',
            code: 'media_consent_required'
          },
          409
        );
      }
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<TrainingAdminPage />);
    expect(await screen.findByTestId('media-channel-status')).toHaveTextContent(
      'Medya kanalı kapalı'
    );
    fireEvent.click(screen.getByRole('button', { name: 'Kanalı aç' }));
    await waitFor(() => expect(screen.getByTestId('media-channel-status')).toHaveTextContent('Medya kanalı açık'));
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Medya kanalı açık'));
    const adapter = adapterMock.state.instances[0];
    await waitFor(() => expect(adapter.openCalls.some((call) => call.key === 'main')).toBe(true));

    fireEvent.click(screen.getByRole('button', { name: 'Kamerayı aç' }));
    await waitFor(() => expect(screen.getByTestId('trainer-camera-status')).toHaveTextContent('Kamera açık'));
    expect(adapter.setSourcesCalls.at(-1)?.sources).toContain('camera');

    fireEvent.click(screen.getByRole('button', { name: 'Mikrofonu aç' }));
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent(/Ses açık rızası gerekli/));
    expect(screen.getByRole('link', { name: 'Açık Rıza ekranına git' })).toHaveAttribute(
      'href',
      '/consent'
    );
    expect(adapter.setSourcesCalls.at(-1)?.sources).not.toContain('microphone');

    fireEvent.click(screen.getByRole('button', { name: 'Kamerayı kapat' }));
    await waitFor(() => expect(screen.getByTestId('trainer-camera-status')).toHaveTextContent('Kamera kapalı'));
    expect(adapter.setSourcesCalls.at(-1)?.sources).toEqual([]);

    fireEvent.click(screen.getByRole('button', { name: 'Kanalı kapat' }));
    await waitFor(() => expect(screen.getByTestId('media-channel-status')).toHaveTextContent('Medya kanalı kapalı'));
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Medya kanalı kapalı'));
    expect(adapter.closeAllCalls).toBeGreaterThanOrEqual(1);
    expect(screen.queryByTestId('trainer-media-controls')).not.toBeInTheDocument();
  });

  it('shows pending floor requests, grants multiple and revokes floor', async () => {
    const ayse = { userId: 'user-ayse', displayName: 'Ayşe Yılmaz' };
    const mehmet = { userId: 'user-mehmet', displayName: 'Mehmet Kaya' };
    let media: Record<string, unknown> = {
      ...closedMedia,
      sessionId: 'session-1',
      channelOpen: true,
      pendingRequests: [ayse, mehmet],
      grantedParticipants: []
    };
    const fetchMock = stubApi({
      current: () => jsonResponse({ active: activeSession(), lastEnded: null }),
      mediaCurrent: () => jsonResponse(media),
      grantFloor: (userId) => {
        const person = userId === ayse.userId ? ayse : mehmet;
        const pending = (media.pendingRequests as Array<typeof ayse>).filter((item) => item.userId !== userId);
        const granted = [...(media.grantedParticipants as Array<typeof ayse>), person];
        media = { ...media, pendingRequests: pending, grantedParticipants: granted };
        return jsonResponse(media);
      },
      revokeFloor: (userId) => {
        media = {
          ...media,
          grantedParticipants: (media.grantedParticipants as Array<typeof ayse>).filter(
            (item) => item.userId !== userId
          )
        };
        return jsonResponse(media);
      }
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<TrainingAdminPage />);
    expect(await screen.findByText('Ayşe Yılmaz')).toBeInTheDocument();
    expect(screen.getByText('Mehmet Kaya')).toBeInTheDocument();

    const ayseRow = screen.getByText('Ayşe Yılmaz').closest('li')!;
    fireEvent.click(within(ayseRow).getByRole('button', { name: 'Söz ver' }));
    await waitFor(() => expect(screen.getByTestId('granted-floor-user-ayse')).toHaveTextContent('Ayşe Yılmaz'));
    const mehmetRow = screen.getByText('Mehmet Kaya').closest('li')!;
    fireEvent.click(within(mehmetRow).getByRole('button', { name: 'Söz ver' }));
    await waitFor(() => expect(screen.getByTestId('granted-floor-user-mehmet')).toBeInTheDocument());
    expect(screen.getByTestId('granted-floor-user-ayse')).toBeInTheDocument();

    const adapter = adapterMock.state.instances[0];
    await waitFor(() => expect(adapter.openCalls.map((call) => call.key)).toEqual(
      expect.arrayContaining(['floor:user-ayse', 'floor:user-mehmet'])
    ));

    const grantedAyseRow = screen.getByTestId('granted-floor-user-ayse');
    fireEvent.click(within(grantedAyseRow).getByRole('button', { name: 'Sözü kes' }));
    await waitFor(() => expect(screen.queryByTestId('granted-floor-user-ayse')).not.toBeInTheDocument());
    expect(screen.getByTestId('granted-floor-user-mehmet')).toBeInTheDocument();
    await waitFor(() => expect(adapter.closeCalls).toContain('floor:user-ayse'));

    media = { ...media, grantedParticipants: [] };
    await act(async () => {
      hub.handlers!.onMediaChanged?.();
    });
    await waitFor(() => expect(adapter.closeCalls).toContain('floor:user-mehmet'));
    const closeIndex = adapter.callLog.lastIndexOf('close:floor:user-mehmet');
    const refreshIndex = adapter.callLog.lastIndexOf('refreshAll');
    expect(closeIndex).toBeGreaterThanOrEqual(0);
    expect(refreshIndex).toBeGreaterThan(closeIndex);
    expect(screen.queryByText(/Medya bağlantısı kurulamadı/, { selector: 'p.ks-notice' })).not.toBeInTheDocument();
  });

  it('renders muted local preview and trainer floor previews, removing them when tracks end', async () => {
    const ayse = { userId: 'user-ayse', displayName: 'Ayşe Yılmaz' };
    const media = {
      ...closedMedia,
      sessionId: 'session-1',
      channelOpen: true,
      canManageChannel: true,
      grantedParticipants: [ayse],
      consents: { audio: true, video: true }
    };
    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () => jsonResponse({ active: activeSession(), lastEnded: null }),
        mediaCurrent: () => jsonResponse(media),
        consentCheck: () => jsonResponse(media)
      })
    );
    vi.spyOn(HTMLMediaElement.prototype, 'play').mockResolvedValue(undefined);

    render(<TrainingAdminPage />);
    await screen.findByTestId('trainer-media-controls');
    const adapter = adapterMock.state.instances[0];
    await waitFor(() =>
      expect(adapter.openCalls.some((call) => call.key === 'floor:user-ayse')).toBe(true)
    );

    expect(screen.queryByTestId('trainer-local-preview')).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Kamerayı aç' }));
    await waitFor(() => expect(screen.getByTestId('trainer-local-preview')).toBeInTheDocument());
    expect((screen.getByTestId('trainer-local-preview') as HTMLVideoElement).muted).toBe(true);

    act(() => {
      adapter.emitRemoteTrack({
        key: 'floor:user-ayse',
        identity: 'user-ayse',
        kind: 'video',
        track: { id: 'floor-video-track' }
      });
      adapter.emitRemoteTrack({
        key: 'floor:user-ayse',
        identity: 'user-ayse',
        kind: 'audio',
        track: { id: 'floor-audio-track' }
      });
    });
    expect(await screen.findByTestId('floor-video-user-ayse')).toBeInTheDocument();
    expect(screen.getByTestId('floor-audio-user-ayse')).toBeInTheDocument();

    act(() => {
      adapter.emitRemoteTrackRemoved({ key: 'floor:user-ayse', kind: 'video' });
    });
    await waitFor(() => expect(screen.queryByTestId('floor-video-user-ayse')).not.toBeInTheDocument());
    expect(screen.getByTestId('floor-audio-user-ayse')).toBeInTheDocument();

    act(() => {
      adapter.emitRemoteTrackRemoved({ key: 'floor:user-ayse', kind: 'audio' });
    });
    await waitFor(() => expect(screen.queryByTestId('floor-audio-user-ayse')).not.toBeInTheDocument());

    fireEvent.click(screen.getByRole('button', { name: 'Kamerayı kapat' }));
    await waitFor(() =>
      expect(screen.queryByTestId('trainer-local-preview')).not.toBeInTheDocument()
    );
  });

  it('shows device permission, connection and media error states', async () => {
    const fetchMock = stubApi({
      current: () => jsonResponse({ active: activeSession(), lastEnded: null }),
      mediaCurrent: () =>
        jsonResponse({
          ...closedMedia,
          sessionId: 'session-1',
          channelOpen: true,
          consents: { audio: true, video: true }
        }),
      consentCheck: () =>
        jsonResponse({
          ...closedMedia,
          sessionId: 'session-1',
          channelOpen: true,
          consents: { audio: true, video: true }
        })
    });
    vi.stubGlobal('fetch', fetchMock);

    const view = render(<TrainingAdminPage />);
    await screen.findByTestId('trainer-media-controls');
    const adapter = adapterMock.state.instances[0];

    adapter.nextSetSourcesError = { key: 'main', code: 'permission_denied', source: 'camera' };
    fireEvent.click(screen.getByRole('button', { name: 'Kamerayı aç' }));
    expect(await screen.findByText(/Kamera\/mikrofon izni reddedildi/, { selector: 'p.ks-notice' })).toBeInTheDocument();
    expect(screen.getByTestId('trainer-camera-status')).toHaveTextContent('Kamera kapalı');
    expect(screen.getByRole('button', { name: 'Kamerayı aç' })).toBeInTheDocument();

    act(() => {
      adapter.emitError({ key: 'main', code: 'device_busy', source: 'microphone' });
    });
    expect(await screen.findByText(/başka bir uygulama tarafından kullanılıyor/, { selector: 'p.ks-notice' })).toBeInTheDocument();

    act(() => {
      adapter.emitError({ key: 'floor:user-ayse', code: 'connection_failed' });
    });
    expect(await screen.findByText(/Medya bağlantısı kurulamadı/, { selector: 'p.ks-notice' })).toBeInTheDocument();
    view.unmount();

    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () => jsonResponse({ active: activeSession(), lastEnded: null }),
        mediaCurrent: () =>
          jsonResponse({ ...closedMedia, sessionId: 'session-1', mediaAvailable: false })
      })
    );
    render(<TrainingAdminPage />);
    expect(
      await screen.findByText('Medya hizmeti şu an kullanılamıyor. Eğitim sunumla devam ediyor.', {
        selector: 'p.ks-notice'
      })
    ).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Kanalı aç' })).toBeDisabled();
  });

  it('refreshes media connections when the hub reconnects', async () => {
    let mediaCalls = 0;
    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () => jsonResponse({ active: activeSession(), lastEnded: null }),
        mediaCurrent: () => {
          mediaCalls += 1;
          return jsonResponse({ ...closedMedia, sessionId: 'session-1', channelOpen: true });
        }
      })
    );
    render(<TrainingAdminPage />);
    await screen.findByTestId('trainer-media-controls');
    const adapter = adapterMock.state.instances[0];
    await waitFor(() => expect(adapter.openCalls.some((call) => call.key === 'main')).toBe(true));
    const callsBefore = mediaCalls;

    await act(async () => {
      hub.handlers!.onReconnected?.();
    });
    await waitFor(() => expect(adapter.refreshAllCalls).toBeGreaterThan(0));
    expect(mediaCalls).toBeGreaterThan(callsBefore);
  });

  it('shows non-consent media conflicts with the server message', async () => {
    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () => jsonResponse({ active: activeSession(), lastEnded: null }),
        mediaCurrent: () =>
          jsonResponse({
            ...closedMedia,
            sessionId: 'session-1',
            channelOpen: true,
            consents: { audio: true, video: true }
          }),
        consentCheck: () =>
          jsonResponse(
            { title: 'Medya kanalı kapalı.', code: 'media_channel_closed' },
            409
          )
      })
    );
    render(<TrainingAdminPage />);
    await screen.findByTestId('trainer-media-controls');

    fireEvent.click(screen.getByRole('button', { name: 'Kamerayı aç' }));
    expect(await screen.findByText('Medya kanalı kapalı.', { selector: 'p.ks-notice' })).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Açık Rıza ekranına git' })).not.toBeInTheDocument();
  });

  it('does not retry media connections after a state conflict', async () => {
    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () => jsonResponse({ active: activeSession(), lastEnded: null }),
        mediaCurrent: () =>
          jsonResponse({
            ...closedMedia,
            sessionId: 'session-1',
            channelOpen: true,
            consents: { audio: true, video: true }
          })
      })
    );
    render(<TrainingAdminPage />);
    await screen.findByTestId('trainer-media-controls');
    const adapter = adapterMock.state.instances[0];
    await waitFor(() => expect(adapter.openCalls.some((call) => call.key === 'main')).toBe(true));

    vi.useFakeTimers();
    const openCount = adapter.openCalls.length;
    act(() => {
      adapter.emitStateConflict('main');
      adapter.emitState({ key: 'main', status: 'disconnected' });
    });
    await act(async () => {
      await vi.advanceTimersByTimeAsync(12_000);
    });
    expect(adapter.openCalls.length).toBe(openCount);
    expect(adapter.refreshCalls).toHaveLength(0);
    vi.useRealTimers();
  });

  it('bounds automatic media reconnection retries with increasing delay', async () => {
    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () => jsonResponse({ active: activeSession(), lastEnded: null }),
        mediaCurrent: () =>
          jsonResponse({
            ...closedMedia,
            sessionId: 'session-1',
            channelOpen: true,
            consents: { audio: true, video: true }
          })
      })
    );
    render(<TrainingAdminPage />);
    await screen.findByTestId('trainer-media-controls');
    const adapter = adapterMock.state.instances[0];
    await waitFor(() => expect(adapter.openCalls.some((call) => call.key === 'main')).toBe(true));

    vi.useFakeTimers();
    adapter.refreshStatus = 'disconnected';
    act(() => {
      adapter.emitState({ key: 'main', status: 'disconnected' });
    });
    for (const delay of [3010, 6010, 12010]) {
      await act(async () => {
        await vi.advanceTimersByTimeAsync(delay);
      });
    }
    await act(async () => {
      await vi.advanceTimersByTimeAsync(120_000);
    });
    expect(adapter.refreshCalls).toHaveLength(3);

    adapter.refreshStatus = 'connected';
    await act(async () => {
      hub.handlers!.onMediaChanged?.();
    });
    await act(async () => {
      await vi.advanceTimersByTimeAsync(3010);
    });
    expect(adapter.refreshCalls).toHaveLength(4);
    vi.useRealTimers();
  });
});
