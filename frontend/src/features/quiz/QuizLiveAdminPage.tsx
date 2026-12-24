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
import { Button, Notice, PageHeader } from '../../shared/ui';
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
      <main className="ks-board-page">
        <PageHeader title={texts.noPermissionTitle} description={texts.noPermissionMessage} />
      </main>
    );
  }

  const hasActive = trainer?.activeSessionId != null;

  return (
    <main className="ks-board-page">
      <PageHeader title={texts.quizLiveTitle} description={texts.quizLiveAdminSubtitle} />

      {!loaded ? (
        <p role="status">{texts.loading}</p>
      ) : (
        <>
          {loadError && <Notice variant="error">{loadError}</Notice>}
          {statusMessage && <Notice variant="success">{statusMessage}</Notice>}
          {actionError && <Notice variant="error">{actionError}</Notice>}

          {hasActive && question && activeQuestion && (
            <section className="ks-panel" aria-labelledby="live-active-heading">
              <h2 id="live-active-heading" className="ks-board-section__title">
                {texts.quizLiveActiveHeading}
              </h2>
              <p>
                {formatSelectionCount(texts.quizLiveQuestionProgress, {
                  order: question.order,
                  total: question.totalQuestions
                })}{' '}
                — {effectiveOpen ? texts.quizLiveQuestionStatusOpen : texts.quizLiveQuestionStatusClosed}
              </p>
              <h3 className="ks-schedule__title">{question.text}</h3>
              <div className="ks-meta-row">
                <p>
                  <strong>{texts.quizLiveRemainingLabel}:</strong> {remaining}{' '}
                  {texts.quizLiveDurationUnit}
                </p>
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
              <ul className="ks-answer-list">
                {question.options.map((option, index) => {
                  const letter = letterAt(index);
                  const count = activeQuestion.distribution.optionCounts[index] ?? 0;
                  const isCorrect = !effectiveOpen && question.correctAnswer === letter;
                  return (
                    <li
                      key={letter}
                      className="ks-answer-row"
                      data-correct={isCorrect ? 'true' : undefined}
                    >
                      <strong>{letter})</strong> {option} — {count}
                      {isCorrect && (
                        <strong> ({texts.quizLiveCorrectAnswerLabel})</strong>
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
              <div className="ks-form-actions">
                {question.isOpen && (
                  <Button
                    type="button"
                    variant="primary"
                    onClick={() => void handleCloseQuestion()}
                    disabled={busyAction !== null}
                  >
                    {busyAction === 'close'
                      ? texts.quizLiveClosingQuestion
                      : texts.quizLiveCloseQuestionButton}
                  </Button>
                )}
                {!question.isOpen && question.order < question.totalQuestions && (
                  <Button
                    type="button"
                    variant="primary"
                    onClick={() => void handleNextQuestion()}
                    disabled={busyAction !== null}
                  >
                    {busyAction === 'next'
                      ? texts.quizLiveOpeningNext
                      : texts.quizLiveNextQuestionButton}
                  </Button>
                )}
                <Button
                  type="button"
                  variant="danger"
                  onClick={() => void handleEndQuiz()}
                  disabled={busyAction !== null}
                >
                  {busyAction === 'end' ? texts.quizLiveEndingQuiz : texts.quizLiveEndQuizButton}
                </Button>
              </div>
            </section>
          )}

          {!hasActive && (
            <>
              {!setupOpen && (
                <div className="ks-form-actions">
                  <Button
                    type="button"
                    variant="primary"
                    onClick={() => {
                      setSetupOpen(true);
                      setSelection([]);
                      setSelectionError(null);
                    }}
                  >
                    {texts.quizLiveNewQuiz}
                  </Button>
                </div>
              )}

              {setupOpen ? (
                <section className="ks-panel" aria-labelledby="live-setup-heading">
                  <h2 id="live-setup-heading" className="ks-board-section__title">
                    {texts.quizLiveNewQuiz}
                  </h2>
                  {selectionError && <Notice variant="error">{selectionError}</Notice>}
                  <form onSubmit={handleStart} noValidate>
                    <p>{texts.quizLiveSelectionHint}</p>
                    {questions && questions.length === 0 ? (
                      <div className="ks-empty-state">
                        <p>{texts.quizLiveNoQuestionsInBank}</p>
                      </div>
                    ) : (
                      <fieldset className="ks-fieldset">
                        <legend className="ks-board-section__title">
                          {texts.quizLiveSelectionLegend}
                        </legend>
                        <div className="ks-checkbox-list">
                          {questions?.map((item) => (
                            <label key={item.id} className="ks-checkbox-row">
                              <input
                                type="checkbox"
                                checked={selection.includes(item.id)}
                                onChange={() => toggleQuestion(item.id)}
                              />
                              <span>
                                {item.text}{' '}
                                <small>
                                  ({item.options.length} {texts.quizLiveQuestionMetaSuffix},{' '}
                                  {item.durationSeconds} {texts.quizLiveDurationUnit})
                                </small>
                              </span>
                            </label>
                          ))}
                        </div>
                      </fieldset>
                    )}
                    <p>
                      {texts.quizLiveSelectedCount}: <strong>{selection.length}</strong>
                    </p>
                    <div className="ks-form-actions">
                      <Button type="submit" variant="primary" disabled={starting}>
                        {starting ? texts.quizLiveStarting : texts.quizLiveStartButton}
                      </Button>
                      <Button
                        type="button"
                        variant="secondary"
                        onClick={closeSetup}
                        disabled={starting}
                      >
                        {texts.quizCancel}
                      </Button>
                    </div>
                  </form>
                </section>
              ) : trainer?.lastEnded ? (
                <section className="ks-panel" aria-labelledby="live-summary-heading">
                  <h2 id="live-summary-heading" className="ks-board-section__title">
                    {texts.quizLiveSummaryHeading}
                  </h2>
                  <p>
                    <strong>{texts.quizLiveSummaryQuestionCount}:</strong>{' '}
                    {trainer.lastEnded.totalQuestions}
                  </p>
                  {trainer.lastEnded.participants.length === 0 ? (
                    <div className="ks-empty-state">
                      <p>{texts.quizLiveNoParticipants}</p>
                    </div>
                  ) : (
                    <table className="ks-schedule">
                      <caption>{texts.quizLiveSummaryTableCaption}</caption>
                      <thead>
                        <tr>
                          <th scope="col">{texts.quizLiveColumnParticipant}</th>
                          <th scope="col">{texts.quizLiveColumnCorrect}</th>
                          <th scope="col">{texts.quizLiveColumnTotal}</th>
                        </tr>
                      </thead>
                      <tbody>
                        {trainer.lastEnded.participants.map((participant) => (
                          <tr key={participant.userId}>
                            <td data-label={texts.quizLiveColumnParticipant}>
                              <span className="ks-alert-card__message">
                                {participant.displayName}
                              </span>
                            </td>
                            <td data-label={texts.quizLiveColumnCorrect}>
                              {participant.correctCount}
                            </td>
                            <td data-label={texts.quizLiveColumnTotal}>
                              {participant.totalQuestions}
                            </td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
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
