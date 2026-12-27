import { useEffect, useState } from 'react';
import { texts } from '../../shared/texts';
import { LiveMessage } from '../../shared/ui';

type HealthViewState =
  | { kind: 'loading' }
  | { kind: 'healthy'; timestampUtc?: string | null }
  | { kind: 'error'; message: string };

const istanbulFormatter = new Intl.DateTimeFormat('tr-TR', {
  timeZone: 'Europe/Istanbul',
  dateStyle: 'short',
  timeStyle: 'short'
});

function formatIstanbulTimestamp(timestampUtc: unknown): string | null {
  if (typeof timestampUtc !== 'string' || timestampUtc.trim() === '') {
    return null;
  }

  const date = new Date(timestampUtc);
  if (Number.isNaN(date.getTime())) {
    return null;
  }

  return istanbulFormatter.format(date);
}

export function HealthIndicator() {
  const [state, setState] = useState<HealthViewState>({ kind: 'loading' });
  const lastCheck = state.kind === 'healthy' ? formatIstanbulTimestamp(state.timestampUtc) : null;

  useEffect(() => {
    let active = true;

    async function loadHealth() {
      try {
        const response = await fetch('/api/health');
        if (!active) return;

        if (response.ok) {
          const data = (await response.json()) as { timestampUtc?: string | null };
          if (!active) return;
          setState({ kind: 'healthy', timestampUtc: data.timestampUtc });
          return;
        }

        setState({ kind: 'error', message: texts.healthUnavailable });
      } catch {
        if (!active) return;
        setState({ kind: 'error', message: texts.networkError });
      }
    }

    void loadHealth();
    return () => {
      active = false;
    };
  }, []);

  return (
    <>
      {state.kind === 'loading' && <LiveMessage>{texts.healthLoading}</LiveMessage>}

      {state.kind === 'healthy' && (
        <LiveMessage as="section">
          <p>
            <strong>{texts.healthReady}</strong>
          </p>
          {lastCheck && <p>Son kontrol: {lastCheck}</p>}
        </LiveMessage>
      )}

      {state.kind === 'error' && (
        <LiveMessage tone="alert" style={{ color: 'var(--ks-color-feedback-error)', fontWeight: 'var(--ks-font-weight-semibold)' }}>
          {state.message}
        </LiveMessage>
      )}
    </>
  );
}
