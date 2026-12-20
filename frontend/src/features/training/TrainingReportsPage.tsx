import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import {
  ApiError,
  fetchTrainingReportSessions,
  type TrainingReportSessionListItem
} from '../../shared/api/client';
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
      <main style={pageStyle}>
        <h1>{texts.noPermissionTitle}</h1>
        <p>{texts.noPermissionMessage}</p>
      </main>
    );
  }

  return (
    <main style={pageStyle}>
      <h1>{texts.trainingReportsTitle}</h1>
      <p>{texts.trainingReportsSubtitle}</p>

      {error ? (
        <p role="alert" style={{ color: '#991b1b', fontWeight: 600 }}>
          {error}
        </p>
      ) : sessions === null ? (
        <p role="status">{texts.loading}</p>
      ) : sessions.length === 0 ? (
        <p role="status">{texts.trainingReportEmpty}</p>
      ) : (
        <section aria-labelledby="training-report-list-heading">
          <h2 id="training-report-list-heading">{texts.trainingReportListHeading}</h2>
          <div style={{ overflowX: 'auto', maxWidth: '100%' }}>
            <table
              aria-label={texts.trainingReportListHeading}
              style={{ borderCollapse: 'collapse', width: '100%', minWidth: '40rem' }}
            >
              <thead>
                <tr>
                  <th scope="col" style={cellStyle}>
                    {texts.trainingReportColumnTitle}
                  </th>
                  <th scope="col" style={cellStyle}>
                    {texts.trainingReportColumnStartedAt}
                  </th>
                  <th scope="col" style={cellStyle}>
                    {texts.trainingReportColumnEndedAt}
                  </th>
                  <th scope="col" style={cellStyle}>
                    {texts.trainingReportColumnParticipantCount}
                  </th>
                  <th scope="col" style={cellStyle}>
                    {texts.trainingReportColumnTotalDuration}
                  </th>
                  <th scope="col" style={cellStyle}>
                    <span style={{ position: 'absolute', left: '-9999px' }}>
                      {texts.trainingReportOpenDetail}
                    </span>
                  </th>
                </tr>
              </thead>
              <tbody>
                {sessions.map((session) => (
                  <tr key={session.sessionId}>
                    <td style={cellStyle}>{session.title}</td>
                    <td style={cellStyle}>{formatIstanbulDateTime(session.startedAtUtc)}</td>
                    <td style={cellStyle}>{formatIstanbulDateTime(session.endedAtUtc)}</td>
                    <td style={cellStyle}>{session.participantCount}</td>
                    <td style={cellStyle}>{formatDuration(session.totalDurationSeconds)}</td>
                    <td style={cellStyle}>
                      <Link to={`/training/reports/${session.sessionId}`}>
                        {texts.trainingReportOpenDetail}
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
