import { useEffect, useState } from 'react';
import { texts } from '../../shared/texts';

type HealthViewState =
  | { kind: 'loading' }
  | { kind: 'healthy'; timestampUtc?: string }
  | { kind: 'error'; message: string };

export function HealthIndicator() {
  const [state, setState] = useState<HealthViewState>({ kind: 'loading' });

  useEffect(() => {
    let active = true;

    async function loadHealth() {
      try {
        const response = await fetch('/api/health');
        if (!active) return;

        if (response.ok) {
          const data = (await response.json()) as { timestampUtc?: string };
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
      {state.kind === 'loading' && <p role="status">{texts.healthLoading}</p>}

      {state.kind === 'healthy' && (
        <section role="status" aria-live="polite">
          <p>
            <strong>{texts.healthReady}</strong>
          </p>
          {state.timestampUtc && <p>Son kontrol (UTC): {state.timestampUtc}</p>}
        </section>
      )}

      {state.kind === 'error' && (
        <p role="alert" style={{ color: '#991b1b', fontWeight: 600 }}>
          {state.message}
        </p>
      )}
    </>
  );
}
