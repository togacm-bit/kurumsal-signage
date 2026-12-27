import { act, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { QuizLiveConnectionHandlers } from '../../shared/api/quizLiveHub';
import type { QuizLiveParticipantView } from '../../shared/api/client';
import { QuizLiveParticipantPage } from './QuizLiveParticipantPage';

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

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

function questionView(overrides: Record<string, unknown> = {}) {
  return {
    id: 'lq1',
    order: 1,
    totalQuestions: 2,
    text: 'Katılımcı sorusu',
    options: ['Birinci', 'İkinci', 'Üçüncü'],
    isOpen: true,
    durationSeconds: 20,
    remainingSeconds: 20,
    correctAnswer: null,
    ...overrides
  };
}

function emptyView(overrides: Partial<QuizLiveParticipantView> = {}): QuizLiveParticipantView {
  return {
    activeSessionId: null,
    activeStartedAtUtc: null,
    hasJoined: false,
    currentQuestion: null,
    myAnswerOptionIndex: null,
    myAnswerCorrect: null,
    lastFinished: null,
    ...overrides
  };
}

function activeView(overrides: Partial<QuizLiveParticipantView> = {}): QuizLiveParticipantView {
  return {
    activeSessionId: 'session-1',
    activeStartedAtUtc: '2026-12-18T10:00:00Z',
    hasJoined: false,
    currentQuestion: null,
    myAnswerOptionIndex: null,
    myAnswerCorrect: null,
    lastFinished: null,
    ...overrides
  };
}

interface ApiHandlers {
  current?: () => Response | Promise<Response>;
  join?: () => Response | Promise<Response>;
  answer?: (body: Record<string, unknown>) => Response | Promise<Response>;
}

function stubApi(handlers: ApiHandlers) {
  return vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input);
    const method = init?.method ?? 'GET';
    if (url.endsWith('/api/auth/antiforgery')) {
      return jsonResponse({ token: 'token' });
    }
    if (url.endsWith('/api/quiz/live/participant/current') && method === 'GET') {
      return handlers.current?.() ?? jsonResponse(emptyView());
    }
    if (url.endsWith('/api/quiz/live/participant/join') && method === 'POST') {
      return handlers.join?.() ?? jsonResponse({}, 500);
    }
    if (url.endsWith('/api/quiz/live/participant/answers') && method === 'POST') {
      const body = JSON.parse(String(init?.body)) as Record<string, unknown>;
      return handlers.answer?.(body) ?? jsonResponse({}, 500);
    }
    return jsonResponse({}, 404);
  });
}

describe('QuizLiveParticipantPage', () => {
  afterEach(() => {
    hub.handlers = null;
    hub.starts = 0;
    hub.stops = 0;
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('renders loading, no active quiz and error states', async () => {
    vi.stubGlobal('fetch', vi.fn(() => new Promise<Response>(() => {})));
    const loadingView = render(<QuizLiveParticipantPage />);
    expect(screen.getByRole('heading', { name: 'Canlı Sınav' })).toBeInTheDocument();
    expect(screen.getByRole('status')).toHaveTextContent('Yükleniyor...');
    loadingView.unmount();

    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () => jsonResponse(emptyView())
      })
    );
    const emptyViewRender = render(<QuizLiveParticipantPage />);
    expect(await screen.findByText('Şu anda aktif sınav yok')).toBeInTheDocument();
    emptyViewRender.unmount();

    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () => jsonResponse(activeView())
      })
    );
    const joinView = render(<QuizLiveParticipantPage />);
    expect(await screen.findByRole('button', { name: 'Sınava katıl' })).toBeInTheDocument();
    joinView.unmount();

    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () => jsonResponse({ title: 'Sunucu hatası oluştu.' }, 500)
      })
    );
    const errorView = render(<QuizLiveParticipantPage />);
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Sunucu hatası oluştu.'));
    errorView.unmount();

    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () => jsonResponse({ title: 'Bu işlem için yetkiniz yok.' }, 403)
      })
    );
    render(<QuizLiveParticipantPage />);
    expect(await screen.findByRole('heading', { name: 'Yetkiniz yok' })).toBeInTheDocument();
  });

  it('joins, answers once and sees question closed result', async () => {
    let resolveAnswer: ((response: Response) => void) | null = null;
    let answerBody: Record<string, unknown> | null = null;
    const joinedView = activeView({ hasJoined: true, currentQuestion: questionView() });
    const answeredView = activeView({
      hasJoined: true,
      currentQuestion: questionView(),
      myAnswerOptionIndex: 1
    });
    const fetchMock = stubApi({
      current: () => jsonResponse(activeView()),
      join: () => jsonResponse(joinedView),
      answer: (body) => {
        answerBody = body;
        return new Promise<Response>((resolve) => {
          resolveAnswer = resolve;
        });
      }
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<QuizLiveParticipantPage />);
    fireEvent.click(await screen.findByRole('button', { name: 'Sınava katıl' }));
    expect(await screen.findByText('Sınava katıldınız.', { selector: 'p' })).toBeInTheDocument();
    expect(screen.getByText('Katılımcı sorusu')).toBeInTheDocument();
    expect(screen.getByRole('group', { name: 'Seçenekler' })).toBeInTheDocument();
    expect(screen.getByRole('main')).toHaveTextContent('Kalan süre: 20 sn');

    fireEvent.click(screen.getByRole('button', { name: 'Cevapla' }));
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Bir seçenek seçmelisiniz.'));
    expect(answerBody).toBeNull();

    fireEvent.click(screen.getByRole('radio', { name: /İkinci/ }));
    fireEvent.click(screen.getByRole('button', { name: 'Cevapla' }));
    const submittingButton = await screen.findByRole('button', { name: 'Gönderiliyor...' });
    expect(submittingButton).toBeDisabled();
    expect(answerBody).toEqual({ questionId: 'lq1', selectedOptionIndex: 1 });

    resolveAnswer!(jsonResponse(answeredView));
    expect(await screen.findByText('Cevabınız alındı', { selector: 'p' })).toBeInTheDocument();
    expect(screen.getByText('Diğer katılımcılar bekleniyor...')).toBeInTheDocument();
    expect(screen.queryByRole('radio')).not.toBeInTheDocument();
    const answerCall = fetchMock.mock.calls.find(
      ([input, options]) =>
        String(input).endsWith('/api/quiz/live/participant/answers') &&
        options?.method === 'POST'
    );
    expect((answerCall?.[1]?.headers as Headers).get('X-XSRF-TOKEN')).toBe('token');

    act(() => {
      hub.handlers!.onParticipantStateChanged!(
        activeView({
          hasJoined: true,
          currentQuestion: questionView({
            isOpen: false,
            remainingSeconds: 0,
            correctAnswer: 'B'
          }),
          myAnswerOptionIndex: 1,
          myAnswerCorrect: true
        })
      );
    });
    expect(await screen.findByText(/Soru kapandı/)).toBeInTheDocument();
    const main = screen.getByRole('main');
    expect(main).toHaveTextContent('Doğru cevap: B');
    expect(main).toHaveTextContent('Sizin cevabınız: B) İkinci');
    expect(main).toHaveTextContent('(Doğru)');
  });

  it('shows waiting, time-up, summary and resync states', async () => {
    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () => jsonResponse(activeView({ hasJoined: true, currentQuestion: null }))
      })
    );
    const waitingView = render(<QuizLiveParticipantPage />);
    expect(await screen.findByText('Eğitmenin soru açması bekleniyor...', { selector: 'p' })).toBeInTheDocument();
    waitingView.unmount();

    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () =>
          jsonResponse(
            activeView({
              hasJoined: true,
              currentQuestion: questionView({ isOpen: true, remainingSeconds: 0 })
            })
          )
      })
    );
    const timeUpView = render(<QuizLiveParticipantPage />);
    expect(await screen.findByText('Süre doldu', { selector: 'p' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Cevapla' })).not.toBeInTheDocument();
    timeUpView.unmount();

    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () =>
          jsonResponse(
            emptyView({
              lastFinished: {
                sessionId: 'session-1',
                startedAtUtc: '2026-12-18T10:00:00Z',
                endedAtUtc: '2026-12-18T10:05:00Z',
                correctCount: 2,
                totalQuestions: 3
              }
            })
          )
      })
    );
    const summaryView = render(<QuizLiveParticipantPage />);
    expect(await screen.findByRole('heading', { name: 'Sınav sonucu' })).toBeInTheDocument();
    expect(screen.getByRole('main')).toHaveTextContent('Doğru cevap sayınız: 2 / 3');
    summaryView.unmount();

    let current = activeView({ hasJoined: true, currentQuestion: null });
    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () => jsonResponse(current)
      })
    );
    const resyncView = render(<QuizLiveParticipantPage />);
    expect(await screen.findByText('Eğitmenin soru açması bekleniyor...', { selector: 'p' })).toBeInTheDocument();
    await waitFor(() => expect(hub.handlers).not.toBeNull());

    current = activeView({
      hasJoined: true,
      currentQuestion: questionView({ text: 'Yeniden yüklenen soru' })
    });
    act(() => {
      hub.handlers!.onReconnected?.();
    });
    expect(await screen.findByText('Yeniden yüklenen soru')).toBeInTheDocument();

    current = activeView({ hasJoined: true, currentQuestion: null });
    act(() => {
      hub.handlers!.onPublicStateChanged?.(null);
    });
    expect(await screen.findByText('Eğitmenin soru açması bekleniyor...', { selector: 'p' })).toBeInTheDocument();

    resyncView.unmount();
    expect(hub.stops).toBeGreaterThan(0);
  });

  it('has labeled options and announces status without overflow on narrow screens', async () => {
    const longQuestion =
      'UzunSoruMetni'.repeat(30);
    const longOption = 'UzunSecenekMetni'.repeat(18);
    const view = activeView({
      hasJoined: true,
      currentQuestion: questionView({
        text: longQuestion,
        options: [longOption, 'Kısa seçenek', 'Üçüncü seçenek']
      })
    });
    const answered = {
      ...view,
      myAnswerOptionIndex: 0
    };
    vi.stubGlobal(
      'fetch',
      stubApi({
        current: () => jsonResponse(view),
        answer: () => jsonResponse(answered)
      })
    );

    render(<QuizLiveParticipantPage />);
    expect(await screen.findByText(longQuestion)).toBeInTheDocument();
    const main = screen.getByRole('main');
    expect(main).toHaveStyle({ overflowWrap: 'anywhere', width: '100%', boxSizing: 'border-box' });
    expect(main).toHaveStyle({ maxWidth: '32rem' });

    const group = screen.getByRole('group', { name: 'Seçenekler' });
    const radios = screen.getAllByRole('radio');
    expect(radios).toHaveLength(3);
    expect(group).toContainElement(radios[0]);
    expect(screen.getByRole('radio', { name: new RegExp(longOption) })).toBeEnabled();
    const optionText = screen.getByText(new RegExp(longOption));
    expect(optionText.closest('span')).toHaveStyle({ overflowWrap: 'anywhere' });

    fireEvent.click(screen.getByRole('button', { name: 'Cevapla' }));
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Bir seçenek seçmelisiniz.'));

    fireEvent.click(radios[0]);
    fireEvent.click(screen.getByRole('button', { name: 'Cevapla' }));
    const answerReceived = await screen.findByText('Cevabınız alındı', { selector: 'p' });
    expect(answerReceived).toBeInTheDocument();
    expect(answerReceived).not.toHaveAttribute('role');
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Cevabınız alındı'));
  });
});
