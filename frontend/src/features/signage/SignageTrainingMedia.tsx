import { useCallback, useEffect, useRef, useState } from 'react';
import type { SignageBroadcastMedia } from '../../shared/api/client';
import { createMediaAdapter, type MediaAdapter } from '../../shared/media/mediaAdapter';
import { texts } from '../../shared/texts';
import { Button, LiveMessage } from '../../shared/ui';

interface SignageTrainingMediaProps {
  media: SignageBroadcastMedia;
}

/**
 * Signage ekranında eğitmenin canlı görüntüsü/sesi (spec 0035 R-5). Yalnız eğitmen ana odasına
 * abone olur; katılımcı medyası, adı veya söz durumu bu bileşene hiçbir zaman ulaşmaz. Tarayıcı
 * sesi otomatik başlatamazsa görüntü sessiz başlar ve "Sesi aç" denetimi gösterilir.
 */
export function SignageTrainingMedia({ media }: SignageTrainingMediaProps) {
  const [videoTrack, setVideoTrack] = useState<MediaStreamTrack | null>(null);
  const [audioTrack, setAudioTrack] = useState<MediaStreamTrack | null>(null);
  const [audioBlocked, setAudioBlocked] = useState(false);
  const [connectionLost, setConnectionLost] = useState(false);
  const videoRef = useRef<HTMLVideoElement>(null);
  const audioRef = useRef<HTMLAudioElement>(null);
  const mediaRef = useRef(media);
  const adapterRef = useRef<MediaAdapter | null>(null);
  const connectionLostRef = useRef(false);
  const retryTimerRef = useRef<ReturnType<typeof setTimeout> | null>(null);

  useEffect(() => {
    mediaRef.current = media;
  }, [media]);

  useEffect(() => {
    let disposed = false;
    const clearRetry = () => {
      if (retryTimerRef.current !== null) {
        clearTimeout(retryTimerRef.current);
        retryTimerRef.current = null;
      }
    };
    const openSignage = () => {
      if (!disposed) {
        void adapter.open('signage', { room: 'main', publishSources: [] });
      }
    };
    const adapter = createMediaAdapter({
      requestToken: async () => {
        const latest = mediaRef.current;
        return {
          url: latest.url,
          room: latest.room,
          token: latest.token,
          expiresAtUtc: latest.expiresAtUtc
        };
      },
      onRemoteTrack: (event) => {
        if (event.key !== 'signage') {
          return;
        }
        if (event.kind === 'video') {
          setVideoTrack(event.track);
        } else {
          setAudioTrack(event.track);
        }
      },
      onRemoteTrackRemoved: (event) => {
        if (event.kind === 'video') {
          setVideoTrack(null);
        } else {
          setAudioTrack(null);
        }
      },
      onState: (event) => {
        if (event.key !== 'signage') {
          return;
        }
        const lost = event.status === 'disconnected';
        connectionLostRef.current = lost;
        setConnectionLost(lost);
        if (lost && !disposed) {
          clearRetry();
          retryTimerRef.current = setTimeout(openSignage, 2000);
        } else if (!lost) {
          clearRetry();
        }
      }
    });
    adapterRef.current = adapter;
    openSignage();
    return () => {
      disposed = true;
      clearRetry();
      void adapter.closeAll();
      adapterRef.current = null;
    };
  }, [media.url, media.room]);

  useEffect(() => {
    const adapter = adapterRef.current;
    if (!adapter || !connectionLostRef.current) {
      return;
    }
    if (retryTimerRef.current !== null) {
      clearTimeout(retryTimerRef.current);
      retryTimerRef.current = null;
    }
    void adapter.open('signage', { room: 'main', publishSources: [] });
  }, [media.token]);

  useEffect(() => {
    const element = videoRef.current;
    if (!element) {
      return;
    }
    element.srcObject = videoTrack ? typeof MediaStream !== 'undefined' ? new MediaStream([videoTrack]) : null : null;
  }, [videoTrack]);

  const tryPlayAudio = useCallback(async () => {
    const element = audioRef.current;
    if (!element) {
      return;
    }
    try {
      await element.play();
      setAudioBlocked(false);
    } catch {
      setAudioBlocked(true);
    }
  }, []);

  useEffect(() => {
    const element = audioRef.current;
    if (!element) {
      return;
    }
    element.srcObject = audioTrack ? typeof MediaStream !== 'undefined' ? new MediaStream([audioTrack]) : null : null;
    if (audioTrack) {
      void tryPlayAudio();
    } else {
      setAudioBlocked(false);
    }
  }, [audioTrack, tryPlayAudio]);

  return (
    <div data-testid="signage-trainer-media" className="ks-signage-media">
      <h3 className="ks-visually-hidden">{texts.trainingMediaSignageHeading}</h3>
      {connectionLost && (
        <LiveMessage tone="alert">{texts.trainingMediaConnectionError}</LiveMessage>
      )}
      {videoTrack && (
        <video
          ref={videoRef}
          data-testid="signage-trainer-video"
          aria-label={texts.trainingMediaSignageHeading}
          autoPlay
          playsInline
          muted
          className="ks-signage-media__video"
        />
      )}
      {audioTrack && (
        <audio
          ref={audioRef}
          data-testid="signage-trainer-audio"
          aria-label={texts.trainingMediaSignageHeading}
          autoPlay
          className="ks-signage-media__audio"
        />
      )}
      {audioTrack && audioBlocked && (
        <div className="ks-signage-media__audio-prompt">
          <p>{texts.trainingMediaAudioBlockedHint}</p>
          <Button
            type="button"
            variant="primary"
            onClick={() => void tryPlayAudio()}
          >
            {texts.trainingMediaEnableAudioButton}
          </Button>
        </div>
      )}
    </div>
  );
}
