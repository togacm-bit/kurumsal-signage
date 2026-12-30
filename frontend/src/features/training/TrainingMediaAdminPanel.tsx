import { useCallback, useEffect, useRef, useState } from 'react';
import {
  ApiError,
  checkTrainingMediaConsent,
  closeTrainingMediaChannel,
  fetchTrainingMediaCurrent,
  fetchTrainingMediaToken,
  grantTrainingFloor,
  openTrainingMediaChannel,
  revokeTrainingFloor,
  type TrainingMediaCurrent,
  type TrainingMediaSource
} from '../../shared/api/client';
import {
  type MediaAdapterError,
  type MediaConnectionStatus
} from '../../shared/media/liveKitAdapter';
import { createMediaAdapter, type MediaAdapter } from '../../shared/media/mediaAdapter';
import { texts } from '../../shared/texts';
import { Button, LiveMessage, Notice } from '../../shared/ui';

interface TrainingMediaAdminPanelProps {
  sessionId: string | null;
  mediaSignal: number;
}

function messageOf(error: unknown): string {
  return error instanceof ApiError && error.title ? error.title : texts.trainingMediaActionError;
}

function deviceErrorMessage(error: MediaAdapterError): string {
  switch (error.code) {
    case 'permission_denied':
      return texts.trainingMediaDevicePermissionError;
    case 'device_not_found':
      return texts.trainingMediaDeviceNotFoundError;
    case 'device_busy':
      return texts.trainingMediaDeviceBusyError;
    case 'connection_failed':
      return texts.trainingMediaConnectionError;
    default:
      return texts.trainingMediaActionError;
  }
}

function VideoPreview({
  track,
  label,
  testId
}: {
  track: MediaStreamTrack | null | undefined;
  label: string;
  testId: string;
}) {
  const ref = useRef<HTMLVideoElement>(null);
  useEffect(() => {
    const element = ref.current;
    if (!element) {
      return;
    }
    element.srcObject = track ? typeof MediaStream !== 'undefined' ? new MediaStream([track]) : null : null;
  }, [track]);

  if (!track) {
    return null;
  }

  return (
    <video
      ref={ref}
      data-testid={testId}
      aria-label={label}
      autoPlay
      playsInline
      muted
      className="ks-media-video"
    />
  );
}

function AudioPlayback({
  track,
  label,
  testId
}: {
  track: MediaStreamTrack | null | undefined;
  label: string;
  testId: string;
}) {
  const ref = useRef<HTMLAudioElement>(null);
  useEffect(() => {
    const element = ref.current;
    if (!element) {
      return;
    }
    element.srcObject = track ? typeof MediaStream !== 'undefined' ? new MediaStream([track]) : null : null;
    if (track) {
      try {
        const result = element.play();
        if (result && typeof result.catch === 'function') {
          void result.catch(() => {});
        }
      } catch {
        // Tarayıcı sesi engelledi; medya akışı görüntüyle devam eder.
      }
    }
  }, [track]);

  if (!track) {
    return null;
  }

  return <audio ref={ref} data-testid={testId} aria-label={label} autoPlay className="ks-media-audio" />;
}

export function TrainingMediaAdminPanel({ sessionId, mediaSignal }: TrainingMediaAdminPanelProps) {
  const [current, setCurrent] = useState<TrainingMediaCurrent | null>(null);
  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const [consentError, setConsentError] = useState<TrainingMediaSource | null>(null);
  const [deviceError, setDeviceError] = useState<string | null>(null);
  const [connectionStatus, setConnectionStatus] = useState<MediaConnectionStatus>('disconnected');
  const [published, setPublished] = useState<ReadonlySet<TrainingMediaSource>>(() => new Set());
  const [localVideo, setLocalVideo] = useState<MediaStreamTrack | null>(null);
  const [floorTracks, setFloorTracks] = useState<
    Record<string, { video?: MediaStreamTrack | null; audio?: MediaStreamTrack | null }>
  >({});

  const adapterRef = useRef<MediaAdapter | null>(null);
  const desiredRef = useRef<Set<TrainingMediaSource>>(new Set());
  const currentRef = useRef<TrainingMediaCurrent | null>(null);
  const mountedRef = useRef(true);
  const conflictKeysRef = useRef<Set<string>>(new Set());
  const retryCountsRef = useRef<Record<string, number>>({});
  const [retryTick, setRetryTick] = useState(0);

  useEffect(() => {
    currentRef.current = current;
  }, [current]);

  const closeAllMedia = useCallback(() => {
    desiredRef.current.clear();
    setPublished(new Set());
    setLocalVideo(null);
    setFloorTracks({});
    setConnectionStatus('disconnected');
    const adapter = adapterRef.current;
    if (adapter) {
      void adapter.closeAll();
    }
  }, []);

  useEffect(() => {
    mountedRef.current = true;
    const adapter = createMediaAdapter({
      requestToken: fetchTrainingMediaToken,
      onLocalTrack: (event) => {
        if (event.key !== 'main') {
          return;
        }
        const source: TrainingMediaSource = event.kind === 'video' ? 'camera' : 'microphone';
        setPublished((previous) => {
          const next = new Set(previous);
          if (event.track) {
            next.add(source);
          } else {
            next.delete(source);
          }
          return next;
        });
        if (event.kind === 'video') {
          setLocalVideo(event.track);
        }
      },
      onRemoteTrack: (event) => {
        if (!event.key.startsWith('floor:')) {
          return;
        }
        const userId = event.key.slice('floor:'.length);
        setFloorTracks((previous) => ({
          ...previous,
          [userId]: {
            ...previous[userId],
            [event.kind]: event.track
          }
        }));
      },
      onRemoteTrackRemoved: (event) => {
        if (!event.key.startsWith('floor:')) {
          return;
        }
        const userId = event.key.slice('floor:'.length);
        setFloorTracks((previous) => ({
          ...previous,
          [userId]: {
            ...previous[userId],
            [event.kind]: null
          }
        }));
      },
      onState: (event) => {
        if (event.status === 'connected') {
          conflictKeysRef.current.delete(event.key);
          delete retryCountsRef.current[event.key];
        }
        if (event.key === 'main') {
          setConnectionStatus(event.status);
        }
      },
      onStateConflict: (event) => {
        conflictKeysRef.current.add(event.key);
      },
      onError: (error) => {
        if (!mountedRef.current) {
          return;
        }
        setDeviceError(deviceErrorMessage(error));
        if (error.source) {
          const source = error.source;
          desiredRef.current.delete(source);
          setPublished((previous) => {
            const next = new Set(previous);
            next.delete(source);
            return next;
          });
        }
      }
    });
    adapterRef.current = adapter;
    return () => {
      mountedRef.current = false;
      void adapter.closeAll();
      adapterRef.current = null;
    };
  }, []);

  const load = useCallback(async (refreshMedia: boolean) => {
    try {
      const result = await fetchTrainingMediaCurrent();
      if (!mountedRef.current) {
        return;
      }
      setCurrent(result);
      currentRef.current = result;
      setLoadError(null);
      const adapter = adapterRef.current;
      if (refreshMedia && result.channelOpen && result.mediaAvailable && adapter) {
        conflictKeysRef.current.clear();
        retryCountsRef.current = {};
        setRetryTick((value) => value + 1);
        const grantedKeys = new Set(
          result.grantedParticipants.map((person) => `floor:${person.userId}`)
        );
        for (const key of adapter.keys()) {
          if (key.startsWith('floor:') && !grantedKeys.has(key)) {
            await adapter.close(key);
          }
        }
        setFloorTracks((previous) => {
          const next: typeof previous = {};
          for (const [userId, tracks] of Object.entries(previous)) {
            if (grantedKeys.has(`floor:${userId}`)) {
              next[userId] = tracks;
            }
          }
          return next;
        });
        await adapter.refreshAll();
      }
    } catch (caught) {
      if (mountedRef.current) {
        setLoadError(messageOf(caught));
      }
    } finally {
      if (mountedRef.current) {
        setLoading(false);
      }
    }
  }, []);

  useEffect(() => {
    void load(false);
  }, [sessionId, load]);

  useEffect(() => {
    if (mediaSignal === 0) {
      return;
    }
    void load(true);
  }, [mediaSignal, load]);

  const grantedIds = (current?.grantedParticipants ?? []).map((person) => person.userId).join(',');

  useEffect(() => {
    const adapter = adapterRef.current;
    if (!adapter) {
      return;
    }
    if (!current?.channelOpen || !current.mediaAvailable) {
      if (!current?.channelOpen) {
        desiredRef.current.clear();
        setPublished(new Set());
        setLocalVideo(null);
        setFloorTracks({});
        setConnectionStatus('disconnected');
        setDeviceError(null);
      }
      void adapter.closeAll();
      return;
    }

    if (!adapter.isOpen('main')) {
      void adapter.open('main', { room: 'main', publishSources: [...desiredRef.current] });
    }

    const granted = new Set(current.grantedParticipants.map((person) => person.userId));
    for (const userId of granted) {
      const key = `floor:${userId}`;
      if (!adapter.isOpen(key)) {
        void adapter.open(key, { room: 'floor', participantUserId: userId, publishSources: [] });
      }
    }
    for (const key of adapter.keys()) {
      if (key.startsWith('floor:') && !granted.has(key.slice('floor:'.length))) {
        void adapter.close(key);
      }
    }
    for (const userId of Object.keys(floorTracks)) {
      if (!granted.has(userId)) {
        void adapter.close(`floor:${userId}`);
      }
    }
    setFloorTracks((previous) => {
      const next: typeof previous = {};
      for (const [userId, tracks] of Object.entries(previous)) {
        if (granted.has(userId)) {
          next[userId] = tracks;
        }
      }
      return next;
    });
  }, [current?.channelOpen, current?.mediaAvailable, current?.sessionId, grantedIds]);

  useEffect(() => {
    const adapter = adapterRef.current;
    if (
      !adapter ||
      !current?.channelOpen ||
      !current.mediaAvailable ||
      connectionStatus !== 'disconnected' ||
      conflictKeysRef.current.has('main')
    ) {
      return;
    }
    const attempt = retryCountsRef.current['main'] ?? 0;
    if (attempt >= 3) {
      return;
    }
    const timer = setTimeout(() => {
      retryCountsRef.current['main'] = attempt + 1;
      setRetryTick((value) => value + 1);
      if (adapter.isOpen('main')) {
        void adapter.refresh('main');
      } else {
        void adapter.open('main', {
          room: 'main',
          publishSources: [...desiredRef.current]
        });
      }
    }, 3000 * 2 ** attempt);
    return () => clearTimeout(timer);
  }, [connectionStatus, current?.channelOpen, current?.mediaAvailable, retryTick]);

  async function handleOpenChannel() {
    setActionError(null);
    setBusy('open');
    try {
      const result = await openTrainingMediaChannel();
      setCurrent(result);
      setLoadError(null);
    } catch (caught) {
      setActionError(messageOf(caught));
    } finally {
      setBusy(null);
    }
  }

  async function handleCloseChannel() {
    setActionError(null);
    setBusy('close');
    try {
      const result = await closeTrainingMediaChannel();
      closeAllMedia();
      setConsentError(null);
      setDeviceError(null);
      setCurrent(result);
    } catch (caught) {
      setActionError(messageOf(caught));
    } finally {
      setBusy(null);
    }
  }

  async function handleToggleSource(source: TrainingMediaSource) {
    if (!current?.channelOpen || !current.mediaAvailable) {
      return;
    }
    setActionError(null);
    setDeviceError(null);

    if (desiredRef.current.has(source)) {
      desiredRef.current.delete(source);
      setConsentError(null);
      const adapter = adapterRef.current;
      if (adapter?.isOpen('main')) {
        await adapter.setSources('main', [...desiredRef.current]);
      }
      return;
    }

    setBusy(source);
    try {
      const mediaType = source === 'camera' ? 'video' : 'audio';
      const checked = await checkTrainingMediaConsent(mediaType);
      setCurrent(checked);
      setConsentError(null);
      desiredRef.current.add(source);
      const adapter = adapterRef.current;
      if (adapter) {
        if (adapter.isOpen('main')) {
          await adapter.setSources('main', [...desiredRef.current]);
        } else {
          await adapter.open('main', {
            room: 'main',
            publishSources: [...desiredRef.current]
          });
        }
      }
    } catch (caught) {
      if (caught instanceof ApiError && caught.code === 'media_consent_required') {
        setConsentError(source);
      } else {
        setActionError(messageOf(caught));
      }
    } finally {
      setBusy(null);
    }
  }

  async function handleFloor(operation: 'grant' | 'revoke', userId: string) {
    setActionError(null);
    setBusy(`${operation}:${userId}`);
    try {
      const result =
        operation === 'grant' ? await grantTrainingFloor(userId) : await revokeTrainingFloor(userId);
      setCurrent(result);
    } catch (caught) {
      setActionError(messageOf(caught));
    } finally {
      setBusy(null);
    }
  }

  const channelOpen = current?.channelOpen === true;
  const available = current?.mediaAvailable === true;

  return (
    <section
      className="ks-panel ks-media-panel"
      aria-labelledby="training-media-heading"
      data-testid="training-media-admin"
    >
      <h3 id="training-media-heading" className="ks-board-section__title">
        {texts.trainingMediaHeading}
      </h3>
      {loadError && <Notice variant="error">{loadError}</Notice>}
      {loading && !current ? (
        <LiveMessage>{texts.loading}</LiveMessage>
      ) : current ? (
        <>
          <LiveMessage as="p" data-testid="media-channel-status">
            <strong>{texts.trainingMediaHeading}:</strong>{' '}
            {channelOpen ? texts.trainingMediaChannelOpen : texts.trainingMediaChannelClosed}
          </LiveMessage>
          {!available && <Notice variant="warning">{texts.trainingMediaUnavailable}</Notice>}
          {actionError && <Notice variant="error">{actionError}</Notice>}
          {deviceError && <Notice variant="error">{deviceError}</Notice>}
          {connectionStatus === 'reconnecting' && (
            <LiveMessage>{texts.trainingMediaReconnecting}</LiveMessage>
          )}
          {connectionStatus === 'disconnected' && channelOpen && available && !deviceError && (
            <LiveMessage>{texts.trainingMediaDisconnected}</LiveMessage>
          )}

          <div className="ks-form-actions">
            {!channelOpen ? (
              <Button
                type="button"
                variant="primary"
                onClick={() => void handleOpenChannel()}
                disabled={busy !== null || !available}
              >
                {busy === 'open' ? texts.trainingMediaOpening : texts.trainingMediaChannelOpenButton}
              </Button>
            ) : (
              <Button
                type="button"
                variant="secondary"
                onClick={() => void handleCloseChannel()}
                disabled={busy !== null}
              >
                {busy === 'close' ? texts.trainingMediaClosing : texts.trainingMediaChannelCloseButton}
              </Button>
            )}
          </div>

          {channelOpen && available && (
            <div className="ks-media-controls" data-testid="trainer-media-controls">
              <div>
                <Button
                  type="button"
                  variant="secondary"
                  onClick={() => void handleToggleSource('camera')}
                  disabled={busy !== null}
                  aria-pressed={published.has('camera')}
                >
                  {published.has('camera')
                    ? texts.trainingMediaCameraButtonOff
                    : texts.trainingMediaCameraButtonOn}
                </Button>{' '}
                <span data-testid="trainer-camera-status">
                  {published.has('camera')
                    ? texts.trainingMediaCameraOn
                    : texts.trainingMediaCameraOff}
                </span>
              </div>
              <div>
                <Button
                  type="button"
                  variant="secondary"
                  onClick={() => void handleToggleSource('microphone')}
                  disabled={busy !== null}
                  aria-pressed={published.has('microphone')}
                >
                  {published.has('microphone')
                    ? texts.trainingMediaMicrophoneButtonOff
                    : texts.trainingMediaMicrophoneButtonOn}
                </Button>{' '}
                <span data-testid="trainer-microphone-status">
                  {published.has('microphone')
                    ? texts.trainingMediaMicrophoneOn
                    : texts.trainingMediaMicrophoneOff}
                </span>
              </div>
              {consentError && (
                <Notice variant="error">
                  <span>
                    {consentError === 'camera'
                      ? texts.trainingMediaConsentCamera
                      : texts.trainingMediaConsentMicrophone}
                  </span>{' '}
                  <a href="/consent">{texts.trainingMediaConsentLink}</a>
                </Notice>
              )}
              <VideoPreview
                track={localVideo}
                label={texts.trainingMediaLocalPreviewHeading}
                testId="trainer-local-preview"
              />
            </div>
          )}

          {channelOpen && (
            <div className="ks-media-floor">
              <h4>{texts.trainingMediaPendingRequestsHeading}</h4>
              {current.pendingRequests.length === 0 ? (
                <p>{texts.trainingMediaNoPendingRequests}</p>
              ) : (
                <ul className="ks-participant-list" data-testid="pending-floor-list">
                  {current.pendingRequests.map((person) => (
                    <li key={person.userId}>
                      {person.displayName}{' '}
                      <Button
                        type="button"
                        variant="primary"
                        onClick={() => void handleFloor('grant', person.userId)}
                        disabled={busy !== null}
                      >
                        {texts.trainingMediaGrantButton}
                      </Button>
                    </li>
                  ))}
                </ul>
              )}

              <h4>{texts.trainingMediaGrantedHeading}</h4>
              {current.grantedParticipants.length === 0 ? (
                <p>{texts.trainingMediaNoGranted}</p>
              ) : (
                <ul className="ks-participant-list" data-testid="granted-floor-list">
                  {current.grantedParticipants.map((person) => (
                    <li key={person.userId} data-testid={`granted-floor-${person.userId}`}>
                      {person.displayName}{' '}
                      <Button
                        type="button"
                        variant="secondary"
                        onClick={() => void handleFloor('revoke', person.userId)}
                        disabled={busy !== null}
                      >
                        {texts.trainingMediaRevokeButton}
                      </Button>
                      <VideoPreview
                        track={floorTracks[person.userId]?.video}
                        label={`${texts.trainingMediaParticipantPreviewHeading}: ${person.displayName}`}
                        testId={`floor-video-${person.userId}`}
                      />
                      <AudioPlayback
                        track={floorTracks[person.userId]?.audio}
                        label={`${texts.trainingMediaParticipantPreviewHeading}: ${person.displayName}`}
                        testId={`floor-audio-${person.userId}`}
                      />
                    </li>
                  ))}
                </ul>
              )}
            </div>
          )}
        </>
      ) : null}
    </section>
  );
}
