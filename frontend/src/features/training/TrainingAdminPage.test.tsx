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
  start?: (body: Record<string, unknown>) => Response | Promise<Response>;
  end?: () => Response | Promise<Response>;
}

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
    if (url.endsWith('/api/training/sessions') && method === 'POST') {
      const body = JSON.parse(String(init?.body)) as Record<string, unknown>;
      return handlers.start?.(body) ?? jsonResponse({}, 500);
    }
    if (url.endsWith('/api/training/sessions/active/end') && method === 'POST') {
      return handlers.end?.() ?? jsonResponse({}, 500);
    }
    return jsonResponse({}, 404);
  });
}

describe('TrainingAdminPage', () => {
  afterEach(() => {
    hub.handlers = null;
    hub.starts = 0;
    hub.stops = 0;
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
    expect(await screen.findByRole('alert')).toHaveTextContent('Sunucu hatası oluştu.');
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

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Eğitim konusu en fazla 120 karakter olabilir.'
    );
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
    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('En az bir ekipman seçmelisiniz.');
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
      equipmentIds: ['fire-extinguisher', 'ppe']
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
    expect(screen.getByText('Eğitim başlatıldı.')).toBeInTheDocument();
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
    expect(screen.getByText('Eğitim sona erdi.')).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Aktif eğitim oturumu' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Eğitimi bitir' })).not.toBeInTheDocument();

    const table = screen.getByRole('table');
    const headers = within(table)
      .getAllByRole('columnheader')
      .map((header) => header.textContent);
    expect(headers).toEqual(['Katılımcı', 'Katılım saati', 'Ayrılma saati', 'Toplam süre (sn)']);

    const rows = within(table).getAllByRole('row');
    const cells = within(rows[1])
      .getAllByRole('cell')
      .map((cell) => cell.textContent);
    expect(cells).toEqual(['Ayşe Yılmaz', '13:00:00', '13:05:30', '330']);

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
        startedAtUtc: '2026-12-18T10:00:00Z'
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
});
