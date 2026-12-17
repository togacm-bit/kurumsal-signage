import { useEffect, useState } from 'react';
import {
  fetchSignageScreen,
  type SignageScreenContent,
  type SignageScreenState
} from '../../shared/api/client';
import { texts } from '../../shared/texts';
import { WeatherWidget } from './WeatherWidget';

/** Dakikalık ekran yenileme (plan 0003 R-1): yeni takvim gününde sayaç kendiliğinden güncellenir. */
const SCREEN_REFRESH_INTERVAL_MS = 60_000;
const CLOCK_TICK_MS = 1_000;

function useOrientation(): 'landscape' | 'portrait' {
  const query = '(orientation: portrait)';
  const [orientation, setOrientation] = useState<'landscape' | 'portrait'>(() =>
    typeof window.matchMedia === 'function' && window.matchMedia(query).matches
      ? 'portrait'
      : 'landscape'
  );

  useEffect(() => {
    if (typeof window.matchMedia !== 'function') {
      return;
    }

    const media = window.matchMedia(query);
    const listener = (event: MediaQueryListEvent) =>
      setOrientation(event.matches ? 'portrait' : 'landscape');
    media.addEventListener('change', listener);
    return () => media.removeEventListener('change', listener);
  }, []);

  return orientation;
}

function useIstanbulClock(): string {
  const [now, setNow] = useState(() => Date.now());

  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), CLOCK_TICK_MS);
    return () => window.clearInterval(timer);
  }, []);

  return new Intl.DateTimeFormat('tr-TR', {
    timeZone: 'Europe/Istanbul',
    hour: '2-digit',
    minute: '2-digit'
  }).format(now);
}

export function SignageScreenPage() {
  const [screen, setScreen] = useState<SignageScreenState | null>(null);
  const [failed, setFailed] = useState(false);
  const [failedContentIds, setFailedContentIds] = useState<ReadonlySet<string>>(() => new Set());
  const [currentContentId, setCurrentContentId] = useState<string | null>(null);
  const orientation = useOrientation();
  const clock = useIstanbulClock();

  useEffect(() => {
    let cancelled = false;

    async function load() {
      try {
        const state = await fetchSignageScreen();
        if (!cancelled) {
          setScreen(state);
          setFailed(false);
          // Her başarılı poll yeniden denemeye izin verir (plan 0006 A-6).
          setFailedContentIds(new Set());
        }
      } catch {
        if (!cancelled) {
          setFailed(true);
        }
      }
    }

    void load();
    // Zamanlayıcı unmount'ta temizlenir — 7/24 açık ekranlarda bellek şişmesin
    // (docs/conventions.md, Known traps; plan 0003 I-6).
    const timer = window.setInterval(load, SCREEN_REFRESH_INTERVAL_MS);
    return () => {
      cancelled = true;
      window.clearInterval(timer);
    };
  }, []);

  const contents = screen?.contents ?? [];
  const playable = contents.filter((content) => !failedContentIds.has(content.id));
  const playableSignature = playable.map((content) => content.id).join(',');
  const current =
    playable.find((content) => content.id === currentContentId) ?? playable[0] ?? null;
  const currentId = current?.id ?? null;
  const currentDuration = current?.durationSeconds ?? 0;

  // Rotasyon yalnız oynatılabilir liste değiştiğinde ilerler; aynı imzayla gelen 60 sn poll
  // timer'ı başa almaz (plan 0006 R-4). Süre dolunca sıradaki içeriğe geçilir.
  useEffect(() => {
    if (currentId === null || playable.length <= 1) {
      return;
    }

    const ids = playableSignature.split(',');
    const timer = window.setTimeout(() => {
      setCurrentContentId((previous) => {
        const position = ids.indexOf(previous ?? currentId);
        return ids[(position + 1) % ids.length];
      });
    }, currentDuration * 1000);

    return () => window.clearTimeout(timer);
    // eslint-disable-next-line react-hooks/exhaustive-deps -- yalnız içerik/süre değişimi timer'ı sıfırlar
  }, [currentId, currentDuration, playableSignature]);

  function handleMediaError(contentId: string) {
    if (failedContentIds.has(contentId)) {
      return;
    }

    const nextFailed = new Set(failedContentIds);
    nextFailed.add(contentId);
    setFailedContentIds(nextFailed);

    const failedPosition = contents.findIndex((content) => content.id === contentId);
    for (let step = 1; step <= contents.length; step += 1) {
      const candidate = contents[(failedPosition + step) % contents.length];
      if (!nextFailed.has(candidate.id)) {
        setCurrentContentId(candidate.id);
        return;
      }
    }
    // Oynatılabilir içerik kalmadı: fallback bilgi metni gösterilir.
  }

  function renderContent(content: SignageScreenContent) {
    switch (content.type) {
      case 'Text':
        return (
          <div style={{ textAlign: 'center' }}>
            <h2 style={{ fontSize: '2rem', marginBottom: '1rem' }}>{content.title}</h2>
            <p style={{ fontSize: '1.75rem', whiteSpace: 'pre-wrap' }}>{content.body}</p>
          </div>
        );
      case 'Slide':
        return (
          <div style={{ textAlign: 'center' }}>
            <h2 style={{ fontSize: '2rem', marginBottom: '1rem' }}>{content.title}</h2>
            <p style={{ fontSize: '1.5rem', whiteSpace: 'pre-wrap' }}>{content.body}</p>
            {content.mediaUrl && (
              <img
                src={content.mediaUrl}
                alt={content.title}
                onError={() => handleMediaError(content.id)}
                style={{ maxWidth: '100%', maxHeight: '60vh', objectFit: 'contain' }}
              />
            )}
          </div>
        );
      case 'Image':
        return (
          <figure style={{ margin: 0, textAlign: 'center' }}>
            <img
              src={content.mediaUrl ?? undefined}
              alt={content.title}
              onError={() => handleMediaError(content.id)}
              style={{ maxWidth: '100%', maxHeight: '80vh', objectFit: 'contain' }}
            />
            <figcaption style={{ fontSize: '1.5rem', marginTop: '0.75rem' }}>
              {content.title}
            </figcaption>
          </figure>
        );
      case 'Video':
        return (
          <figure style={{ margin: 0, textAlign: 'center' }}>
            <video
              src={content.mediaUrl ?? undefined}
              aria-label={content.title}
              muted
              autoPlay
              playsInline
              onError={() => handleMediaError(content.id)}
              style={{ maxWidth: '100%', maxHeight: '80vh' }}
            />
            <figcaption style={{ fontSize: '1.5rem', marginTop: '0.75rem' }}>
              {content.title}
            </figcaption>
          </figure>
        );
      case 'Pdf':
        // Aynı origin'den servis edilen doğrulanmış PDF: tarayıcı görüntüleyicisi sandbox'ta
        // çalışmadığı için sandbox'sız same-origin iframe kullanılır (plan 0006 A-7).
        return (
          <div style={{ width: '100%' }}>
            <h2 style={{ fontSize: '2rem', marginBottom: '0.75rem' }}>{content.title}</h2>
            <iframe
              src={content.mediaUrl ?? undefined}
              title={content.title}
              style={{ width: '100%', height: '75vh', border: 0 }}
            />
          </div>
        );
      case 'WebPage':
        return (
          <div style={{ width: '100%' }}>
            <h2 style={{ fontSize: '2rem', marginBottom: '0.75rem' }}>{content.title}</h2>
            <iframe
              src={content.url ?? undefined}
              title={content.title}
              sandbox=""
              referrerPolicy="no-referrer"
              style={{ width: '100%', height: '75vh', border: 0 }}
            />
          </div>
        );
      default:
        return null;
    }
  }

  return (
    <main
      data-orientation={orientation}
      style={{
        display: 'grid',
        gridTemplateColumns: orientation === 'portrait' ? '1fr' : '16rem 1fr',
        gridTemplateRows: orientation === 'portrait' ? 'auto 1fr' : '1fr',
        minHeight: '100vh',
        margin: 0,
        color: '#111827',
        fontFamily: 'system-ui, sans-serif'
      }}
    >
      <aside
        aria-label="Ekran kenar alanı"
        style={{
          display: 'flex',
          flexDirection: 'column',
          gap: '2rem',
          padding: '2rem',
          backgroundColor: '#f3f4f6'
        }}
      >
        <div aria-label="Kazasız gün sayacı">
          {screen === null ? (
            <p role="status">{texts.loading}</p>
          ) : screen.counterConfigured ? (
            <>
              <div style={{ fontSize: '4rem', fontWeight: 700 }} data-testid="days-without-accident">
                {screen.daysWithoutAccident}
              </div>
              <div>{texts.signageDaysWithoutAccident}</div>
            </>
          ) : (
            <p>{texts.signageCounterUnconfigured}</p>
          )}
        </div>
        <div aria-label={texts.signageClockLabel} style={{ fontSize: '2rem' }} data-testid="screen-clock">
          {clock}
        </div>
        <WeatherWidget weather={screen?.weather ?? null} />
      </aside>
      <section
        aria-label="Ekran bilgi metni"
        style={{ display: 'grid', placeItems: 'center', padding: '2rem' }}
      >
        {failed && (
          <p role="alert" style={{ alignSelf: 'start' }}>
            {texts.signageLoadError}
          </p>
        )}
        {current ? (
          renderContent(current)
        ) : (
          <p style={{ fontSize: '1.5rem', whiteSpace: 'pre-wrap' }}>{screen?.infoText ?? ''}</p>
        )}
      </section>
    </main>
  );
}
