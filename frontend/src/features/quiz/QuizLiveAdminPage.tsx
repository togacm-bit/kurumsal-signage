import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react';
import { createQuizLiveConnection } from '../../shared/api/quizLiveHub';
import {
  ApiError,
  closeQuizLiveQuestion,
  endQuizLive,
  fetchQuizLiveTrainerCurrent,
  listQuizQuestions,
  openNextQuizLiveQuestion,
  startQuizLive,
  type QuizLiveTrainerView,
  type QuizQuestion
} from '../../shared/api/client';
import { texts } from '../../shared/texts';

const LETTERS = ['A', 'B', 'C', 'D', 'E', 'F'];
const MAX_QUESTIONS = 50;

function letterAt(index: number): string {
  return LETTERS[index] ?? '?';
}

function messageOf(error: unknown): string {
  return error instanceof ApiError && error.title ? error.title : texts.requestFailed;
}

function formatSelectionCount(template: string, values: Record<string, string | number>): string {
  return Object.entries(values).reduce(
    (result, [key, value]) => result.replace(`{${key}}`, String(value)),
    template
  );
}

export function QuizLiveAdminPage() {
  const [trainer, setTrainer] = useState<QuizLiveTrainerView | null>(null);
  const [questions, setQuestions] = useState<QuizQuestion[] | null>(null);
  const [loaded, setLoaded] = useState(false);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [forbidden, setForbidden] = useState(false);
  const [statusMessage, setStatusMessage] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);

  const [setupOpen, setSetupOpen] = useState(false);
  const [selection, setSelection] = useState<string[]>([]);
  const [selectionError, setSelectionError] = useState<string | null>(null);
  const [starting, setStarting] = useState(false);

  const [busyAction, setBusyAction] = useState<'close' | 'next' | 'end' | null>(null);

  const reload = useCallback(async () => {
    try {
      const current = await fetchQuizLiveTrainerCurrent();
      setTrainer(current);
      setLoadError(null);
    } catch (caught) {
      if (caught instanceof ApiError && caught.status === 403) {
        setForbidden(true);
        return;
      }

      setLoadError(messageOf(caught));
    }
  }, []);

  useEffect(() => {
    let cancelled = false;

    void (async () => {
      try {
        const [current, bank] = await Promise.all([
          fetchQuizLiveTrainerCurrent(),
          listQuizQuestions()
        ]);
        if (!cancelled) {
          setTrainer(current);
          setQuestions(bank);
          setLoaded(true);
        }
      } catch (caught) {
        if (cancelled) {
          return;
        }

        if (caught instanceof ApiError && caught.status === 403) {
          setForbidden(true);
          return;
        }

        setLoadError(messageOf(caught));
        setLoaded(true);
      }
    })();

    return () => {
      cancelled = true;
    };
  }, []);

  useEffect(() => {
    if (forbidden) {
      return;
    }

    const connection = createQuizLiveConnection({
      onTrainerStateChanged: (view) => {
        if (view) {
          setTrainer(view);
        }
      },
      onReconnected: () => {
        void reload();
      }
    });
    void connection.start();
    return () => {
      void connection.stop();
    };
  }, [forbidden, reload]);

  const activeQuestion = trainer?.activeSessionId ? trainer.currentQuestion : null;
  const question = activeQuestion?.question ?? null;
  const questionKey = question
    ? `${question.id}:${question.isOpen}:${question.remainingSeconds}`
    : '';
  const [timer, setTimer] = useState<{ key: string; seconds: number }>({
    key: '',
    seconds: 0
  });

  useEffect(() => {
    if (!question?.isOpen) {
      return;
    }

    setTimer({ key: questionKey, seconds: question.remainingSeconds });
    const interval = window.setInterval(() => {
      setTimer((previous) =>
        previous.key === questionKey
          ? { ...previous, seconds: Math.max(0, previous.seconds - 1) }
          : previous
      );
    }, 1000);
    return () => window.clearInterval(interval);
  }, [question?.isOpen, question?.remainingSeconds, questionKey]);

  const remaining = question
    ? question.isOpen
      ? timer.key === questionKey
        ? timer.seconds
        : question.remainingSeconds
      : 0
    : 0;
  const effectiveOpen = question?.isOpen === true && remaining > 0;

  const expiredRef = useRef<string | null>(null);
  useEffect(() => {
    if (question?.isOpen && remaining === 0 && expiredRef.current !== question.id) {
      expiredRef.current = question.id;
      void reload();
    }
  }, [question?.id, question?.isOpen, remaining, reload]);

  function toggleQuestion(id: string) {
    setSelectionError(null);
    if (selection.includes(id)) {
      setSelection(selection.filter((item) => item !== id));
      return;
    }

    if (selection.length >= MAX_QUESTIONS) {
      setSelectionError(texts.quizLiveSelectionTooMany);
      return;
    }

    setSelection([...selection, id]);
  }

  function closeSetup() {
    setSetupOpen(false);
    setSelection([]);
    setSelectionError(null);
  }

  async function handleStart(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setSelectionError(null);
    setStatusMessage(null);
    setActionError(null);

    if (selection.length === 0) {
      setSelectionError(texts.quizLiveSelectionRequired);
      return;
    }

    setStarting(true);
    try {
      const view = await startQuizLive(selection);
      setTrainer(view);
      setSetupOpen(false);
      setSelection([]);
      setStatusMessage(texts.quizLiveStartedStatus);
    } catch (caught) {
      setSelectionError(messageOf(caught));
    } finally {
      setStarting(false);
    }
  }

  async function handleCloseQuestion() {
    setActionError(null);
    setStatusMessage(null);
    setBusyAction('close');
    try {
      const view = await closeQuizLiveQuestion();
      setTrainer(view);
      setStatusMessage(texts.quizLiveClosedStatus);
    } catch (caught) {
      setActionError(messageOf(caught));
    } finally {
      setBusyAction(null);
    }
  }

  async function handleNextQuestion() {
    setActionError(null);
    setStatusMessage(null);
    setBusyAction('next');
    try {
      const view = await openNextQuizLiveQuestion();
      setTrainer(view);
      setStatusMessage(texts.quizLiveNextStatus);
    } catch (caught) {
      setActionError(messageOf(caught));
    } finally {
      setBusyAction(null);
    }
  }

  async function handleEndQuiz() {
    setActionError(null);
    setStatusMessage(null);
    setBusyAction('end');
    try {
      const summary = await endQuizLive();
      setTrainer({
        activeSessionId: null,
        activeStartedAtUtc: null,
        currentQuestion: null,
        lastEnded: summary
      });
      setStatusMessage(texts.quizLiveEndedStatus);
    } catch (caught) {
      setActionError(messageOf(caught));
    } finally {
      setBusyAction(null);
    }
  }

  if (forbidden) {
    return (
      <main
        style={{
          fontFamily: 'system-ui, sans-serif',
          maxWidth: '60rem',
          margin: '3rem auto',
          padding: '0 1rem',
          color: '#111827',
          boxSizing: 'border-box'
        }}
      >
        <h1>{texts.noPermissionTitle}</h1>
        <p>{texts.noPermissionMessage}</p>
      </main>
    );
  }

  const hasActive = trainer?.activeSessionId != null;

  return (
    <main
      style={{
        fontFamily: 'system-ui, sans-serif',
        maxWidth: '60rem',
        margin: '3rem auto',
        padding: '0 1rem',
        color: '#111827',
        boxSizing: 'border-box',
        overflowWrap: 'anywhere'
      }}
    >
      <h1>{texts.quizLiveTitle}</h1>
      <p>{texts.quizLiveAdminSubtitle}</p>

      {!loaded ? (
        <p role="status">{texts.loading}</p>
      ) : (
        <>
          {loadError && (
            <p role="alert" style={{ color: '#991b1b', fontWeight: 600 }}>
              {loadError}
            </p>
          )}
          {statusMessage && (
            <p role="status" style={{ color: '#166534', fontWeight: 600 }}>
              {statusMessage}
            </p>
          )}
          {actionError && (
            <p role="alert" style={{ color: '#991b1b', fontWeight: 600 }}>
              {actionError}
            </p>
          )}

          {hasActive && question && activeQuestion && (
            <section aria-labelledby="live-active-heading">
              <h2 id="live-active-heading">{texts.quizLiveActiveHeading}</h2>
              <p>
                {formatSelectionCount(texts.quizLiveQuestionProgress, {
                  order: question.order,
                  total: question.totalQuestions
                })}{' '}
                — {effectiveOpen ? texts.quizLiveQuestionStatusOpen : texts.quizLiveQuestionStatusClosed}
              </p>
              <h3 style={{ overflowWrap: 'anywhere', fontSize: '1.25rem' }}>{question.text}</h3>
              <p>
                <strong>{texts.quizLiveRemainingLabel}:</strong> {remaining}{' '}
                {texts.quizLiveDurationUnit}
              </p>
              <div
                style={{
                  display: 'flex',
                  flexWrap: 'wrap',
                  gap: '1.5rem',
                  margin: '0.75rem 0'
                }}
              >
                <p>
                  <strong>{texts.quizLiveParticipantsLabel}:</strong>{' '}
                  {activeQuestion.distribution.totalParticipants}
                </p>
                <p>
                  <strong>{texts.quizLiveAnsweredLabel}:</strong>{' '}
                  {activeQuestion.distribution.answeredCount}
                </p>
              </div>
              <h4>{texts.quizLiveDistributionHeading}</h4>
              <ul style={{ listStyle: 'none', padding: 0, margin: '0.5rem 0' }}>
                {question.options.map((option, index) => {
                  const letter = letterAt(index);
                  const count = activeQuestion.distribution.optionCounts[index] ?? 0;
                  const isCorrect = !effectiveOpen && question.correctAnswer === letter;
                  return (
                    <li
                      key={letter}
                      style={{
                        marginBottom: '0.5rem',
                        padding: '0.5rem',
                        border: isCorrect ? '2px solid #166534' : '1px solid #d1d5db',
                        borderRadius: '0.5rem',
                        overflowWrap: 'anywhere'
                      }}
                    >
                      <strong>{letter})</strong> {option} — {count}
                      {isCorrect && (
                        <strong style={{ color: '#166534' }}> ({texts.quizLiveCorrectAnswerLabel})</strong>
                      )}
                    </li>
                  );
                })}
              </ul>
              {!effectiveOpen && question.correctAnswer && (
                <p>
                  <strong>{texts.quizLiveCorrectAnswerLabel}:</strong> {question.correctAnswer}
                </p>
              )}
              <p style={{ display: 'flex', flexWrap: 'wrap', gap: '0.5rem' }}>
                {question.isOpen && (
                  <button
                    type="button"
                    onClick={() => void handleCloseQuestion()}
                    disabled={busyAction !== null}
                  >
                    {busyAction === 'close'
                      ? texts.quizLiveClosingQuestion
                      : texts.quizLiveCloseQuestionButton}
                  </button>
                )}
                {!question.isOpen && question.order < question.totalQuestions && (
                  <button
                    type="button"
                    onClick={() => void handleNextQuestion()}
                    disabled={busyAction !== null}
                  >
                    {busyAction === 'next'
                      ? texts.quizLiveOpeningNext
                      : texts.quizLiveNextQuestionButton}
                  </button>
                )}
                <button
                  type="button"
                  onClick={() => void handleEndQuiz()}
                  disabled={busyAction !== null}
                >
                  {busyAction === 'end' ? texts.quizLiveEndingQuiz : texts.quizLiveEndQuizButton}
                </button>
              </p>
            </section>
          )}

          {!hasActive && (
            <>
              {!setupOpen && (
                <p>
                  <button
                    type="button"
                    onClick={() => {
                      setSetupOpen(true);
                      setSelection([]);
                      setSelectionError(null);
                    }}
                  >
                    {texts.quizLiveNewQuiz}
                  </button>
                </p>
              )}

              {setupOpen ? (
                <section aria-labelledby="live-setup-heading">
                  <h2 id="live-setup-heading">{texts.quizLiveNewQuiz}</h2>
                  {selectionError && (
                    <p role="alert" style={{ color: '#991b1b', fontWeight: 600 }}>
                      {selectionError}
                    </p>
                  )}
                  <form onSubmit={handleStart} noValidate>
                    <p>{texts.quizLiveSelectionHint}</p>
                    {questions && questions.length === 0 ? (
                      <p>{texts.quizLiveNoQuestionsInBank}</p>
                    ) : (
                      <fieldset
                        style={{
                          border: '1px solid #d1d5db',
                          borderRadius: '0.5rem',
                          padding: '0.75rem',
                          minWidth: 0
                        }}
                      >
                        <legend>{texts.quizLiveSelectionLegend}</legend>
                        {questions?.map((item) => (
                          <label
                            key={item.id}
                            style={{
                              display: 'flex',
                              gap: '0.5rem',
                              alignItems: 'flex-start',
                              padding: '0.35rem 0'
                            }}
                          >
                            <input
                              type="checkbox"
                              checked={selection.includes(item.id)}
                              onChange={() => toggleQuestion(item.id)}
                            />
                            <span style={{ overflowWrap: 'anywhere' }}>
                              {item.text}{' '}
                              <small>
                                ({item.options.length} {texts.quizLiveQuestionMetaSuffix},{' '}
                                {item.durationSeconds} {texts.quizLiveDurationUnit})
                              </small>
                            </span>
                          </label>
                        ))}
                      </fieldset>
                    )}
                    <p>
                      {texts.quizLiveSelectedCount}: <strong>{selection.length}</strong>
                    </p>
                    <p style={{ display: 'flex', flexWrap: 'wrap', gap: '0.5rem' }}>
                      <button type="submit" disabled={starting}>
                        {starting ? texts.quizLiveStarting : texts.quizLiveStartButton}
                      </button>
                      <button type="button" onClick={closeSetup} disabled={starting}>
                        {texts.quizCancel}
                      </button>
                    </p>
                  </form>
                </section>
              ) : trainer?.lastEnded ? (
                <section aria-labelledby="live-summary-heading">
                  <h2 id="live-summary-heading">{texts.quizLiveSummaryHeading}</h2>
                  <p>
                    <strong>{texts.quizLiveSummaryQuestionCount}:</strong>{' '}
                    {trainer.lastEnded.totalQuestions}
                  </p>
                  {trainer.lastEnded.participants.length === 0 ? (
                    <p>{texts.quizLiveNoParticipants}</p>
                  ) : (
                    <div style={{ overflowX: 'auto', maxWidth: '100%' }}>
                      <table style={{ borderCollapse: 'collapse', width: '100%' }}>
                        <thead>
                          <tr>
                            <th style={{ textAlign: 'left' }}>{texts.quizLiveColumnParticipant}</th>
                            <th style={{ textAlign: 'left' }}>{texts.quizLiveColumnCorrect}</th>
                            <th style={{ textAlign: 'left' }}>{texts.quizLiveColumnTotal}</th>
                          </tr>
                        </thead>
                        <tbody>
                          {trainer.lastEnded.participants.map((participant) => (
                            <tr key={participant.userId}>
                              <td style={{ overflowWrap: 'anywhere' }}>{participant.displayName}</td>
                              <td>{participant.correctCount}</td>
                              <td>{participant.totalQuestions}</td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    </div>
                  )}
                </section>
              ) : (
                !loadError && <p>{texts.quizLiveNoActive}</p>
              )}
            </>
          )}
        </>
      )}
    </main>
  );
}
