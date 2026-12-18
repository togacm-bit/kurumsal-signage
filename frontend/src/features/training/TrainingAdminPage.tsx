import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { createTrainingConnection } from '../../shared/api/trainingHub';
import {
  ApiError,
  endTrainingSession,
  fetchTrainingCurrent,
  listTrainingEquipment,
  startTrainingSession,
  type TrainingEquipment,
  type TrainingParticipant,
  type TrainingSessionSummary,
  type TrainingSessionView
} from '../../shared/api/client';
import { texts } from '../../shared/texts';

function formatTrainingTime(iso: string): string {
  return new Intl.DateTimeFormat('tr-TR', {
    timeZone: 'Europe/Istanbul',
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit'
  }).format(new Date(iso));
}

function messageOf(error: unknown): string {
  return error instanceof ApiError && error.title ? error.title : texts.requestFailed;
}

export function TrainingAdminPage() {
  const [equipment, setEquipment] = useState<TrainingEquipment[] | null>(null);
  const [active, setActive] = useState<TrainingSessionView | null>(null);
  const [lastEnded, setLastEnded] = useState<TrainingSessionSummary | null>(null);
  const [currentLoaded, setCurrentLoaded] = useState(false);
  const [equipmentLoaded, setEquipmentLoaded] = useState(false);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [statusMessage, setStatusMessage] = useState<string | null>(null);

  const [title, setTitle] = useState('');
  const [description, setDescription] = useState('');
  const [selectedEquipmentIds, setSelectedEquipmentIds] = useState<string[]>([]);
  const [formError, setFormError] = useState<string | null>(null);
  const [starting, setStarting] = useState(false);
  const [endError, setEndError] = useState<string | null>(null);
  const [ending, setEnding] = useState(false);

  const reloadCurrent = useCallback(async () => {
    try {
      const current = await fetchTrainingCurrent();
      setActive(current.active);
      setLastEnded(current.lastEnded);
      setLoadError(null);
    } catch (caught) {
      setLoadError(messageOf(caught));
    }
  }, []);

  useEffect(() => {
    let cancelled = false;

    async function loadEquipment() {
      try {
        const list = await listTrainingEquipment();
        if (!cancelled) {
          setEquipment(list);
        }
      } catch (caught) {
        if (!cancelled) {
          setLoadError(messageOf(caught));
        }
      } finally {
        if (!cancelled) {
          setEquipmentLoaded(true);
        }
      }
    }

    void loadEquipment();
    return () => {
      cancelled = true;
    };
  }, []);

  useEffect(() => {
    let cancelled = false;

    void (async () => {
      await reloadCurrent();
      if (!cancelled) {
        setCurrentLoaded(true);
      }
    })();

    return () => {
      cancelled = true;
    };
  }, [reloadCurrent]);

  useEffect(() => {
    const connection = createTrainingConnection({
      onSessionChanged: () => {
        void reloadCurrent();
      },
      onParticipantsChanged: (participants: TrainingParticipant[]) => {
        setActive((previous) => (previous ? { ...previous, participants } : previous));
      },
      onReconnected: () => {
        void reloadCurrent();
      }
    });
    void connection.start();
    return () => {
      void connection.stop();
    };
  }, [reloadCurrent]);

  function toggleEquipment(id: string) {
    setSelectedEquipmentIds((previous) =>
      previous.includes(id) ? previous.filter((item) => item !== id) : [...previous, id]
    );
  }

  async function handleStart(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setFormError(null);
    setStatusMessage(null);
    setStarting(true);

    try {
      const session = await startTrainingSession({
        title,
        description: description.trim() === '' ? null : description,
        equipmentIds: selectedEquipmentIds
      });
      setActive(session);
      setLastEnded(null);
      setTitle('');
      setDescription('');
      setSelectedEquipmentIds([]);
      setStatusMessage(texts.trainingStartedStatus);
    } catch (caught) {
      setFormError(messageOf(caught));
    } finally {
      setStarting(false);
    }
  }

  async function handleEnd() {
    setEndError(null);
    setStatusMessage(null);
    setEnding(true);

    try {
      const summary = await endTrainingSession();
      setActive(null);
      setLastEnded(summary);
      setStatusMessage(texts.trainingEndedStatus);
    } catch (caught) {
      setEndError(messageOf(caught));
    } finally {
      setEnding(false);
    }
  }

  const loading = !currentLoaded || !equipmentLoaded;

  return (
    <main
      style={{
        fontFamily: 'system-ui, sans-serif',
        maxWidth: '52rem',
        margin: '3rem auto',
        padding: '0 1rem',
        color: '#111827',
        boxSizing: 'border-box'
      }}
    >
      <h1>{texts.trainingTitle}</h1>
      <p>{texts.trainingAdminSubtitle}</p>

      {loading ? (
        <p role="status">{texts.loading}</p>
      ) : (
        <>
          {loadError && (
            <p role="alert" style={{ color: '#991b1b', fontWeight: 600 }}>
              {loadError}
            </p>
          )}

          {statusMessage && (
            <p role="status" style={{ color: '#166534', fontWeight: 600 }}>
              {statusMessage}
            </p>
          )}

          {!active && !lastEnded && equipment && (
            <section aria-labelledby="training-start-heading">
              <h2 id="training-start-heading">{texts.trainingStartHeading}</h2>
              {formError && (
                <p role="alert" style={{ color: '#991b1b', fontWeight: 600 }}>
                  {formError}
                </p>
              )}
              <form onSubmit={handleStart} noValidate>
                <p>
                  <label htmlFor="training-title">{texts.trainingTopicLabel}</label>
                  <br />
                  <input
                    id="training-title"
                    value={title}
                    required
                    maxLength={120}
                    style={{ width: '100%', boxSizing: 'border-box' }}
                    onChange={(event) => setTitle(event.target.value)}
                  />
                </p>
                <p>
                  <label htmlFor="training-description">{texts.trainingDescriptionLabel}</label>
                  <br />
                  <textarea
                    id="training-description"
                    rows={3}
                    maxLength={500}
                    value={description}
                    style={{ width: '100%', boxSizing: 'border-box' }}
                    onChange={(event) => setDescription(event.target.value)}
                  />
                </p>
                <fieldset style={{ border: '1px solid #d1d5db', borderRadius: '0.5rem', padding: '0.75rem' }}>
                  <legend>{texts.trainingEquipmentLegend}</legend>
                  {equipment.map((item) => (
                    <label key={item.id} style={{ display: 'block', padding: '0.2rem 0' }}>
                      <input
                        type="checkbox"
                        checked={selectedEquipmentIds.includes(item.id)}
                        onChange={() => toggleEquipment(item.id)}
                      />{' '}
                      {item.name}
                    </label>
                  ))}
                </fieldset>
                <p>
                  <button type="submit" disabled={starting}>
                    {starting ? texts.trainingStarting : texts.trainingStartButton}
                  </button>
                </p>
              </form>
            </section>
          )}

          {active && (
            <section aria-labelledby="training-active-heading">
              <h2 id="training-active-heading">{texts.trainingActiveHeading}</h2>
              {endError && (
                <p role="alert" style={{ color: '#991b1b', fontWeight: 600 }}>
                  {endError}
                </p>
              )}
              <h3 style={{ overflowWrap: 'anywhere' }}>{active.title}</h3>
              {active.description && (
                <p style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>
                  {active.description}
                </p>
              )}
              <p>
                <strong>{texts.trainingEquipmentHeading}:</strong>{' '}
                {active.equipment.map((item) => item.name).join(', ')}
              </p>
              <h3>{texts.trainingParticipantsHeading}</h3>
              {active.participants.length === 0 ? (
                <p>{texts.trainingNoParticipants}</p>
              ) : (
                <ul>
                  {active.participants.map((participant, index) => (
                    <li key={`${participant.displayName}-${participant.joinedAtUtc}-${index}`}>
                      {participant.displayName} — {formatTrainingTime(participant.joinedAtUtc)}
                    </li>
                  ))}
                </ul>
              )}
              <button type="button" onClick={() => void handleEnd()} disabled={ending}>
                {ending ? texts.trainingEnding : texts.trainingEndButton}
              </button>
            </section>
          )}

          {!active && lastEnded && (
            <section aria-labelledby="training-summary-heading">
              <h2 id="training-summary-heading">{texts.trainingSummaryHeading}</h2>
              <p>
                <button
                  type="button"
                  onClick={() => {
                    setLastEnded(null);
                    setStatusMessage(null);
                  }}
                >
                  {texts.trainingNewSessionButton}
                </button>
              </p>
              <h3 style={{ overflowWrap: 'anywhere' }}>{lastEnded.title}</h3>
              {lastEnded.participants.length === 0 ? (
                <p>{texts.trainingNoParticipants}</p>
              ) : (
                <div style={{ overflowX: 'auto' }}>
                  <table style={{ borderCollapse: 'collapse', width: '100%' }}>
                    <thead>
                      <tr>
                        <th style={{ textAlign: 'left' }}>{texts.trainingColumnParticipant}</th>
                        <th style={{ textAlign: 'left' }}>{texts.trainingColumnJoinedAt}</th>
                        <th style={{ textAlign: 'left' }}>{texts.trainingColumnLeftAt}</th>
                        <th style={{ textAlign: 'left' }}>{texts.trainingColumnDuration}</th>
                      </tr>
                    </thead>
                    <tbody>
                      {lastEnded.participants.map((participant, index) => (
                        <tr key={`${participant.displayName}-${participant.joinedAtUtc}-${index}`}>
                          <td>{participant.displayName}</td>
                          <td>{formatTrainingTime(participant.joinedAtUtc)}</td>
                          <td>
                            {participant.leftAtUtc ? formatTrainingTime(participant.leftAtUtc) : '—'}
                          </td>
                          <td>{participant.durationSeconds ?? 0}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
            </section>
          )}
        </>
      )}
    </main>
  );
}
