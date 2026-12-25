import { useCallback, useEffect, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import {
  ApiError,
  downloadQuizReportExport,
  fetchQuizReportSession,
  type QuizReportDetail
} from '../../shared/api/client';
import { Button, Notice, PageHeader } from '../../shared/ui';
import { texts } from '../../shared/texts';
import {
  fallbackExportFileName,
  formatAverage,
  formatIstanbulDateTime
} from './quizReportFormat';

const LETTERS = ['A', 'B', 'C', 'D', 'E', 'F'];

function letterAt(index: number): string {
  return LETTERS[index] ?? '?';
}

function messageOf(error: unknown): string {
  return error instanceof ApiError && error.title ? error.title : texts.requestFailed;
}

function formatQuestionHeading(template: string, order: number, text: string): string {
  return template.replace('{order}', String(order)).replace('{text}', text);
}

export function QuizReportDetailPage() {
  const { sessionId } = useParams<{ sessionId: string }>();
  const [detail, setDetail] = useState<QuizReportDetail | null>(null);
  const [forbidden, setForbidden] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [exporting, setExporting] = useState(false);
  const [exportError, setExportError] = useState<string | null>(null);

  const load = useCallback(async () => {
    if (!sessionId) {
      setError(texts.quizReportNotFound);
      return;
    }

    try {
      const result = await fetchQuizReportSession(sessionId);
      setDetail(result);
      setError(null);
    } catch (caught) {
      if (caught instanceof ApiError && caught.status === 403) {
        setForbidden(true);
        return;
      }

      setError(messageOf(caught));
    }
  }, [sessionId]);

  useEffect(() => {
    void load();
  }, [load]);

  async function handleExport() {
    if (!sessionId || !detail) {
      return;
    }

    setExportError(null);
    setExporting(true);
    try {
      const { blob, fileName } = await downloadQuizReportExport(
        sessionId,
        fallbackExportFileName(detail.startedAtUtc)
      );
      const url = URL.createObjectURL(blob);
      const link = document.createElement('a');
      link.href = url;
      link.download = fileName;
      document.body.appendChild(link);
      link.click();
      link.remove();
      URL.revokeObjectURL(url);
    } catch (caught) {
      setExportError(
        caught instanceof ApiError && caught.title ? caught.title : texts.quizReportExportError
      );
    } finally {
      setExporting(false);
    }
  }

  if (forbidden) {
    return (
      <main className="ks-board-page">
        <PageHeader title={texts.noPermissionTitle} description={texts.noPermissionMessage} />
      </main>
    );
  }

  return (
    <main className="ks-board-page">
      <p>
        <Link to="/quiz/reports">{texts.quizReportBackLink}</Link>
      </p>
      <PageHeader title={texts.quizReportDetailTitle} />

      {error ? (
        <Notice variant="error">{error}</Notice>
      ) : detail === null ? (
        <p role="status">{texts.loading}</p>
      ) : (
        <>
          <section className="ks-panel" aria-labelledby="quiz-report-summary-heading">
            <h2 id="quiz-report-summary-heading" className="ks-board-section__title">
              {texts.quizReportSummaryHeading}
            </h2>
            <dl className="ks-summary-grid">
              <div>
                <dt>{texts.quizReportColumnStartedAt}</dt>
                <dd>{formatIstanbulDateTime(detail.startedAtUtc)}</dd>
              </div>
              <div>
                <dt>{texts.quizReportColumnEndedAt}</dt>
                <dd>{formatIstanbulDateTime(detail.endedAtUtc)}</dd>
              </div>
              <div>
                <dt>{texts.quizReportColumnQuestionCount}</dt>
                <dd>{detail.questionCount}</dd>
              </div>
              <div>
                <dt>{texts.quizReportColumnParticipantCount}</dt>
                <dd>{detail.participantCount}</dd>
              </div>
              <div>
                <dt>{texts.quizReportColumnAverageCorrect}</dt>
                <dd>{formatAverage(detail.averageCorrect)}</dd>
              </div>
            </dl>
            <div className="ks-form-actions">
              <Button
                type="button"
                variant="primary"
                onClick={() => void handleExport()}
                disabled={exporting}
              >
                {exporting ? texts.quizReportExporting : texts.quizReportExportButton}
              </Button>
            </div>
            {exporting && <p role="status">{texts.quizReportExporting}</p>}
            {exportError && <Notice variant="error">{exportError}</Notice>}
          </section>

          <section className="ks-panel" aria-labelledby="quiz-report-participants-heading">
            <h2 id="quiz-report-participants-heading" className="ks-board-section__title">
              {texts.quizReportParticipantsHeading}
            </h2>
            {detail.participants.length === 0 ? (
              <div className="ks-empty-state">
                <p>{texts.quizReportNoParticipants}</p>
              </div>
            ) : (
              <table className="ks-schedule">
                <caption className="ks-visually-hidden">
                  {texts.quizReportParticipantsHeading}
                </caption>
                <thead>
                  <tr>
                    <th scope="col">{texts.quizReportColumnName}</th>
                    <th scope="col">{texts.quizReportColumnCorrect}</th>
                    <th scope="col">{texts.quizReportColumnTotal}</th>
                    <th scope="col">{texts.quizReportColumnJoinedAt}</th>
                  </tr>
                </thead>
                <tbody>
                  {detail.participants.map((participant) => (
                    <tr key={participant.userId}>
                      <td data-label={texts.quizReportColumnName}>{participant.displayName}</td>
                      <td data-label={texts.quizReportColumnCorrect}>{participant.correctCount}</td>
                      <td data-label={texts.quizReportColumnTotal}>{participant.totalQuestions}</td>
                      <td data-label={texts.quizReportColumnJoinedAt}>
                        {formatIstanbulDateTime(participant.joinedAtUtc)}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </section>

          <section aria-labelledby="quiz-report-questions-heading">
            <h2 id="quiz-report-questions-heading" className="ks-board-section__title">
              {texts.quizReportQuestionsHeading}
            </h2>
            {detail.questions.map((question) => {
              const heading = formatQuestionHeading(
                texts.quizReportQuestionHeading,
                question.order,
                question.text
              );

              return (
                <article key={question.questionId} className="ks-panel ks-report-question">
                  <h3>{heading}</h3>
                  <p>
                    {texts.quizReportCorrectAnswerLabel}:{' '}
                    <strong>{question.correctAnswer}</strong>
                    {' — '}
                    {texts.quizReportCorrectAnswerCountLabel}:{' '}
                    <strong>{question.correctAnswerCount}</strong>
                  </p>
                  <table className="ks-schedule">
                    <caption className="ks-visually-hidden">{heading}</caption>
                    <thead>
                      <tr>
                        <th scope="col">{texts.quizReportColumnOption}</th>
                        <th scope="col">{texts.quizReportColumnOptionText}</th>
                        <th scope="col">{texts.quizReportColumnAnswerCount}</th>
                      </tr>
                    </thead>
                    <tbody>
                      {question.options.map((option) => (
                        <tr key={option.optionIndex}>
                          <td data-label={texts.quizReportColumnOption}>
                            {letterAt(option.optionIndex)}
                          </td>
                          <td data-label={texts.quizReportColumnOptionText}>{option.text}</td>
                          <td data-label={texts.quizReportColumnAnswerCount}>
                            {option.answerCount}
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </article>
              );
            })}
          </section>
        </>
      )}
    </main>
  );
}
