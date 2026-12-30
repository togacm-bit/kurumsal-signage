import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { flushSync } from 'react-dom';
import { createTrainingConnection } from '../../shared/api/trainingHub';
import {
  advanceTrainingPresentation,
  ApiError,
  endTrainingSession,
  fetchTrainingCurrent,
  listSignageContents,
  listTrainingEquipment,
  retreatTrainingPresentation,
  startTrainingSession,
  type SignageContentSummary,
  type TrainingEquipment,
  type TrainingParticipant,
  type TrainingSessionSummary,
  type TrainingSessionView
} from '../../shared/api/client';
import { PresentationContent } from '../../shared/components/PresentationContent';
import { TrainingMediaAdminPanel } from './TrainingMediaAdminPanel';
import { Button, FormField, LiveMessage, Notice, PageHeader } from '../../shared/ui';
import { texts } from '../../shared/texts';

const MAX_PRESENTATION_CONTENTS = 50;
const FALLBACK_REFRESH_INTERVAL_MS = 30_000;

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

function positionText(position: number, total: number): string {
  return texts.presentationPosition
    .replace('{position}', String(position))
    .replace('{total}', String(total));
}

export function TrainingAdminPage() {
  const [equipment, setEquipment] = useState<TrainingEquipment[] | null>(null);
  const [contents, setContents] = useState<SignageContentSummary[] | null>(null);
  const [contentsError, setContentsError] = useState<string | null>(null);
  const [active, setActive] = useState<TrainingSessionView | null>(null);
  const [lastEnded, setLastEnded] = useState<TrainingSessionSummary | null>(null);
  const [currentLoaded, setCurrentLoaded] = useState(false);
  const [equipmentLoaded, setEquipmentLoaded] = useState(false);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [statusMessage, setStatusMessage] = useState<string | null>(null);

  const [title, setTitle] = useState('');
  const [description, setDescription] = useState('');
  const [selectedEquipmentIds, setSelectedEquipmentIds] = useState<string[]>([]);
  const [selectedContentIds, setSelectedContentIds] = useState<string[]>([]);
  const [formError, setFormError] = useState<string | null>(null);
  const [starting, setStarting] = useState(false);
  const [endError, setEndError] = useState<string | null>(null);
  const [ending, setEnding] = useState(false);
  const [presentationError, setPresentationError] = useState<string | null>(null);
  const [advancing, setAdvancing] = useState(false);
  const [mediaSignal, setMediaSignal] = useState(0);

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

    async function loadContents() {
      try {
        const list = await listSignageContents();
        if (!cancelled) {
          setContents(list.filter((content) => content.isActive));
          setContentsError(null);
        }
      } catch (caught) {
        if (!cancelled) {
          setContents([]);
          setContentsError(
            caught instanceof ApiError && caught.title ? caught.title : texts.presentationContentsLoadError
          );
        }
      }
    }

    void loadEquipment();
    void loadContents();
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
        void reloadCurrent();
      }, FALLBACK_REFRESH_INTERVAL_MS);
    };

    const connection = createTrainingConnection({
      onSessionChanged: () => {
        void reloadCurrent();
      },
      onParticipantsChanged: (participants: TrainingParticipant[]) => {
        setActive((previous) => (previous ? { ...previous, participants } : previous));
      },
      onMediaChanged: () => {
        setMediaSignal((previous) => previous + 1);
      },
      onReconnected: () => {
        stopPolling();
        void reloadCurrent();
        setMediaSignal((previous) => previous + 1);
      },
      onDisconnected: () => {
        void reloadCurrent();
        startPolling();
      }
    });
    void connection.start();
    return () => {
      stopPolling();
      void connection.stop();
    };
  }, [reloadCurrent]);

  function toggleEquipment(id: string) {
    setSelectedEquipmentIds((previous) =>
      previous.includes(id) ? previous.filter((item) => item !== id) : [...previous, id]
    );
  }

  function toggleContent(id: string) {
    setSelectedContentIds((previous) => {
      if (previous.includes(id)) {
        return previous;
      }

      if (previous.length >= MAX_PRESENTATION_CONTENTS) {
        return previous;
      }

      return [...previous, id];
    });
  }

  function removeContent(id: string) {
    setSelectedContentIds((previous) => previous.filter((item) => item !== id));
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
        equipmentIds: selectedEquipmentIds,
        contentIds: selectedContentIds
      });
      setActive(session);
      setLastEnded(null);
      setTitle('');
      setDescription('');
      setSelectedEquipmentIds([]);
      setSelectedContentIds([]);
      setPresentationError(null);
      setStatusMessage(texts.trainingStartedStatus);
    } catch (caught) {
      setFormError(messageOf(caught));
    } finally {
      setStarting(false);
    }
  }

  async function handleAdvance(direction: 'next' | 'previous') {
    setPresentationError(null);
    setAdvancing(true);
    try {
      const updated =
        direction === 'next'
          ? await advanceTrainingPresentation()
          : await retreatTrainingPresentation();
      flushSync(() => {
        setActive(updated);
        if (updated.presentation) {
          setStatusMessage(
            texts.presentationUpdatedStatus
              .replace('{position}', String(updated.presentation.position))
              .replace('{total}', String(updated.presentation.total))
          );
        }
      });
    } catch (caught) {
      setPresentationError(messageOf(caught));
      if (caught instanceof ApiError && caught.status === 409) {
        // Çakışma: güncel konum sunucudan tazelenir (spec 0018 R-3).
        await reloadCurrent();
      }
    } finally {
      setAdvancing(false);
    }
  }

  async function handleEnd() {
    setEndError(null);
    setStatusMessage(null);
    setPresentationError(null);
    setEnding(true);

    try {
      const summary = await endTrainingSession();
      flushSync(() => {
        setActive(null);
        setLastEnded(summary);
        setStatusMessage(texts.trainingEndedStatus);
      });
    } catch (caught) {
      setEndError(messageOf(caught));
    } finally {
      setEnding(false);
    }
  }

  const loading = !currentLoaded || !equipmentLoaded;
  const contentById = new Map((contents ?? []).map((content) => [content.id, content]));
  const presentation = active?.presentation ?? null;

  return (
    <main className="ks-board-page">
      <PageHeader title={texts.trainingTitle} description={texts.trainingAdminSubtitle} />

      {loading ? (
        <LiveMessage>{texts.loading}</LiveMessage>
      ) : (
        <>
          {loadError && <Notice variant="error">{loadError}</Notice>}

          {statusMessage && <Notice variant="success">{statusMessage}</Notice>}

          {!active && !lastEnded && equipment && (
            <section className="ks-panel" aria-labelledby="training-start-heading">
              <h2 id="training-start-heading" className="ks-board-section__title">
                {texts.trainingStartHeading}
              </h2>
              {formError && <Notice variant="error">{formError}</Notice>}
              <form onSubmit={handleStart} noValidate className="ks-form-grid">
                <FormField
                  id="training-title"
                  label={texts.trainingTopicLabel}
                  value={title}
                  onChange={setTitle}
                  required
                  maxLength={120}
                />
                <div className="ks-field--full">
                  <FormField
                    id="training-description"
                    label={texts.trainingDescriptionLabel}
                    value={description}
                    onChange={setDescription}
                    multiline
                    rows={3}
                    maxLength={500}
                  />
                </div>
                <fieldset className="ks-fieldset ks-field--full">
                  <legend className="ks-board-section__title">{texts.trainingEquipmentLegend}</legend>
                  <div className="ks-checkbox-list">
                    {equipment.map((item) => (
                      <label key={item.id} className="ks-checkbox-row">
                        <input
                          type="checkbox"
                          checked={selectedEquipmentIds.includes(item.id)}
                          onChange={() => toggleEquipment(item.id)}
                        />
                        <span>{item.name}</span>
                      </label>
                    ))}
                  </div>
                </fieldset>
                <fieldset
                  className="ks-fieldset ks-field--full"
                  data-testid="presentation-selection"
                >
                  <legend className="ks-board-section__title">
                    {texts.presentationSelectionLegend}
                  </legend>
                  <p className="ks-field__hint">{texts.presentationSelectionHint}</p>
                  {contentsError && <Notice variant="error">{contentsError}</Notice>}
                  {contents !== null && contents.length === 0 && !contentsError && (
                    <div className="ks-empty-state">
                      <p>{texts.presentationNoContents}</p>
                    </div>
                  )}
                  {contents !== null && contents.length > 0 && (
                    <ul className="ks-choice-list">
                      {contents.map((content) => {
                        const isSelected = selectedContentIds.includes(content.id);
                        return (
                          <li key={content.id}>
                            <Button
                              type="button"
                              variant="secondary"
                              onClick={() => toggleContent(content.id)}
                              aria-pressed={isSelected}
                              disabled={isSelected}
                            >
                              {content.title}
                            </Button>
                          </li>
                        );
                      })}
                    </ul>
                  )}
                  <LiveMessage data-testid="presentation-selection-count">
                    {texts.presentationSelectionCount
                      .replace('{count}', String(selectedContentIds.length))
                      .replace('{max}', String(MAX_PRESENTATION_CONTENTS))}
                  </LiveMessage>
                  {selectedContentIds.length === 0 ? (
                    <p className="ks-field__hint">{texts.presentationSelectionEmpty}</p>
                  ) : (
                    <ol data-testid="presentation-selected-list" className="ks-choice-list">
                      {selectedContentIds.map((id, index) => {
                        const content = contentById.get(id);
                        const contentTitle = content?.title ?? id;
                        return (
                          <li key={id}>
                            <span>
                              {index + 1}. {contentTitle}
                            </span>{' '}
                            <Button
                              type="button"
                              variant="secondary"
                              onClick={() => removeContent(id)}
                              aria-label={`${texts.presentationRemoveButton} ${contentTitle}`}
                            >
                              {texts.presentationRemoveButton}
                            </Button>
                          </li>
                        );
                      })}
                    </ol>
                  )}
                </fieldset>
                <div className="ks-form-actions ks-field--full">
                  <Button type="submit" variant="primary" disabled={starting}>
                    {starting ? texts.trainingStarting : texts.trainingStartButton}
                  </Button>
                </div>
              </form>
            </section>
          )}

          {active && (
            <section className="ks-panel" aria-labelledby="training-active-heading">
              <h2 id="training-active-heading" className="ks-board-section__title">
                {texts.trainingActiveHeading}
              </h2>
              {endError && <Notice variant="error">{endError}</Notice>}
              <h3 className="ks-schedule__title">{active.title}</h3>
              {active.description && (
                <p className="ks-alert-card__message">{active.description}</p>
              )}
              <p>
                <strong>{texts.trainingEquipmentHeading}:</strong>{' '}
                {active.equipment.map((item) => item.name).join(', ')}
              </p>
              {presentation && (
                <section
                  aria-labelledby="training-presentation-heading"
                  data-testid="trainer-presentation"
                  className="ks-panel"
                >
                  <h3 id="training-presentation-heading" className="ks-board-section__title">
                    {texts.presentationHeading}
                  </h3>
                  <LiveMessage
                    data-testid="trainer-presentation-position"
                    className="ks-schedule__title"
                  >
                    {positionText(presentation.position, presentation.total)}
                  </LiveMessage>
                  {presentationError && <Notice variant="error">{presentationError}</Notice>}
                  <div className="ks-presentation-frame">
                    <PresentationContent content={presentation} />
                  </div>
                  <div className="ks-form-actions">
                    <Button
                      type="button"
                      variant="secondary"
                      onClick={() => void handleAdvance('previous')}
                      disabled={advancing || presentation.position <= 1}
                    >
                      {texts.presentationPreviousButton}
                    </Button>
                    <Button
                      type="button"
                      variant="secondary"
                      onClick={() => void handleAdvance('next')}
                      disabled={advancing || presentation.position >= presentation.total}
                    >
                      {texts.presentationNextButton}
                    </Button>
                  </div>
                </section>
              )}
              <TrainingMediaAdminPanel sessionId={active.id} mediaSignal={mediaSignal} />
              <h3>{texts.trainingParticipantsHeading}</h3>
              {active.participants.length === 0 ? (
                <div className="ks-empty-state">
                  <p>{texts.trainingNoParticipants}</p>
                </div>
              ) : (
                <ul className="ks-participant-list">
                  {active.participants.map((participant, index) => (
                    <li key={`${participant.displayName}-${participant.joinedAtUtc}-${index}`}>
                      {participant.displayName} — {formatTrainingTime(participant.joinedAtUtc)}
                    </li>
                  ))}
                </ul>
              )}
              <div className="ks-form-actions">
                <Button
                  type="button"
                  variant="danger"
                  onClick={() => void handleEnd()}
                  disabled={ending}
                >
                  {ending ? texts.trainingEnding : texts.trainingEndButton}
                </Button>
              </div>
            </section>
          )}

          {!active && lastEnded && (
            <section className="ks-panel" aria-labelledby="training-summary-heading">
              <h2 id="training-summary-heading" className="ks-board-section__title">
                {texts.trainingSummaryHeading}
              </h2>
              <div className="ks-form-actions">
                <Button
                  type="button"
                  variant="primary"
                  onClick={() => {
                    setLastEnded(null);
                    setStatusMessage(null);
                  }}
                >
                  {texts.trainingNewSessionButton}
                </Button>
              </div>
              <h3 className="ks-schedule__title">{lastEnded.title}</h3>
              {lastEnded.participants.length === 0 ? (
                <div className="ks-empty-state">
                  <p>{texts.trainingNoParticipants}</p>
                </div>
              ) : (
                <table className="ks-schedule">
                  <caption>{texts.trainingParticipantsTableCaption}</caption>
                  <thead>
                    <tr>
                      <th scope="col">{texts.trainingColumnParticipant}</th>
                      <th scope="col">{texts.trainingColumnJoinedAt}</th>
                      <th scope="col">{texts.trainingColumnLeftAt}</th>
                      <th scope="col">{texts.trainingColumnDuration}</th>
                    </tr>
                  </thead>
                  <tbody>
                    {lastEnded.participants.map((participant, index) => (
                      <tr key={`${participant.displayName}-${participant.joinedAtUtc}-${index}`}>
                        <td data-label={texts.trainingColumnParticipant}>
                          {participant.displayName}
                        </td>
                        <td data-label={texts.trainingColumnJoinedAt}>
                          {formatTrainingTime(participant.joinedAtUtc)}
                        </td>
                        <td data-label={texts.trainingColumnLeftAt}>
                          {participant.leftAtUtc ? formatTrainingTime(participant.leftAtUtc) : '—'}
                        </td>
                        <td data-label={texts.trainingColumnDuration}>
                          {participant.durationSeconds ?? 0}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              )}
            </section>
          )}
        </>
      )}
    </main>
  );
}
