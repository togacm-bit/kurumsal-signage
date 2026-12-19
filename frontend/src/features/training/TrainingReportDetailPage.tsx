import { useCallback, useEffect, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import {
  ApiError,
  downloadTrainingReportExport,
  fetchTrainingReportSession,
  type TrainingReportDetail
} from '../../shared/api/client';
import { texts } from '../../shared/texts';
import {
  fallbackExportFileName,
  formatDuration,
  formatIstanbulDateTime
} from './trainingReportFormat';

function messageOf(error: unknown): string {
  return error instanceof ApiError && error.title ? error.title : texts.requestFailed;
}

export function TrainingReportDetailPage() {
  const { sessionId } = useParams<{ sessionId: string }>();
  const [detail, setDetail] = useState<TrainingReportDetail | null>(null);
  const [forbidden, setForbidden] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [exporting, setExporting] = useState(false);
  const [exportError, setExportError] = useState<string | null>(null);

  const load = useCallback(async () => {
    if (!sessionId) {
      setError(texts.trainingReportNotFound);
      return;
    }

    try {
      const result = await fetchTrainingReportSession(sessionId);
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
      const { blob, fileName } = await downloadTrainingReportExport(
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
        caught instanceof ApiError && caught.title ? caught.title : texts.trainingReportExportError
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
        <Link to="/training/reports">{texts.trainingReportBackLink}</Link>
      </p>
      <h1>{texts.trainingReportDetailTitle}</h1>

      {error ? (
        <p role="alert" style={{ color: '#991b1b', fontWeight: 600 }}>
          {error}
        </p>
      ) : detail === null ? (
        <p role="status">{texts.loading}</p>
      ) : (
        <>
          <section aria-labelledby="training-report-summary-heading">
            <h2 id="training-report-summary-heading">{texts.trainingReportSummaryHeading}</h2>
            <dl
              style={{
                display: 'grid',
                gridTemplateColumns: 'repeat(auto-fit, minmax(12rem, 1fr))',
                gap: '0.5rem 1.5rem'
              }}
            >
              <div>
                <dt>{texts.trainingReportColumnTitle}</dt>
                <dd>{detail.title}</dd>
              </div>
              {detail.description !== null && detail.description.trim() !== '' && (
                <div>
                  <dt>{texts.trainingReportDescriptionLabel}</dt>
                  <dd>{detail.description}</dd>
                </div>
              )}
              <div>
                <dt>{texts.trainingReportEquipmentLabel}</dt>
                <dd>{detail.equipmentNames.length > 0 ? detail.equipmentNames.join(', ') : '—'}</dd>
              </div>
              <div>
                <dt>{texts.trainingReportColumnStartedAt}</dt>
                <dd>{formatIstanbulDateTime(detail.startedAtUtc)}</dd>
              </div>
              <div>
                <dt>{texts.trainingReportColumnEndedAt}</dt>
                <dd>{formatIstanbulDateTime(detail.endedAtUtc)}</dd>
              </div>
              <div>
                <dt>{texts.trainingReportColumnParticipantCount}</dt>
                <dd>{detail.participantCount}</dd>
              </div>
              <div>
                <dt>{texts.trainingReportTotalDurationLabel}</dt>
                <dd>{formatDuration(detail.totalDurationSeconds)}</dd>
              </div>
            </dl>
            <button type="button" onClick={() => void handleExport()} disabled={exporting}>
              {exporting ? texts.trainingReportExporting : texts.trainingReportExportButton}
            </button>
            {exporting && <p role="status">{texts.trainingReportExporting}</p>}
            {exportError && (
              <p role="alert" style={{ color: '#991b1b', fontWeight: 600 }}>
                {exportError}
              </p>
            )}
          </section>

          <section aria-labelledby="training-report-participants-heading">
            <h2 id="training-report-participants-heading">{texts.trainingReportParticipantsHeading}</h2>
            {detail.participants.length === 0 ? (
              <p>{texts.trainingReportNoParticipants}</p>
            ) : (
              <div style={{ overflowX: 'auto', maxWidth: '100%' }}>
                <table
                  aria-label={texts.trainingReportParticipantsHeading}
                  style={{ borderCollapse: 'collapse', width: '100%', minWidth: '32rem' }}
                >
                  <thead>
                    <tr>
                      <th scope="col" style={cellStyle}>
                        {texts.trainingReportColumnName}
                      </th>
                      <th scope="col" style={cellStyle}>
                        {texts.trainingReportColumnJoinedAt}
                      </th>
                      <th scope="col" style={cellStyle}>
                        {texts.trainingReportColumnLeftAt}
                      </th>
                      <th scope="col" style={cellStyle}>
                        {texts.trainingReportColumnDuration}
                      </th>
                    </tr>
                  </thead>
                  <tbody>
                    {detail.participants.map((participant) => (
                      <tr key={participant.userId}>
                        <td style={cellStyle}>{participant.displayName}</td>
                        <td style={cellStyle}>{formatIstanbulDateTime(participant.joinedAtUtc)}</td>
                        <td style={cellStyle}>
                          {participant.leftAtUtc === null
                            ? texts.trainingReportSessionEnd
                            : formatIstanbulDateTime(participant.leftAtUtc)}
                        </td>
                        <td style={cellStyle}>{formatDuration(participant.durationSeconds)}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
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
