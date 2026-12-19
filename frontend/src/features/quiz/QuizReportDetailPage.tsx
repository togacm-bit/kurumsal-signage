import { useCallback, useEffect, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import {
  ApiError,
  downloadQuizReportExport,
  fetchQuizReportSession,
  type QuizReportDetail
} from '../../shared/api/client';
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
      <main style={pageStyle}>
        <h1>{texts.noPermissionTitle}</h1>
        <p>{texts.noPermissionMessage}</p>
      </main>
    );
  }

  return (
    <main style={pageStyle}>
      <p>
        <Link to="/quiz/reports">{texts.quizReportBackLink}</Link>
      </p>
      <h1>{texts.quizReportDetailTitle}</h1>

      {error ? (
        <p role="alert" style={{ color: '#991b1b', fontWeight: 600 }}>
          {error}
        </p>
      ) : detail === null ? (
        <p role="status">{texts.loading}</p>
      ) : (
        <>
          <section aria-labelledby="quiz-report-summary-heading">
            <h2 id="quiz-report-summary-heading">{texts.quizReportSummaryHeading}</h2>
            <dl
              style={{
                display: 'grid',
                gridTemplateColumns: 'repeat(auto-fit, minmax(12rem, 1fr))',
                gap: '0.5rem 1.5rem'
              }}
            >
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
            <button type="button" onClick={() => void handleExport()} disabled={exporting}>
              {exporting ? texts.quizReportExporting : texts.quizReportExportButton}
            </button>
            {exporting && <p role="status">{texts.quizReportExporting}</p>}
            {exportError && (
              <p role="alert" style={{ color: '#991b1b', fontWeight: 600 }}>
                {exportError}
              </p>
            )}
          </section>

          <section aria-labelledby="quiz-report-participants-heading">
            <h2 id="quiz-report-participants-heading">{texts.quizReportParticipantsHeading}</h2>
            {detail.participants.length === 0 ? (
              <p>{texts.quizReportNoParticipants}</p>
            ) : (
              <div style={{ overflowX: 'auto', maxWidth: '100%' }}>
                <table
                  aria-label={texts.quizReportParticipantsHeading}
                  style={{ borderCollapse: 'collapse', width: '100%', minWidth: '30rem' }}
                >
                  <thead>
                    <tr>
                      <th scope="col" style={cellStyle}>
                        {texts.quizReportColumnName}
                      </th>
                      <th scope="col" style={cellStyle}>
                        {texts.quizReportColumnCorrect}
                      </th>
                      <th scope="col" style={cellStyle}>
                        {texts.quizReportColumnTotal}
                      </th>
                      <th scope="col" style={cellStyle}>
                        {texts.quizReportColumnJoinedAt}
                      </th>
                    </tr>
                  </thead>
                  <tbody>
                    {detail.participants.map((participant) => (
                      <tr key={participant.userId}>
                        <td style={cellStyle}>{participant.displayName}</td>
                        <td style={cellStyle}>{participant.correctCount}</td>
                        <td style={cellStyle}>{participant.totalQuestions}</td>
                        <td style={cellStyle}>{formatIstanbulDateTime(participant.joinedAtUtc)}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </section>

          <section aria-labelledby="quiz-report-questions-heading">
            <h2 id="quiz-report-questions-heading">{texts.quizReportQuestionsHeading}</h2>
            {detail.questions.map((question) => (
              <article key={question.questionId} style={{ marginBottom: '1.5rem' }}>
                <h3 style={{ overflowWrap: 'anywhere' }}>
                  {formatQuestionHeading(
                    texts.quizReportQuestionHeading,
                    question.order,
                    question.text
                  )}
                </h3>
                <p>
                  {texts.quizReportCorrectAnswerLabel}: <strong>{question.correctAnswer}</strong>
                  {' — '}
                  {texts.quizReportCorrectAnswerCountLabel}:{' '}
                  <strong>{question.correctAnswerCount}</strong>
                </p>
                <div style={{ overflowX: 'auto', maxWidth: '100%' }}>
                  <table
                    aria-label={formatQuestionHeading(
                      texts.quizReportQuestionHeading,
                      question.order,
                      question.text
                    )}
                    style={{ borderCollapse: 'collapse', width: '100%', minWidth: '24rem' }}
                  >
                    <thead>
                      <tr>
                        <th scope="col" style={cellStyle}>
                          {texts.quizReportColumnOption}
                        </th>
                        <th scope="col" style={cellStyle}>
                          {texts.quizReportColumnOptionText}
                        </th>
                        <th scope="col" style={cellStyle}>
                          {texts.quizReportColumnAnswerCount}
                        </th>
                      </tr>
                    </thead>
                    <tbody>
                      {question.options.map((option) => (
                        <tr key={option.optionIndex}>
                          <td style={cellStyle}>{letterAt(option.optionIndex)}</td>
                          <td style={cellStyle}>{option.text}</td>
                          <td style={cellStyle}>{option.answerCount}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              </article>
            ))}
          </section>
        </>
      )}
    </main>
  );
}

const pageStyle = {
  fontFamily: 'system-ui, sans-serif',
  maxWidth: '60rem',
  margin: '3rem auto',
  padding: '0 1rem',
  color: '#111827',
  boxSizing: 'border-box' as const,
  overflowWrap: 'anywhere' as const
};

const cellStyle = {
  borderBottom: '1px solid #d1d5db',
  padding: '0.5rem',
  textAlign: 'left' as const,
  verticalAlign: 'top' as const
};
