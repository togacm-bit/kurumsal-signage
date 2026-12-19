import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import {
  ApiError,
  fetchQuizReportSessions,
  type QuizReportSessionListItem
} from '../../shared/api/client';
import { texts } from '../../shared/texts';
import { formatAverage, formatIstanbulDateTime } from './quizReportFormat';

function messageOf(error: unknown): string {
  return error instanceof ApiError && error.title ? error.title : texts.requestFailed;
}

export function QuizReportsPage() {
  const [sessions, setSessions] = useState<QuizReportSessionListItem[] | null>(null);
  const [forbidden, setForbidden] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;

    void (async () => {
      try {
        const result = await fetchQuizReportSessions();
        if (!cancelled) {
          setSessions(result.sessions);
        }
      } catch (caught) {
        if (cancelled) {
          return;
        }

        if (caught instanceof ApiError && caught.status === 403) {
          setForbidden(true);
          return;
        }

        setError(messageOf(caught));
      }
    })();

    return () => {
      cancelled = true;
    };
  }, []);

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
      <h1>{texts.quizReportsTitle}</h1>
      <p>{texts.quizReportsSubtitle}</p>

      {error ? (
        <p role="alert" style={{ color: '#991b1b', fontWeight: 600 }}>
          {error}
        </p>
      ) : sessions === null ? (
        <p role="status">{texts.loading}</p>
      ) : sessions.length === 0 ? (
        <p role="status">{texts.quizReportEmpty}</p>
      ) : (
        <section aria-labelledby="quiz-report-list-heading">
          <h2 id="quiz-report-list-heading">{texts.quizReportListHeading}</h2>
          <div style={{ overflowX: 'auto', maxWidth: '100%' }}>
            <table
              aria-label={texts.quizReportListHeading}
              style={{ borderCollapse: 'collapse', width: '100%', minWidth: '36rem' }}
            >
              <thead>
                <tr>
                  <th scope="col" style={cellStyle}>
                    {texts.quizReportColumnStartedAt}
                  </th>
                  <th scope="col" style={cellStyle}>
                    {texts.quizReportColumnEndedAt}
                  </th>
                  <th scope="col" style={cellStyle}>
                    {texts.quizReportColumnQuestionCount}
                  </th>
                  <th scope="col" style={cellStyle}>
                    {texts.quizReportColumnParticipantCount}
                  </th>
                  <th scope="col" style={cellStyle}>
                    {texts.quizReportColumnAverageCorrect}
                  </th>
                  <th scope="col" style={cellStyle}>
                    <span style={{ position: 'absolute', left: '-9999px' }}>
                      {texts.quizReportOpenDetail}
                    </span>
                  </th>
                </tr>
              </thead>
              <tbody>
                {sessions.map((session) => (
                  <tr key={session.sessionId}>
                    <td style={cellStyle}>{formatIstanbulDateTime(session.startedAtUtc)}</td>
                    <td style={cellStyle}>{formatIstanbulDateTime(session.endedAtUtc)}</td>
                    <td style={cellStyle}>{session.questionCount}</td>
                    <td style={cellStyle}>{session.participantCount}</td>
                    <td style={cellStyle}>{formatAverage(session.averageCorrect)}</td>
                    <td style={cellStyle}>
                      <Link to={`/quiz/reports/${session.sessionId}`}>
                        {texts.quizReportOpenDetail}
                      </Link>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </section>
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
