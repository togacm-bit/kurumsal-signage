import { useCallback, useEffect, useState } from 'react';
import { createTrainingConnection } from '../../shared/api/trainingHub';
import {
  ApiError,
  fetchTrainingParticipation,
  joinTraining,
  leaveTraining,
  type TrainingMyFinished,
  type TrainingMyParticipation,
  type TrainingParticipantSession
} from '../../shared/api/client';
import { PresentationContent } from '../../shared/components/PresentationContent';
import { TrainingMediaParticipantPanel } from './TrainingMediaParticipantPanel';
import { texts } from '../../shared/texts';
import { LiveMessage } from '../../shared/ui';

const FALLBACK_REFRESH_INTERVAL_MS = 30_000;

function messageOf(error: unknown): string {
  return error instanceof ApiError && error.title ? error.title : texts.requestFailed;
}

export function TrainingParticipantPage() {
  const [activeSession, setActiveSession] = useState<TrainingParticipantSession | null>(null);
  const [myParticipation, setMyParticipation] = useState<TrainingMyParticipation | null>(null);
  const [lastFinished, setLastFinished] = useState<TrainingMyFinished | null>(null);
  const [loaded, setLoaded] = useState(false);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [joining, setJoining] = useState(false);
  const [leaving, setLeaving] = useState(false);
  const [mediaSignal, setMediaSignal] = useState(0);

  const reload = useCallback(async () => {
    try {
      const current = await fetchTrainingParticipation();
      setActiveSession(current.activeSession);
      setMyParticipation(current.myParticipation);
      setLastFinished(current.lastFinished);
      setLoadError(null);
    } catch (caught) {
      setLoadError(messageOf(caught));
    }
  }, []);

  useEffect(() => {
    let cancelled = false;

    void (async () => {
      await reload();
      if (!cancelled) {
        setLoaded(true);
      }
    })();

    return () => {
      cancelled = true;
    };
  }, [reload]);

  useEffect(() => {
    let pollTimer: ReturnType<typeof setInterval> | null = null;

    const stopPolling = () => {
      if (pollTimer !== null) {
        clearInterval(pollTimer);
        pollTimer = null;
      }
    };

    const startPolling = () => {
      if (pollTimer !== null) {
        return;
      }

      pollTimer = setInterval(() => {
        void reload();
      }, FALLBACK_REFRESH_INTERVAL_MS);
    };

    const connection = createTrainingConnection({
      onSessionChanged: () => {
        void reload();
      },
      onParticipantsChanged: () => {},
      onMediaChanged: () => {
        setMediaSignal((previous) => previous + 1);
      },
      onReconnected: () => {
        stopPolling();
        void reload();
        setMediaSignal((previous) => previous + 1);
      },
      onDisconnected: () => {
        void reload();
        startPolling();
      }
    });
    void connection.start();
    return () => {
      stopPolling();
      void connection.stop();
    };
  }, [reload]);

  async function handleJoin() {
    setActionError(null);
    setJoining(true);

    try {
      const participation = await joinTraining();
      setMyParticipation(participation);
      // Katıldıktan sonra o anki sunum içeriği yalnız açık katılımda döner; oturum görünümü tazelenir.
      try {
        const current = await fetchTrainingParticipation();
        setActiveSession(current.activeSession);
      } catch {
        // İlk yanıt yeterli; sonraki olay/yenileme sunumu getirir.
      }
    } catch (caught) {
      setActionError(messageOf(caught));
    } finally {
      setJoining(false);
    }
  }

  async function handleLeave() {
    setActionError(null);
    setLeaving(true);

    try {
      const participation = await leaveTraining();
      setMyParticipation(participation);
      // Ayrılan katılımcı sunum içeriğini göremez (R-4); görünümden hemen kaldırılır.
      setActiveSession((previous) =>
        previous ? { ...previous, presentation: null } : previous
      );
    } catch (caught) {
      setActionError(messageOf(caught));
    } finally {
      setLeaving(false);
    }
  }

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
      <h1 style={{ fontSize: '1.5rem' }}>{texts.trainingTitle}</h1>
      <p>{texts.trainingParticipantSubtitle}</p>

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

          {activeSession ? (
            <section aria-labelledby="participant-session-heading">
              <h2 id="participant-session-heading" style={{ fontSize: '1.25rem' }}>
                {texts.trainingActiveHeading}
              </h2>
              <h3 style={{ overflowWrap: 'anywhere' }}>{activeSession.title}</h3>
              {activeSession.description && (
                <p style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>
                  {activeSession.description}
                </p>
              )}
              <p style={{ overflowWrap: 'anywhere' }}>
                <strong>{texts.trainingEquipmentHeading}:</strong>{' '}
                {activeSession.equipment.map((item) => item.name).join(', ')}
              </p>
              {myParticipation === null ? (
                <button
                  type="button"
                  onClick={() => void handleJoin()}
                  disabled={joining}
                  style={{ minHeight: '2.75rem', width: '100%', fontSize: '1rem' }}
                >
                  {joining ? texts.trainingJoining : texts.trainingJoinButton}
                </button>
              ) : myParticipation.isOpen ? (
                <div>
                  <LiveMessage style={{ color: 'var(--ks-color-feedback-success)', fontWeight: 'var(--ks-font-weight-semibold)' }}>
                    {texts.trainingJoinedStatus}
                  </LiveMessage>
                  {activeSession.presentation && (
                    <section
                      aria-labelledby="participant-presentation-heading"
                      data-testid="participant-presentation"
                      style={{
                        border: '1px solid var(--ks-color-border-control)',
                        borderRadius: '0.5rem',
                        padding: '0.75rem',
                        margin: '0.75rem 0',
                        maxWidth: '100%',
                        overflowX: 'auto'
                      }}
                    >
                      <h4 id="participant-presentation-heading" style={{ marginTop: 0 }}>
                        {texts.presentationHeading}
                      </h4>
                      <LiveMessage
                        data-testid="participant-presentation-position"
                        style={{ fontWeight: 'var(--ks-font-weight-bold)' }}
                      >
                        {texts.presentationPosition
                          .replace('{position}', String(activeSession.presentation.position))
                          .replace('{total}', String(activeSession.presentation.total))}
                      </LiveMessage>
                      <LiveMessage
                        as="div"
                        style={{
                          position: 'absolute',
                          width: 1,
                          height: 1,
                          overflow: 'hidden',
                          clip: 'rect(0 0 0 0)',
                          whiteSpace: 'nowrap'
                        }}
                      >
                        {activeSession.presentation.title}
                      </LiveMessage>
                      <PresentationContent content={activeSession.presentation} />
                    </section>
                  )}
                  <TrainingMediaParticipantPanel
                    sessionId={activeSession.id}
                    isJoined={myParticipation.isOpen}
                    mediaSignal={mediaSignal}
                  />
                  <button
                    type="button"
                    onClick={() => void handleLeave()}
                    disabled={leaving}
                    style={{ minHeight: '2.75rem', width: '100%', fontSize: '1rem' }}
                  >
                    {leaving ? texts.trainingLeaving : texts.trainingLeaveButton}
                  </button>
                </div>
              ) : (
                <LiveMessage style={{ fontWeight: 'var(--ks-font-weight-semibold)' }}>
                  {texts.trainingLeftStatus}
                </LiveMessage>
              )}
            </section>
          ) : lastFinished ? (
            <section aria-labelledby="participant-ended-heading">
              <h2 id="participant-ended-heading" style={{ fontSize: '1.25rem' }}>
                {texts.trainingEndedHeading}
              </h2>
              <p style={{ overflowWrap: 'anywhere', fontWeight: 'var(--ks-font-weight-semibold)' }}>{lastFinished.title}</p>
              <p>
                {texts.trainingOwnDurationLabel}:{' '}
                <strong>{lastFinished.durationSeconds} saniye</strong>
              </p>
            </section>
          ) : (
            !loadError && <p>{texts.trainingNoActive}</p>
          )}
        </>
      )}
    </main>
  );
}
