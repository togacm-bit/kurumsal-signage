import { useEffect, useState } from 'react';
import { fetchSignageScreen, type SignageScreenState } from '../../shared/api/client';
import { texts } from '../../shared/texts';
import { WeatherWidget, type WeatherData } from './WeatherWidget';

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

export function SignageScreenPage({ weather = null }: { weather?: WeatherData | null }) {
  const [screen, setScreen] = useState<SignageScreenState | null>(null);
  const [failed, setFailed] = useState(false);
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
        <WeatherWidget weather={weather} />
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
        <p style={{ fontSize: '1.5rem', whiteSpace: 'pre-wrap' }}>{screen?.infoText ?? ''}</p>
      </section>
    </main>
  );
}
