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
import { texts } from '../../shared/texts';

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
    const connection = createTrainingConnection({
      onSessionChanged: () => {
        void reload();
      },
      onParticipantsChanged: () => {},
      onReconnected: () => {
        void reload();
      }
    });
    void connection.start();
    return () => {
      void connection.stop();
    };
  }, [reload]);

  async function handleJoin() {
    setActionError(null);
    setJoining(true);

    try {
      const participation = await joinTraining();
      setMyParticipation(participation);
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
    } catch (caught) {
      setActionError(messageOf(caught));
    } finally {
      setLeaving(false);
    }
  }

  return (
    <main
      style={{
        fontFamily: 'system-ui, sans-serif',
        maxWidth: '32rem',
        width: '100%',
        margin: '0 auto',
        padding: '1rem',
        boxSizing: 'border-box',
        color: '#111827'
      }}
    >
      <h1 style={{ fontSize: '1.5rem' }}>{texts.trainingTitle}</h1>
      <p>{texts.trainingParticipantSubtitle}</p>

      {!loaded ? (
        <p role="status">{texts.loading}</p>
      ) : (
        <>
          {loadError && (
            <p role="alert" style={{ color: '#991b1b', fontWeight: 600 }}>
              {loadError}
            </p>
          )}
          {actionError && (
            <p role="alert" style={{ color: '#991b1b', fontWeight: 600 }}>
              {actionError}
            </p>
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
                  <p role="status" style={{ color: '#166534', fontWeight: 600 }}>
                    {texts.trainingJoinedStatus}
                  </p>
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
                <p role="status" style={{ fontWeight: 600 }}>
                  {texts.trainingLeftStatus}
                </p>
              )}
            </section>
          ) : lastFinished ? (
            <section aria-labelledby="participant-ended-heading">
              <h2 id="participant-ended-heading" style={{ fontSize: '1.25rem' }}>
                {texts.trainingEndedHeading}
              </h2>
              <p style={{ overflowWrap: 'anywhere', fontWeight: 600 }}>{lastFinished.title}</p>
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
