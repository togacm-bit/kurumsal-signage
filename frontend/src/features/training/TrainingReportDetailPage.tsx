import { useCallback, useEffect, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import {
  ApiError,
  downloadTrainingReportExport,
  fetchTrainingReportSession,
  type TrainingReportDetail
} from '../../shared/api/client';
import { Button, LiveMessage, Notice, PageHeader } from '../../shared/ui';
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
      <main className="ks-board-page">
        <PageHeader title={texts.noPermissionTitle} description={texts.noPermissionMessage} />
      </main>
    );
  }

  return (
    <main className="ks-board-page">
      <p>
        <Link to="/training/reports">{texts.trainingReportBackLink}</Link>
      </p>
      <PageHeader title={texts.trainingReportDetailTitle} />

      {error ? (
        <Notice variant="error">{error}</Notice>
      ) : detail === null ? (
        <LiveMessage>{texts.loading}</LiveMessage>
      ) : (
        <>
          <section className="ks-panel" aria-labelledby="training-report-summary-heading">
            <h2 id="training-report-summary-heading" className="ks-board-section__title">
              {texts.trainingReportSummaryHeading}
            </h2>
            <dl className="ks-summary-grid">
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
            <div className="ks-form-actions">
              <Button
                type="button"
                variant="primary"
                onClick={() => void handleExport()}
                disabled={exporting}
              >
                {exporting ? texts.trainingReportExporting : texts.trainingReportExportButton}
              </Button>
            </div>
            {exporting && <LiveMessage>{texts.trainingReportExporting}</LiveMessage>}
            {exportError && <Notice variant="error">{exportError}</Notice>}
          </section>

          <section className="ks-panel" aria-labelledby="training-report-participants-heading">
            <h2 id="training-report-participants-heading" className="ks-board-section__title">
              {texts.trainingReportParticipantsHeading}
            </h2>
            {detail.participants.length === 0 ? (
              <div className="ks-empty-state">
                <p>{texts.trainingReportNoParticipants}</p>
              </div>
            ) : (
              <table className="ks-schedule">
                <caption className="ks-visually-hidden">
                  {texts.trainingReportParticipantsHeading}
                </caption>
                <thead>
                  <tr>
                    <th scope="col">{texts.trainingReportColumnName}</th>
                    <th scope="col">{texts.trainingReportColumnJoinedAt}</th>
                    <th scope="col">{texts.trainingReportColumnLeftAt}</th>
                    <th scope="col">{texts.trainingReportColumnDuration}</th>
                  </tr>
                </thead>
                <tbody>
                  {detail.participants.map((participant) => (
                    <tr key={participant.userId}>
                      <td data-label={texts.trainingReportColumnName}>
                        {participant.displayName}
                      </td>
                      <td data-label={texts.trainingReportColumnJoinedAt}>
                        {formatIstanbulDateTime(participant.joinedAtUtc)}
                      </td>
                      <td data-label={texts.trainingReportColumnLeftAt}>
                        {participant.leftAtUtc === null
                          ? texts.trainingReportSessionEnd
                          : formatIstanbulDateTime(participant.leftAtUtc)}
                      </td>
                      <td data-label={texts.trainingReportColumnDuration}>
                        {formatDuration(participant.durationSeconds)}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </section>
        </>
      )}
    </main>
  );
}
