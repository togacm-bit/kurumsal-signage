import { useCallback, useEffect, useRef, useState } from 'react';
import {
  ApiError,
  checkTrainingMediaConsent,
  fetchTrainingMediaCurrent,
  fetchTrainingMediaToken,
  requestTrainingFloor,
  withdrawTrainingFloor,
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

interface TrainingMediaParticipantPanelProps {
  sessionId: string | null;
  isJoined: boolean;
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

function VideoView({
  track,
  label,
  testId,
  muted = true
}: {
  track: MediaStreamTrack | null;
  label: string;
  testId: string;
  muted?: boolean;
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
      muted={muted}
      className="ks-media-video"
    />
  );
}

function TrainerAudio({ track }: { track: MediaStreamTrack | null }) {
  const ref = useRef<HTMLAudioElement>(null);
  const [blocked, setBlocked] = useState(false);

  const tryPlay = useCallback(async () => {
    const element = ref.current;
    if (!element) {
      return;
    }
    try {
      await element.play();
      setBlocked(false);
    } catch {
      setBlocked(true);
    }
  }, []);

  useEffect(() => {
    const element = ref.current;
    if (!element) {
      return;
    }
    element.srcObject = track ? typeof MediaStream !== 'undefined' ? new MediaStream([track]) : null : null;
    if (track) {
      void tryPlay();
    } else {
      setBlocked(false);
    }
  }, [track, tryPlay]);

  if (!track) {
    return null;
  }

  return (
    <div>
      <audio ref={ref} data-testid="participant-trainer-audio" autoPlay className="ks-media-audio" />
      {blocked && (
        <div>
          <p>{texts.trainingMediaAudioBlockedHint}</p>
          <Button type="button" variant="secondary" onClick={() => void tryPlay()}>
            {texts.trainingMediaEnableAudioButton}
          </Button>
        </div>
      )}
    </div>
  );
}

export function TrainingMediaParticipantPanel({
  sessionId,
  isJoined,
  mediaSignal
}: TrainingMediaParticipantPanelProps) {
  const [current, setCurrent] = useState<TrainingMediaCurrent | null>(null);
  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const [consentError, setConsentError] = useState<TrainingMediaSource | null>(null);
  const [deviceError, setDeviceError] = useState<string | null>(null);
  const [connectionStatus, setConnectionStatus] = useState<MediaConnectionStatus>('disconnected');
  const [floorStatus, setFloorStatus] = useState<MediaConnectionStatus>('disconnected');
  const [published, setPublished] = useState<ReadonlySet<TrainingMediaSource>>(() => new Set());
  const [trainerVideo, setTrainerVideo] = useState<MediaStreamTrack | null>(null);
  const [trainerAudio, setTrainerAudio] = useState<MediaStreamTrack | null>(null);
  const [localVideo, setLocalVideo] = useState<MediaStreamTrack | null>(null);
  const [floorMessage, setFloorMessage] = useState<string | null>(null);

  const adapterRef = useRef<MediaAdapter | null>(null);
  const desiredRef = useRef<Set<TrainingMediaSource>>(new Set());
  const previousFloorRef = useRef<string>('none');
  const selfWithdrawRef = useRef(false);
  const mountedRef = useRef(true);
  const conflictKeysRef = useRef<Set<string>>(new Set());
  const retryCountsRef = useRef<Record<string, number>>({});
  const [retryTick, setRetryTick] = useState(0);

  const closeAllMedia = useCallback(() => {
    desiredRef.current.clear();
    setPublished(new Set());
    setTrainerVideo(null);
    setTrainerAudio(null);
    setLocalVideo(null);
    setConnectionStatus('disconnected');
    setFloorStatus('disconnected');
    const adapter = adapterRef.current;
    if (adapter) {
      void adapter.closeAll();
    }
  }, []);

  useEffect(() => {
    mountedRef.current = true;
    const adapter = createMediaAdapter({
      requestToken: fetchTrainingMediaToken,
      onRemoteTrack: (event) => {
        if (event.key !== 'main') {
          return;
        }
        if (event.kind === 'video') {
          setTrainerVideo(event.track);
        } else {
          setTrainerAudio(event.track);
        }
      },
      onRemoteTrackRemoved: (event) => {
        if (event.key !== 'main') {
          return;
        }
        if (event.kind === 'video') {
          setTrainerVideo(null);
        } else {
          setTrainerAudio(null);
        }
      },
      onLocalTrack: (event) => {
        if (event.key !== 'floor') {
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
      onState: (event) => {
        if (event.status === 'connected') {
          conflictKeysRef.current.delete(event.key);
          delete retryCountsRef.current[event.key];
        }
        if (event.key === 'main') {
          setConnectionStatus(event.status);
        } else if (event.key === 'floor') {
          setFloorStatus(event.status);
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
      setLoadError(null);
      const adapter = adapterRef.current;
      if (refreshMedia && result.channelOpen && result.mediaAvailable && isJoined && adapter) {
        conflictKeysRef.current.clear();
        retryCountsRef.current = {};
        setRetryTick((value) => value + 1);
        if (result.floorStatus !== 'granted' && adapter.isOpen('floor')) {
          await adapter.close('floor');
          desiredRef.current.clear();
          setPublished(new Set());
          setLocalVideo(null);
          setFloorStatus('disconnected');
        }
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
  }, [isJoined]);

  useEffect(() => {
    void load(false);
  }, [sessionId, load]);

  useEffect(() => {
    if (mediaSignal === 0) {
      return;
    }
    void load(true);
  }, [mediaSignal, load]);

  useEffect(() => {
    const adapter = adapterRef.current;
    if (!adapter) {
      return;
    }
    if (!isJoined || !current?.channelOpen || !current.mediaAvailable) {
      closeAllMedia();
      setFloorMessage(null);
      previousFloorRef.current = current?.floorStatus ?? 'none';
      if (!current?.channelOpen) {
        setDeviceError(null);
      }
      return;
    }

    if (!adapter.isOpen('main')) {
      void adapter.open('main', { room: 'main', publishSources: [] });
    }

    if (current.floorStatus === 'granted' && (current.consents.audio || current.consents.video)) {
      if (!adapter.isOpen('floor')) {
        void adapter.open('floor', {
          room: 'floor',
          publishSources: [...desiredRef.current]
        });
      }
    } else {
      if (adapter.isOpen('floor')) {
        void adapter.close('floor');
      }
      desiredRef.current.clear();
      setPublished(new Set());
      setLocalVideo(null);
      setFloorStatus('disconnected');
    }
  }, [
    isJoined,
    current?.channelOpen,
    current?.mediaAvailable,
    current?.floorStatus,
    current?.consents.audio,
    current?.consents.video,
    closeAllMedia
  ]);

  useEffect(() => {
    const adapter = adapterRef.current;
    if (!adapter || !isJoined || !current?.channelOpen || !current.mediaAvailable) {
      return;
    }
    const consentGranted = current.consents.audio || current.consents.video;
    let retryKey: 'main' | 'floor' | null = null;
    if (connectionStatus === 'disconnected' && !conflictKeysRef.current.has('main')) {
      retryKey = 'main';
    } else if (
      current.floorStatus === 'granted' &&
      consentGranted &&
      floorStatus === 'disconnected' &&
      !conflictKeysRef.current.has('floor')
    ) {
      retryKey = 'floor';
    }
    if (!retryKey) {
      return;
    }
    const key = retryKey;
    const attempt = retryCountsRef.current[key] ?? 0;
    if (attempt >= 3) {
      return;
    }
    const timer = setTimeout(() => {
      retryCountsRef.current[key] = attempt + 1;
      setRetryTick((value) => value + 1);
      if (key === 'main') {
        if (adapter.isOpen('main')) {
          void adapter.refresh('main');
        } else {
          void adapter.open('main', { room: 'main', publishSources: [] });
        }
      } else if (adapter.isOpen('floor')) {
        void adapter.refresh('floor');
      } else {
        void adapter.open('floor', {
          room: 'floor',
          publishSources: [...desiredRef.current]
        });
      }
    }, 3000 * 2 ** attempt);
    return () => clearTimeout(timer);
  }, [
    connectionStatus,
    floorStatus,
    isJoined,
    current?.channelOpen,
    current?.mediaAvailable,
    current?.floorStatus,
    current?.consents.audio,
    current?.consents.video,
    retryTick
  ]);

  useEffect(() => {
    const status = current?.floorStatus ?? 'none';
    const previous = previousFloorRef.current;
    if (previous === 'granted' && status !== 'granted' && current?.channelOpen) {
      setFloorMessage(
        selfWithdrawRef.current ? texts.trainingMediaFloorLeft : texts.trainingMediaFloorRevoked
      );
    } else if (status === 'pending' && previous !== 'pending') {
      selfWithdrawRef.current = false;
      setFloorMessage(null);
    } else if (status === 'granted') {
      selfWithdrawRef.current = false;
      setFloorMessage(null);
    }
    previousFloorRef.current = status;
  }, [current?.floorStatus, current?.channelOpen]);

  async function handleRequestFloor() {
    setActionError(null);
    setBusy('request');
    try {
      const result = await requestTrainingFloor();
      selfWithdrawRef.current = false;
      setCurrent(result);
    } catch (caught) {
      setActionError(messageOf(caught));
    } finally {
      setBusy(null);
    }
  }

  async function handleWithdrawFloor() {
    setActionError(null);
    setBusy('withdraw');
    try {
      selfWithdrawRef.current = true;
      const result = await withdrawTrainingFloor();
      closeAllMedia();
      setCurrent(result);
    } catch (caught) {
      setActionError(messageOf(caught));
    } finally {
      setBusy(null);
    }
  }

  async function handleToggleSource(source: TrainingMediaSource) {
    if (!current?.channelOpen || !current.mediaAvailable || current.floorStatus !== 'granted') {
      return;
    }
    setActionError(null);
    setDeviceError(null);

    if (desiredRef.current.has(source)) {
      desiredRef.current.delete(source);
      setConsentError(null);
      const adapter = adapterRef.current;
      if (adapter?.isOpen('floor')) {
        await adapter.setSources('floor', [...desiredRef.current]);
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
        if (adapter.isOpen('floor')) {
          await adapter.setSources('floor', [...desiredRef.current]);
        } else {
          await adapter.open('floor', {
            room: 'floor',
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

  const channelOpen = current?.channelOpen === true;
  const available = current?.mediaAvailable === true;
  const status = current?.floorStatus ?? 'none';
  const reconnecting =
    connectionStatus === 'reconnecting' || floorStatus === 'reconnecting';

  return (
    <section
      className="ks-panel ks-media-panel"
      aria-labelledby="participant-media-heading"
      data-testid="training-media-participant"
    >
      <h3 id="participant-media-heading" className="ks-board-section__title">
        {texts.trainingMediaHeading}
      </h3>
      {loadError && <Notice variant="error">{loadError}</Notice>}
      {loading && !current ? (
        <LiveMessage>{texts.loading}</LiveMessage>
      ) : current ? (
        <>
          <LiveMessage as="p" data-testid="participant-media-channel-status">
            {channelOpen ? texts.trainingMediaChannelOpen : texts.trainingMediaChannelClosed}
          </LiveMessage>
          {!available && <Notice variant="warning">{texts.trainingMediaUnavailable}</Notice>}
          {actionError && <Notice variant="error">{actionError}</Notice>}
          {deviceError && <Notice variant="error">{deviceError}</Notice>}
          {reconnecting && <LiveMessage>{texts.trainingMediaReconnecting}</LiveMessage>}
          {connectionStatus === 'disconnected' && channelOpen && available && !deviceError && (
            <LiveMessage>{texts.trainingMediaDisconnected}</LiveMessage>
          )}

          {channelOpen && (
            <div className="ks-media-trainer" data-testid="participant-trainer-media">
              <h4>{texts.trainingMediaTrainerMediaHeading}</h4>
              {trainerVideo ? (
                <VideoView
                  track={trainerVideo}
                  label={texts.trainingMediaTrainerMediaHeading}
                  testId="participant-trainer-video"
                  muted={false}
                />
              ) : (
                <p>{texts.trainingMediaTrainerCameraAbsent}</p>
              )}
              {trainerAudio ? (
                <TrainerAudio track={trainerAudio} />
              ) : (
                <p>{texts.trainingMediaTrainerMicrophoneAbsent}</p>
              )}
            </div>
          )}

          {channelOpen && available && (
            <div className="ks-media-floor-actions">
              {status === 'none' && (
                <>
                  <LiveMessage as="p">{floorMessage ?? texts.trainingMediaFloorNone}</LiveMessage>
                  <Button
                    type="button"
                    variant="primary"
                    onClick={() => void handleRequestFloor()}
                    disabled={busy !== null}
                  >
                    {texts.trainingMediaRaiseHandButton}
                  </Button>
                </>
              )}
              {status === 'pending' && (
                <>
                  <LiveMessage>{texts.trainingMediaFloorPending}</LiveMessage>
                  <Button
                    type="button"
                    variant="secondary"
                    onClick={() => void handleWithdrawFloor()}
                    disabled={busy !== null}
                  >
                    {texts.trainingMediaWithdrawHandButton}
                  </Button>
                </>
              )}
              {status === 'granted' && (
                <>
                  <LiveMessage>{texts.trainingMediaFloorGranted}</LiveMessage>
                  <Button
                    type="button"
                    variant="secondary"
                    onClick={() => void handleWithdrawFloor()}
                    disabled={busy !== null}
                  >
                    {texts.trainingMediaWithdrawHandButton}
                  </Button>
                  <div className="ks-media-controls" data-testid="participant-media-controls">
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
                      <span data-testid="participant-camera-status">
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
                      <span data-testid="participant-microphone-status">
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
                    <VideoView
                      track={localVideo}
                      label={texts.trainingMediaLocalPreviewHeading}
                      testId="participant-local-preview"
                    />
                  </div>
                </>
              )}
            </div>
          )}
        </>
      ) : null}
    </section>
  );
}
