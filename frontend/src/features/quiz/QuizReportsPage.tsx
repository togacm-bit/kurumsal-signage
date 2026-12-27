import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import {
  ApiError,
  fetchQuizReportSessions,
  type QuizReportSessionListItem
} from '../../shared/api/client';
import { LiveMessage, Notice, PageHeader } from '../../shared/ui';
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
      <main className="ks-board-page">
        <PageHeader title={texts.noPermissionTitle} description={texts.noPermissionMessage} />
      </main>
    );
  }

  return (
    <main className="ks-board-page">
      <PageHeader title={texts.quizReportsTitle} description={texts.quizReportsSubtitle} />

      {error ? (
        <Notice variant="error">{error}</Notice>
      ) : sessions === null ? (
        <LiveMessage>{texts.loading}</LiveMessage>
      ) : sessions.length === 0 ? (
        <div className="ks-empty-state">
          <LiveMessage>{texts.quizReportEmpty}</LiveMessage>
        </div>
      ) : (
        <section className="ks-panel" aria-labelledby="quiz-report-list-heading">
          <h2 id="quiz-report-list-heading" className="ks-board-section__title">
            {texts.quizReportListHeading}
          </h2>
          <table className="ks-schedule">
            <caption className="ks-visually-hidden">{texts.quizReportListHeading}</caption>
            <thead>
              <tr>
                <th scope="col">{texts.quizReportColumnStartedAt}</th>
                <th scope="col">{texts.quizReportColumnEndedAt}</th>
                <th scope="col">{texts.quizReportColumnQuestionCount}</th>
                <th scope="col">{texts.quizReportColumnParticipantCount}</th>
                <th scope="col">{texts.quizReportColumnAverageCorrect}</th>
                <th scope="col">{texts.quizReportOpenDetail}</th>
              </tr>
            </thead>
            <tbody>
              {sessions.map((session) => (
                <tr key={session.sessionId}>
                  <td data-label={texts.quizReportColumnStartedAt}>
                    {formatIstanbulDateTime(session.startedAtUtc)}
                  </td>
                  <td data-label={texts.quizReportColumnEndedAt}>
                    {formatIstanbulDateTime(session.endedAtUtc)}
                  </td>
                  <td data-label={texts.quizReportColumnQuestionCount}>
                    {session.questionCount}
                  </td>
                  <td data-label={texts.quizReportColumnParticipantCount}>
                    {session.participantCount}
                  </td>
                  <td data-label={texts.quizReportColumnAverageCorrect}>
                    {formatAverage(session.averageCorrect)}
                  </td>
                  <td data-label={texts.quizReportOpenDetail}>
                    <Link to={`/quiz/reports/${session.sessionId}`}>
                      {texts.quizReportOpenDetail}
                    </Link>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </section>
      )}
    </main>
  );
}
