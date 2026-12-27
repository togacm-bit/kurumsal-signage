import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react';
import { createQuizLiveConnection } from '../../shared/api/quizLiveHub';
import {
  ApiError,
  fetchQuizLiveParticipantCurrent,
  joinQuizLive,
  submitQuizLiveAnswer,
  type QuizLiveParticipantView
} from '../../shared/api/client';
import { texts } from '../../shared/texts';
import { LiveMessage } from '../../shared/ui';
import { formatTemplate, letterAt } from '../../shared/quizFormat';

function messageOf(error: unknown): string {
  return error instanceof ApiError && error.title ? error.title : texts.requestFailed;
}

export function QuizLiveParticipantPage() {
  const [view, setView] = useState<QuizLiveParticipantView | null>(null);
  const [loaded, setLoaded] = useState(false);
  const [forbidden, setForbidden] = useState(false);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [statusMessage, setStatusMessage] = useState<string | null>(null);
  const [answer, setAnswer] = useState<{
    questionId: string;
    selectedOption: number | null;
    error: string | null;
  } | null>(null);
  const [joining, setJoining] = useState(false);
  const [submitting, setSubmitting] = useState(false);

  const reload = useCallback(async () => {
    try {
      const current = await fetchQuizLiveParticipantCurrent();
      setView(current);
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
        const current = await fetchQuizLiveParticipantCurrent();
        if (!cancelled) {
          setView(current);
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
      onPublicStateChanged: () => {
        void reload();
      },
      onParticipantStateChanged: (next) => {
        if (next) {
          setView(next);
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

  const question = view?.currentQuestion ?? null;
  const questionKey = question
    ? `${question.id}:${question.isOpen}:${question.remainingSeconds}`
    : '';
  const currentAnswer =
    answer !== null && question !== null && answer.questionId === question.id ? answer : null;
  const selectedOption = currentAnswer?.selectedOption ?? null;
  const formError = currentAnswer?.error ?? null;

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

  async function handleJoin() {
    setActionError(null);
    setStatusMessage(null);
    setJoining(true);
    try {
      const next = await joinQuizLive();
      setView(next);
      setStatusMessage(texts.quizLiveJoinedStatus);
    } catch (caught) {
      setActionError(messageOf(caught));
    } finally {
      setJoining(false);
    }
  }

  async function handleAnswer(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!question) {
      return;
    }

    if (selectedOption === null) {
      setAnswer({
        questionId: question.id,
        selectedOption: null,
        error: texts.quizLiveSelectOptionRequired
      });
      return;
    }

    setAnswer({ questionId: question.id, selectedOption, error: null });
    setSubmitting(true);
    try {
      const next = await submitQuizLiveAnswer(question.id, selectedOption);
      setView(next);
    } catch (caught) {
      setAnswer({ questionId: question.id, selectedOption, error: messageOf(caught) });
    } finally {
      setSubmitting(false);
    }
  }

  if (forbidden) {
    return (
      <main
        style={{
          fontFamily: 'var(--ks-font-family)',
          maxWidth: '32rem',
          width: '100%',
          margin: '0 auto',
          padding: '1rem',
          boxSizing: 'border-box',
          color: 'var(--ks-color-text-strong)'
        }}
      >
        <h1>{texts.noPermissionTitle}</h1>
        <p>{texts.noPermissionMessage}</p>
      </main>
    );
  }

  const myAnswerIndex = view?.myAnswerOptionIndex ?? null;
  const questionLabel = question
    ? formatTemplate(texts.quizLiveQuestionProgress, {
        order: question.order,
        total: question.totalQuestions
      })
    : null;

  return (
    <main
      style={{
        fontFamily: 'var(--ks-font-family)',
        maxWidth: '32rem',
        width: '100%',
        margin: '0 auto',
        padding: '1rem',
        boxSizing: 'border-box',
        color: 'var(--ks-color-text-strong)',
        overflowWrap: 'anywhere'
      }}
    >
      <h1 style={{ fontSize: '1.5rem' }}>{texts.quizLiveTitle}</h1>
      <p>{texts.quizLiveParticipantSubtitle}</p>

      {!loaded ? (
        <LiveMessage>{texts.loading}</LiveMessage>
      ) : (
        <>
          {loadError && (
            <LiveMessage tone="alert" style={{ color: 'var(--ks-color-feedback-error)', fontWeight: 'var(--ks-font-weight-semibold)' }}>
              {loadError}
            </LiveMessage>
          )}
          {actionError && (
            <LiveMessage tone="alert" style={{ color: 'var(--ks-color-feedback-error)', fontWeight: 'var(--ks-font-weight-semibold)' }}>
              {actionError}
            </LiveMessage>
          )}
          {statusMessage && (
            <LiveMessage style={{ color: 'var(--ks-color-feedback-success)', fontWeight: 'var(--ks-font-weight-semibold)' }}>
              {statusMessage}
            </LiveMessage>
          )}

          {view?.activeSessionId ? (
            <section aria-labelledby="participant-live-heading">
              <h2 id="participant-live-heading" style={{ fontSize: '1.25rem' }}>
                {texts.quizLiveActiveHeading}
              </h2>
              {!view.hasJoined ? (
                <button
                  type="button"
                  onClick={() => void handleJoin()}
                  disabled={joining}
                  style={{ minHeight: '2.75rem', width: '100%', fontSize: '1rem' }}
                >
                  {joining ? texts.quizLiveJoining : texts.quizLiveJoinButton}
                </button>
              ) : !question ? (
                <LiveMessage style={{ fontWeight: 'var(--ks-font-weight-semibold)' }}>
                  {texts.quizLiveWaitingQuestion}
                </LiveMessage>
              ) : (
                <>
                  <p>
                    <strong>{questionLabel}</strong> —{' '}
                    {effectiveOpen
                      ? texts.quizLiveQuestionStatusOpen
                      : question.isOpen && remaining === 0
                        ? texts.quizLiveTimeUp
                        : texts.quizLiveQuestionStatusClosed}
                  </p>
                  <h3 style={{ fontSize: '1.2rem', overflowWrap: 'anywhere' }}>{question.text}</h3>
                  {question.isOpen && (
                    <p>
                      <strong>{texts.quizLiveRemainingLabel}:</strong> {remaining}{' '}
                      {texts.quizLiveDurationUnit}
                    </p>
                  )}

                  {effectiveOpen && myAnswerIndex === null ? (
                    <form onSubmit={handleAnswer} noValidate>
                      {formError && (
                        <LiveMessage tone="alert" style={{ color: 'var(--ks-color-feedback-error)', fontWeight: 'var(--ks-font-weight-semibold)' }}>
                          {formError}
                        </LiveMessage>
                      )}
                      <fieldset
                        style={{
                          border: '1px solid var(--ks-color-border-control)',
                          borderRadius: '0.5rem',
                          padding: '0.75rem',
                          minWidth: 0
                        }}
                      >
                        <legend>{texts.quizLiveAnswerLegend}</legend>
                        {question.options.map((option, index) => {
                          const letter = letterAt(index);
                          return (
                            <label
                              key={letter}
                              htmlFor={`quiz-live-option-${index}`}
                              style={{
                                display: 'flex',
                                gap: '0.5rem',
                                alignItems: 'flex-start',
                                padding: '0.5rem 0',
                                minHeight: '2.75rem',
                                boxSizing: 'border-box'
                              }}
                            >
                              <input
                                id={`quiz-live-option-${index}`}
                                type="radio"
                                name="quiz-live-answer"
                                value={index}
                                checked={selectedOption === index}
                                onChange={() =>
                                  setAnswer({
                                    questionId: question.id,
                                    selectedOption: index,
                                    error: null
                                  })
                                }
                              />
                              <span style={{ overflowWrap: 'anywhere' }}>
                                <strong>{letter})</strong> {option}
                              </span>
                            </label>
                          );
                        })}
                      </fieldset>
                      <p>
                        <button
                          type="submit"
                          disabled={submitting}
                          style={{ minHeight: '2.75rem', width: '100%', fontSize: '1rem' }}
                        >
                          {submitting ? texts.quizLiveSubmitting : texts.quizLiveSubmitAnswer}
                        </button>
                      </p>
                    </form>
                  ) : effectiveOpen && myAnswerIndex !== null ? (
                    <div>
                      <LiveMessage style={{ fontWeight: 'var(--ks-font-weight-semibold)', color: 'var(--ks-color-feedback-success)' }}>
                        {texts.quizLiveAnswerReceived}
                      </LiveMessage>
                      <p>
                        <strong>{texts.quizLiveYourAnswerLabel}:</strong>{' '}
                        {letterAt(myAnswerIndex)}) {question.options[myAnswerIndex]}
                      </p>
                      <p>{texts.quizLiveAnswerWaiting}</p>
                    </div>
                  ) : (
                    <div>
                      {question.isOpen && remaining === 0 && !question.correctAnswer && (
                        <LiveMessage style={{ fontWeight: 'var(--ks-font-weight-semibold)' }}>
                          {texts.quizLiveTimeUp}
                        </LiveMessage>
                      )}
                      <ol style={{ listStyle: 'none', padding: 0, margin: '0.5rem 0' }}>
                        {question.options.map((option, index) => {
                          const letter = letterAt(index);
                          const isCorrect = question.correctAnswer === letter;
                          return (
                            <li
                              key={letter}
                              style={{
                                marginBottom: '0.5rem',
                                padding: '0.5rem',
                                border: isCorrect ? '2px solid var(--ks-color-feedback-success)' : '1px solid var(--ks-color-border-control)',
                                borderRadius: '0.5rem',
                                overflowWrap: 'anywhere'
                              }}
                            >
                              <strong>{letter})</strong> {option}
                              {isCorrect && (
                                <strong style={{ color: 'var(--ks-color-feedback-success)' }}>
                                  {' '}
                                  ({texts.quizLiveCorrectAnswerLabel})
                                </strong>
                              )}
                            </li>
                          );
                        })}
                      </ol>
                      {question.correctAnswer && (
                        <p>
                          <strong>{texts.quizLiveCorrectAnswerLabel}:</strong>{' '}
                          {question.correctAnswer}
                        </p>
                      )}
                      <p>
                        <strong>{texts.quizLiveYourAnswerLabel}:</strong>{' '}
                        {myAnswerIndex !== null
                          ? `${letterAt(myAnswerIndex)}) ${question.options[myAnswerIndex] ?? ''}`
                          : texts.quizLiveNoAnswer}
                        {myAnswerIndex !== null && view.myAnswerCorrect !== null && (
                          <strong
                            style={{
                              marginLeft: '0.5rem',
                              color: view.myAnswerCorrect
                                ? 'var(--ks-color-feedback-success)'
                                : 'var(--ks-color-feedback-error)'
                            }}
                          >
                            ({view.myAnswerCorrect
                              ? texts.quizLiveAnswerCorrect
                              : texts.quizLiveAnswerWrong})
                          </strong>
                        )}
                      </p>
                    </div>
                  )}
                </>
              )}
            </section>
          ) : view?.lastFinished ? (
            <section aria-labelledby="participant-result-heading">
              <h2 id="participant-result-heading" style={{ fontSize: '1.25rem' }}>
                {texts.quizLiveResultHeading}
              </h2>
              <LiveMessage style={{ fontWeight: 'var(--ks-font-weight-semibold)' }}>
                {texts.quizLiveResultLabel}: {view.lastFinished.correctCount} /{' '}
                {view.lastFinished.totalQuestions}
              </LiveMessage>
            </section>
          ) : (
            !loadError && <p>{texts.quizLiveNoActive}</p>
          )}
        </>
      )}
    </main>
  );
}
