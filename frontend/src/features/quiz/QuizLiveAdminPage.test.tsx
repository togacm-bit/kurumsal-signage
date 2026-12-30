import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { QuizLiveConnectionHandlers } from '../../shared/api/quizLiveHub';
import type {
  QuizLiveTrainerView,
  QuizQuestion
} from '../../shared/api/client';
import { QuizLiveAdminPage } from './QuizLiveAdminPage';

const hub = vi.hoisted(() => ({
  handlers: null as QuizLiveConnectionHandlers | null,
  starts: 0,
  stops: 0
}));

vi.mock('../../shared/api/quizLiveHub', () => ({
  createQuizLiveConnection: vi.fn((handlers: QuizLiveConnectionHandlers) => {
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

const bankQuestions: QuizQuestion[] = [
  {
    id: 'q1',
    text: 'İlk banka sorusu',
    options: ['Birinci', 'İkinci', 'Üçüncü'],
    correctAnswer: 'B',
    durationSeconds: 20
  },
  {
    id: 'q2',
    text: 'İkinci banka sorusu',
    options: ['Evet', 'Hayır'],
    correctAnswer: 'A',
    durationSeconds: 30
  }
];

function questionView(overrides: Record<string, unknown> = {}) {
  return {
    id: 'lq1',
    order: 1,
    totalQuestions: 2,
    text: 'Canlı soru metni',
    options: ['Birinci', 'İkinci', 'Üçüncü'],
    isOpen: true,
    durationSeconds: 20,
    remainingSeconds: 20,
    correctAnswer: null,
    ...overrides
  };
}

function activeTrainer(overrides: Partial<QuizLiveTrainerView> = {}): QuizLiveTrainerView {
  return {
    activeSessionId: 'session-1',
    activeStartedAtUtc: '2026-12-18T10:00:00Z',
    currentQuestion: {
      question: questionView(),
      distribution: { totalParticipants: 2, answeredCount: 1, optionCounts: [0, 1, 0] }
    },
    lastEnded: null,
    ...overrides
  };
}

function emptyTrainer(lastEnded: QuizLiveTrainerView['lastEnded'] = null): QuizLiveTrainerView {
  return {
    activeSessionId: null,
    activeStartedAtUtc: null,
    currentQuestion: null,
    lastEnded
  };
}

function summaryView() {
  return {
    sessionId: 'session-1',
    startedAtUtc: '2026-12-18T10:00:00Z',
    endedAtUtc: '2026-12-18T10:05:00Z',
    totalQuestions: 2,
    participants: [
      { userId: 'u1', displayName: 'Ayşe Yılmaz', correctCount: 1, totalQuestions: 2 }
    ]
  };
}

interface ApiHandlers {
  trainerCurrent?: () => Response | Promise<Response>;
  questions?: () => Response | Promise<Response>;
  start?: (body: Record<string, unknown>) => Response | Promise<Response>;
  close?: () => Response | Promise<Response>;
  next?: () => Response | Promise<Response>;
  end?: () => Response | Promise<Response>;
}

function stubApi(handlers: ApiHandlers) {
  return vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input);
    const method = init?.method ?? 'GET';
    if (url.endsWith('/api/auth/antiforgery')) {
      return jsonResponse({ token: 'token' });
    }
    if (url.endsWith('/api/quiz/live/trainer/current') && method === 'GET') {
      return handlers.trainerCurrent?.() ?? jsonResponse(emptyTrainer());
    }
    if (url.endsWith('/api/quiz/questions') && method === 'GET') {
      return handlers.questions?.() ?? jsonResponse(bankQuestions);
    }
    if (url.endsWith('/api/quiz/live/sessions') && method === 'POST') {
      const body = JSON.parse(String(init?.body)) as Record<string, unknown>;
      return handlers.start?.(body) ?? jsonResponse({}, 500);
    }
    if (url.endsWith('/api/quiz/live/sessions/active/question/close') && method === 'POST') {
      return handlers.close?.() ?? jsonResponse({}, 500);
    }
    if (url.endsWith('/api/quiz/live/sessions/active/question/next') && method === 'POST') {
      return handlers.next?.() ?? jsonResponse({}, 500);
    }
    if (url.endsWith('/api/quiz/live/sessions/active/end') && method === 'POST') {
      return handlers.end?.() ?? jsonResponse({}, 500);
    }
    return jsonResponse({}, 404);
  });
}

describe('QuizLiveAdminPage', () => {
  afterEach(() => {
    hub.handlers = null;
    hub.starts = 0;
    hub.stops = 0;
    vi.useRealTimers();
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('renders loading, empty, setup and error states', async () => {
    vi.stubGlobal('fetch', vi.fn(() => new Promise<Response>(() => {})));
    const loadingView = render(<QuizLiveAdminPage />);
    expect(screen.getByRole('heading', { name: 'Canlı Sınav' })).toHaveClass(
      'ks-page-header__title'
    );
    expect(screen.getByRole('status')).toHaveTextContent('Yükleniyor...');
    loadingView.unmount();

    vi.stubGlobal(
      'fetch',
      stubApi({
        trainerCurrent: () => jsonResponse(emptyTrainer()),
        questions: () => jsonResponse(bankQuestions)
      })
    );
    const emptyView = render(<QuizLiveAdminPage />);
    expect(await screen.findByText('Şu anda aktif sınav yok')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Yeni sınav' }));
    expect(screen.getByRole('heading', { name: 'Yeni sınav' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Yeni sınav' }).closest('.ks-panel')).not.toBeNull();
    expect(screen.getByRole('group', { name: 'Sınav soruları' })).toHaveClass('ks-fieldset');
    expect(
      screen.getByRole('group', { name: 'Sınav soruları' }).querySelector('.ks-checkbox-list')
    ).not.toBeNull();
    emptyView.unmount();

    vi.stubGlobal(
      'fetch',
      stubApi({
        trainerCurrent: () => jsonResponse(emptyTrainer()),
        questions: () => jsonResponse([])
      })
    );
    const noBankView = render(<QuizLiveAdminPage />);
    await screen.findByText('Şu anda aktif sınav yok');
    fireEvent.click(screen.getByRole('button', { name: 'Yeni sınav' }));
    expect(screen.getByText('Soru bankasında henüz soru yok.')).toBeInTheDocument();
    expect(
      screen.getByText('Soru bankasında henüz soru yok.').closest('.ks-empty-state')
    ).not.toBeNull();
    noBankView.unmount();

    vi.stubGlobal(
      'fetch',
      stubApi({
        trainerCurrent: () => jsonResponse(emptyTrainer(summaryView()))
      })
    );
    const summaryRender = render(<QuizLiveAdminPage />);
    expect(await screen.findByRole('heading', { name: 'Sınav özeti' })).toBeInTheDocument();
    expect(screen.getByText('Ayşe Yılmaz')).toBeInTheDocument();
    expect(screen.getByRole('main')).toHaveTextContent('Toplam soru: 2');
    const summaryTable = screen.getByRole('table');
    expect(summaryTable).toHaveClass('ks-schedule');
    expect(within(summaryTable).getByText('Canlı sınav sonuçları çizelgesi')).toBeInTheDocument();
    const summaryHeaders = within(summaryTable).getAllByRole('columnheader');
    expect(summaryHeaders.map((header) => header.textContent)).toEqual([
      'Katılımcı',
      'Doğru',
      'Toplam'
    ]);
    for (const header of summaryHeaders) {
      expect(header).toHaveAttribute('scope', 'col');
    }
    expect(
      within(within(summaryTable).getAllByRole('row')[1])
        .getAllByRole('cell')
        .map((cell) => cell.getAttribute('data-label'))
    ).toEqual(['Katılımcı', 'Doğru', 'Toplam']);
    summaryRender.unmount();

    vi.stubGlobal(
      'fetch',
      stubApi({
        trainerCurrent: () =>
          jsonResponse(emptyTrainer({ ...summaryView(), participants: [] }))
      })
    );
    const emptySummaryView = render(<QuizLiveAdminPage />);
    expect(await screen.findByRole('heading', { name: 'Sınav özeti' })).toBeInTheDocument();
    expect(screen.getByRole('main')).toHaveTextContent('Toplam soru: 2');
    expect(screen.getByText('Henüz katılımcı yok').closest('.ks-empty-state')).not.toBeNull();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
    expect(screen.queryByText('Şu anda aktif sınav yok')).not.toBeInTheDocument();
    emptySummaryView.unmount();

    vi.stubGlobal(
      'fetch',
      stubApi({
        trainerCurrent: () => jsonResponse({ title: 'Sunucu hatası oluştu.' }, 500)
      })
    );
    const errorView = render(<QuizLiveAdminPage />);
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Sunucu hatası oluştu.'));
    expect(screen.queryByText('Şu anda aktif sınav yok')).not.toBeInTheDocument();
    errorView.unmount();

    vi.stubGlobal(
      'fetch',
      stubApi({
        trainerCurrent: () => jsonResponse({ title: 'Bu işlem için yetkiniz yok.' }, 403)
      })
    );
    render(<QuizLiveAdminPage />);
    expect(await screen.findByRole('heading', { name: 'Yetkiniz yok' })).toBeInTheDocument();
  });

  it('keeps a logical keyboard order through the setup form', async () => {
    vi.stubGlobal(
      'fetch',
      stubApi({
        trainerCurrent: () => jsonResponse(emptyTrainer()),
        questions: () => jsonResponse(bankQuestions)
      })
    );

    render(<QuizLiveAdminPage />);
    await screen.findByText('Şu anda aktif sınav yok');
    fireEvent.click(screen.getByRole('button', { name: 'Yeni sınav' }));

    const checkboxes = within(screen.getByRole('group', { name: 'Sınav soruları' })).getAllByRole(
      'checkbox'
    );
    const start = screen.getByRole('button', { name: 'Sınavı başlat' });
    const cancel = screen.getByRole('button', { name: 'Vazgeç' });

    expectTabOrder([...checkboxes, start, cancel]);
  });

  it('validates selection and starts a quiz, showing active question and counts', async () => {
    let resolveStart: ((response: Response) => void) | null = null;
    let postedBody: Record<string, unknown> | null = null;
    const fetchMock = stubApi({
      trainerCurrent: () => jsonResponse(emptyTrainer()),
      questions: () => jsonResponse(bankQuestions),
      start: (body) => {
        postedBody = body;
        return new Promise<Response>((resolve) => {
          resolveStart = resolve;
        });
      }
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<QuizLiveAdminPage />);
    await screen.findByText('Şu anda aktif sınav yok');
    fireEvent.click(screen.getByRole('button', { name: 'Yeni sınav' }));

    fireEvent.click(screen.getByRole('button', { name: 'Sınavı başlat' }));
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('En az bir soru seçmelisiniz.'));
    expect(postedBody).toBeNull();

    fireEvent.click(screen.getByRole('checkbox', { name: /İkinci banka sorusu/ }));
    fireEvent.click(screen.getByRole('checkbox', { name: /İlk banka sorusu/ }));
    expect(screen.getByRole('main')).toHaveTextContent('Seçilen soru sayısı: 2');
    fireEvent.click(screen.getByRole('button', { name: 'Sınavı başlat' }));

    const startingButton = await screen.findByRole('button', { name: 'Başlatılıyor...' });
    expect(startingButton).toBeDisabled();
    expect(postedBody).toEqual({ questionIds: ['q2', 'q1'] });

    resolveStart!(jsonResponse(activeTrainer()));
    expect(await screen.findByRole('heading', { name: 'Aktif canlı sınav' })).toBeInTheDocument();
    const main = screen.getByRole('main');
    expect(main).toHaveTextContent('Sınav başlatıldı.');
    expect(main).toHaveTextContent('Canlı soru metni');
    expect(main).toHaveTextContent('Soru 1 / 2');
    expect(main).toHaveTextContent('Kalan süre: 20 sn');
    expect(main).toHaveTextContent('Katılımcı: 2');
    expect(main).toHaveTextContent('Cevap veren: 1');
    const optionCounts = screen.getAllByRole('listitem').map((item) => item.textContent);
    expect(optionCounts).toEqual([
      'A) Birinci — 0',
      'B) İkinci — 1',
      'C) Üçüncü — 0'
    ]);
    for (const item of screen.getAllByRole('listitem')) {
      expect(item).toHaveClass('ks-answer-row');
      expect(item).not.toHaveAttribute('data-correct');
    }
    expect(main.querySelector('.ks-meta-row')).not.toBeNull();
    expect(screen.queryByRole('heading', { name: 'Yeni sınav' })).not.toBeInTheDocument();

    const startCall = fetchMock.mock.calls.find(
      ([input, options]) =>
        String(input).endsWith('/api/quiz/live/sessions') && options?.method === 'POST'
    );
    expect((startCall?.[1]?.headers as Headers).get('X-XSRF-TOKEN')).toBe('token');
  });

  it('closes question, advances and ends quiz with summary', async () => {
    let currentTrainer = activeTrainer();
    const closedTrainer = activeTrainer({
      currentQuestion: {
        question: questionView({ isOpen: false, remainingSeconds: 0, correctAnswer: 'B' }),
        distribution: { totalParticipants: 2, answeredCount: 1, optionCounts: [0, 1, 0] }
      }
    });
    const secondTrainer = activeTrainer({
      currentQuestion: {
        question: questionView({
          id: 'lq2',
          order: 2,
          text: 'İkinci canlı soru',
          options: ['Evet', 'Hayır'],
          durationSeconds: 30,
          remainingSeconds: 30
        }),
        distribution: { totalParticipants: 2, answeredCount: 0, optionCounts: [0, 0] }
      }
    });
    const summary = summaryView();

    vi.stubGlobal(
      'fetch',
      stubApi({
        trainerCurrent: () => jsonResponse(currentTrainer),
        close: () => {
          currentTrainer = closedTrainer;
          return jsonResponse(closedTrainer);
        },
        next: () => {
          currentTrainer = secondTrainer;
          return jsonResponse(secondTrainer);
        },
        end: () => {
          currentTrainer = emptyTrainer(summary);
          return jsonResponse(summary);
        }
      })
    );

    render(<QuizLiveAdminPage />);
    await screen.findByRole('heading', { name: 'Aktif canlı sınav' });
    expect(screen.queryByRole('button', { name: 'Sonraki soru' })).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Soruyu bitir' }));
    expect(await screen.findByText('Soru kapatıldı.', { selector: 'p.ks-notice--success' })).toBeInTheDocument();
    let main = screen.getByRole('main');
    expect(main).toHaveTextContent('Soru 1 / 2 — Soru kapandı');
    expect(main).toHaveTextContent('Doğru cevap: B');
    const closedItems = screen.getAllByRole('listitem');
    expect(closedItems[0]).not.toHaveAttribute('data-correct');
    expect(closedItems[1]).toHaveAttribute('data-correct', 'true');
    expect(closedItems[1]).toHaveTextContent('Doğru cevap');
    expect(closedItems[2]).not.toHaveAttribute('data-correct');
    expect(screen.queryByRole('button', { name: 'Soruyu bitir' })).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Sonraki soru' }));
    expect(await screen.findByText('İkinci canlı soru')).toBeInTheDocument();
    main = screen.getByRole('main');
    expect(main).toHaveTextContent('Sonraki soru açıldı.');
    expect(main).toHaveTextContent('Soru 2 / 2');
    expect(main).toHaveTextContent('Kalan süre: 30 sn');

    fireEvent.click(screen.getByRole('button', { name: 'Sınavı bitir' }));
    expect(await screen.findByRole('heading', { name: 'Sınav özeti' })).toBeInTheDocument();
    expect(screen.getByText('Sınav sona erdi.', { selector: 'p.ks-notice--success' })).toBeInTheDocument();
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Sınav sona erdi.'));
    expect(screen.queryByRole('heading', { name: 'Aktif canlı sınav' })).not.toBeInTheDocument();
    const table = screen.getByRole('table');
    const cells = within(within(table).getAllByRole('row')[1])
      .getAllByRole('cell')
      .map((cell) => cell.textContent);
    expect(cells).toEqual(['Ayşe Yılmaz', '1', '2']);
  });

  it('resyncs after hub reconnect and shows live updates', async () => {
    let currentTrainer = emptyTrainer();
    let currentCalls = 0;
    vi.stubGlobal(
      'fetch',
      stubApi({
        trainerCurrent: () => {
          currentCalls += 1;
          return jsonResponse(currentTrainer);
        }
      })
    );

    const view = render(<QuizLiveAdminPage />);
    expect(await screen.findByText('Şu anda aktif sınav yok')).toBeInTheDocument();
    await waitFor(() => expect(hub.handlers).not.toBeNull());

    act(() => {
      hub.handlers!.onTrainerStateChanged!(
        activeTrainer({
          currentQuestion: {
            question: questionView({ text: 'Hub ile gelen soru' }),
            distribution: { totalParticipants: 1, answeredCount: 0, optionCounts: [0, 0, 0] }
          }
        })
      );
    });
    expect(await screen.findByText('Hub ile gelen soru')).toBeInTheDocument();

    currentTrainer = emptyTrainer(summaryView());
    const callsBeforeReconnect = currentCalls;
    act(() => {
      hub.handlers!.onReconnected?.();
    });
    expect(await screen.findByRole('heading', { name: 'Sınav özeti' })).toBeInTheDocument();
    expect(currentCalls).toBeGreaterThan(callsBeforeReconnect);

    view.unmount();
    expect(hub.stops).toBeGreaterThan(0);
  });

  it('has labeled controls and announces errors', async () => {
    vi.stubGlobal(
      'fetch',
      stubApi({
        trainerCurrent: () => jsonResponse(emptyTrainer()),
        questions: () => jsonResponse(bankQuestions),
        start: () => jsonResponse({ title: 'Zaten aktif bir canlı sınav var.' }, 409)
      })
    );

    render(<QuizLiveAdminPage />);
    await screen.findByText('Şu anda aktif sınav yok');
    fireEvent.click(screen.getByRole('button', { name: 'Yeni sınav' }));

    const bankGroup = screen.getByRole('group', { name: 'Sınav soruları' });
    expect(within(bankGroup).getAllByRole('checkbox')).toHaveLength(2);
    expect(screen.getByRole('checkbox', { name: /İlk banka sorusu/ })).toBeEnabled();
    expect(screen.getByRole('checkbox', { name: /İkinci banka sorusu/ })).toBeEnabled();
    expect(screen.getByText('1–50 soru seçin; seçim sırası soru sırasıdır.')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Sınavı başlat' }));
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('En az bir soru seçmelisiniz.'));

    fireEvent.click(screen.getByRole('checkbox', { name: /İlk banka sorusu/ }));
    fireEvent.click(screen.getByRole('button', { name: 'Sınavı başlat' }));
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Zaten aktif bir canlı sınav var.'));
    expect(screen.getByRole('checkbox', { name: /İlk banka sorusu/ })).toBeChecked();
    expect(screen.getByRole('checkbox', { name: /İkinci banka sorusu/ })).not.toBeChecked();
    expect(screen.getByRole('main')).toHaveTextContent('Seçilen soru sayısı: 1');

    fireEvent.click(screen.getByRole('button', { name: 'Vazgeç' }));
    expect(screen.queryByRole('heading', { name: 'Yeni sınav' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Yeni sınav' })).toBeInTheDocument();
  });

  it('counts down the remaining seconds and refreshes when time expires', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    let currentCalls = 0;
    vi.stubGlobal(
      'fetch',
      stubApi({
        trainerCurrent: () => {
          currentCalls += 1;
          return jsonResponse(currentCalls === 1 ? activeTrainer() : emptyTrainer());
        }
      })
    );

    render(<QuizLiveAdminPage />);
    expect(await screen.findByRole('heading', { name: 'Aktif canlı sınav' })).toBeInTheDocument();
    expect(screen.getByRole('main')).toHaveTextContent('Kalan süre: 20 sn');

    await act(async () => {
      await vi.advanceTimersByTimeAsync(1000);
    });
    expect(screen.getByRole('main')).toHaveTextContent('Kalan süre: 19 sn');
    expect(currentCalls).toBe(1);

    await act(async () => {
      await vi.advanceTimersByTimeAsync(19000);
    });
    await waitFor(() => expect(currentCalls).toBeGreaterThanOrEqual(2));
    expect(await screen.findByText('Şu anda aktif sınav yok')).toBeInTheDocument();
  });

  it('caps the live quiz question selection at 50', async () => {
    const bank = Array.from({ length: 51 }, (_, index) => ({
      id: `q${index}`,
      text: `Banka sorusu ${index}`,
      options: ['Birinci', 'İkinci'],
      correctAnswer: 'A',
      durationSeconds: 20
    }));
    vi.stubGlobal(
      'fetch',
      stubApi({
        trainerCurrent: () => jsonResponse(emptyTrainer()),
        questions: () => jsonResponse(bank)
      })
    );

    render(<QuizLiveAdminPage />);
    await screen.findByText('Şu anda aktif sınav yok');
    fireEvent.click(screen.getByRole('button', { name: 'Yeni sınav' }));
    const bankGroup = screen.getByRole('group', { name: 'Sınav soruları' });
    const checkboxes = within(bankGroup).getAllByRole('checkbox');
    expect(checkboxes).toHaveLength(51);
    for (let index = 0; index < 50; index += 1) {
      fireEvent.click(checkboxes[index]);
    }
    expect(screen.getByRole('main')).toHaveTextContent('Seçilen soru sayısı: 50');

    fireEvent.click(checkboxes[50]);
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('En fazla 50 soru seçebilirsiniz.'));
    expect(screen.getByRole('main')).toHaveTextContent('Seçilen soru sayısı: 50');
    expect(checkboxes[50]).not.toBeChecked();
  });

  it('disables actions and shows busy labels while closing, advancing and ending', async () => {
    let currentTrainer = activeTrainer();
    let resolveClose: ((response: Response) => void) | null = null;
    let resolveNext: ((response: Response) => void) | null = null;
    let resolveEnd: ((response: Response) => void) | null = null;
    const closedTrainer = activeTrainer({
      currentQuestion: {
        question: questionView({ isOpen: false, remainingSeconds: 0, correctAnswer: 'B' }),
        distribution: { totalParticipants: 2, answeredCount: 1, optionCounts: [0, 1, 0] }
      }
    });
    const secondTrainer = activeTrainer({
      currentQuestion: {
        question: questionView({
          id: 'lq2',
          order: 2,
          text: 'İkinci canlı soru',
          options: ['Evet', 'Hayır'],
          durationSeconds: 30,
          remainingSeconds: 30
        }),
        distribution: { totalParticipants: 2, answeredCount: 0, optionCounts: [0, 0] }
      }
    });
    const summary = summaryView();

    vi.stubGlobal(
      'fetch',
      stubApi({
        trainerCurrent: () => jsonResponse(currentTrainer),
        close: () =>
          new Promise<Response>((resolve) => {
            resolveClose = resolve;
          }),
        next: () =>
          new Promise<Response>((resolve) => {
            resolveNext = resolve;
          }),
        end: () =>
          new Promise<Response>((resolve) => {
            resolveEnd = resolve;
          })
      })
    );

    render(<QuizLiveAdminPage />);
    await screen.findByRole('heading', { name: 'Aktif canlı sınav' });

    fireEvent.click(screen.getByRole('button', { name: 'Soruyu bitir' }));
    const closing = await screen.findByRole('button', { name: 'Kapatılıyor...' });
    expect(closing).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Sınavı bitir' })).toBeDisabled();
    resolveClose!(jsonResponse(closedTrainer));
    expect(await screen.findByText('Soru kapatıldı.', { selector: 'p.ks-notice--success' })).toBeInTheDocument();
    currentTrainer = closedTrainer;

    fireEvent.click(screen.getByRole('button', { name: 'Sonraki soru' }));
    const opening = await screen.findByRole('button', { name: 'Açılıyor...' });
    expect(opening).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Sınavı bitir' })).toBeDisabled();
    resolveNext!(jsonResponse(secondTrainer));
    expect(await screen.findByText('Sonraki soru açıldı.', { selector: 'p.ks-notice--success' })).toBeInTheDocument();
    currentTrainer = secondTrainer;

    fireEvent.click(screen.getByRole('button', { name: 'Sınavı bitir' }));
    const ending = await screen.findByRole('button', { name: 'Bitiriliyor...' });
    expect(ending).toBeDisabled();
    resolveEnd!(jsonResponse(summary));
    expect(await screen.findByRole('heading', { name: 'Sınav özeti' })).toBeInTheDocument();
    expect(screen.getByText('Sınav sona erdi.', { selector: 'p.ks-notice--success' })).toBeInTheDocument();
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Sınav sona erdi.'));
  });

  it('shows a Turkish alert when a live quiz action fails and re-enables the actions', async () => {
    vi.stubGlobal(
      'fetch',
      stubApi({
        trainerCurrent: () => jsonResponse(activeTrainer()),
        close: () => jsonResponse({ title: 'Soru kapatılamadı.' }, 500),
        next: () => jsonResponse({ title: 'Sonraki soru açılamadı.' }, 500),
        end: () => jsonResponse({ title: 'Sınav bitirilemedi.' }, 500)
      })
    );

    render(<QuizLiveAdminPage />);
    await screen.findByRole('heading', { name: 'Aktif canlı sınav' });

    fireEvent.click(screen.getByRole('button', { name: 'Soruyu bitir' }));
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Soru kapatılamadı.'));
    expect(screen.getByRole('button', { name: 'Soruyu bitir' })).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Sınavı bitir' })).toBeEnabled();

    await waitFor(() => expect(hub.handlers).not.toBeNull());
    act(() => {
      hub.handlers!.onTrainerStateChanged!(
        activeTrainer({
          currentQuestion: {
            question: questionView({ isOpen: false, remainingSeconds: 0, correctAnswer: 'B' }),
            distribution: { totalParticipants: 2, answeredCount: 1, optionCounts: [0, 1, 0] }
          }
        })
      );
    });

    fireEvent.click(screen.getByRole('button', { name: 'Sonraki soru' }));
    await waitFor(() =>
      expect(screen.getByRole('alert')).toHaveTextContent('Sonraki soru açılamadı.')
    );
    expect(screen.getByRole('button', { name: 'Sonraki soru' })).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Sınavı bitir' })).toBeEnabled();

    fireEvent.click(screen.getByRole('button', { name: 'Sınavı bitir' }));
    await waitFor(() =>
      expect(screen.getByRole('alert')).toHaveTextContent('Sınav bitirilemedi.')
    );
    expect(screen.getByRole('heading', { name: 'Aktif canlı sınav' })).toBeInTheDocument();
  });
});
