import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import {
  ApiError,
  fetchTrainingReportSessions,
  type TrainingReportSessionListItem
} from '../../shared/api/client';
import { LiveMessage, Notice, PageHeader } from '../../shared/ui';
import { texts } from '../../shared/texts';
import { formatDuration, formatIstanbulDateTime } from './trainingReportFormat';

function messageOf(error: unknown): string {
  return error instanceof ApiError && error.title ? error.title : texts.requestFailed;
}

export function TrainingReportsPage() {
  const [sessions, setSessions] = useState<TrainingReportSessionListItem[] | null>(null);
  const [forbidden, setForbidden] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;

    void (async () => {
      try {
        const result = await fetchTrainingReportSessions();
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
      <PageHeader title={texts.trainingReportsTitle} description={texts.trainingReportsSubtitle} />

      {error ? (
        <Notice variant="error">{error}</Notice>
      ) : sessions === null ? (
        <LiveMessage>{texts.loading}</LiveMessage>
      ) : sessions.length === 0 ? (
        <div className="ks-empty-state">
          <LiveMessage>{texts.trainingReportEmpty}</LiveMessage>
        </div>
      ) : (
        <section className="ks-panel" aria-labelledby="training-report-list-heading">
          <h2 id="training-report-list-heading" className="ks-board-section__title">
            {texts.trainingReportListHeading}
          </h2>
          <table className="ks-schedule">
            <caption className="ks-visually-hidden">{texts.trainingReportListHeading}</caption>
            <thead>
              <tr>
                <th scope="col">{texts.trainingReportColumnTitle}</th>
                <th scope="col">{texts.trainingReportColumnStartedAt}</th>
                <th scope="col">{texts.trainingReportColumnEndedAt}</th>
                <th scope="col">{texts.trainingReportColumnParticipantCount}</th>
                <th scope="col">{texts.trainingReportColumnTotalDuration}</th>
                <th scope="col">{texts.trainingReportOpenDetail}</th>
              </tr>
            </thead>
            <tbody>
              {sessions.map((session) => (
                <tr key={session.sessionId}>
                  <td data-label={texts.trainingReportColumnTitle}>{session.title}</td>
                  <td data-label={texts.trainingReportColumnStartedAt}>
                    {formatIstanbulDateTime(session.startedAtUtc)}
                  </td>
                  <td data-label={texts.trainingReportColumnEndedAt}>
                    {formatIstanbulDateTime(session.endedAtUtc)}
                  </td>
                  <td data-label={texts.trainingReportColumnParticipantCount}>
                    {session.participantCount}
                  </td>
                  <td data-label={texts.trainingReportColumnTotalDuration}>
                    {formatDuration(session.totalDurationSeconds)}
                  </td>
                  <td data-label={texts.trainingReportOpenDetail}>
                    <Link to={`/training/reports/${session.sessionId}`}>
                      {texts.trainingReportOpenDetail}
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
