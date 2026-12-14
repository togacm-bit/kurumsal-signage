import { useEffect, useState } from 'react';

type HealthViewState =
  | { kind: 'loading' }
  | { kind: 'healthy'; timestampUtc?: string }
  | { kind: 'error'; message: string };

export function HealthStatusPage() {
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

        setState({
          kind: 'error',
          message: 'Sistem geçici olarak kullanılamıyor. Veri deposuna erişilemiyor.',
        });
      } catch {
        if (!active) return;
        setState({
          kind: 'error',
          message: 'Sunucuya bağlanılamıyor. Lütfen ağ bağlantısını kontrol edin.',
        });
      }
    }

    void loadHealth();
    return () => {
      active = false;
    };
  }, []);

  return (
    <main style={{ fontFamily: 'system-ui, sans-serif', maxWidth: '42rem', margin: '3rem auto', padding: '0 1rem', color: '#111827' }}>
      <h1>Kurumsal Dijital Signage ve İSG Eğitim Uygulaması</h1>

      {state.kind === 'loading' && (
        <p role="status">Sistem durumu kontrol ediliyor, yükleniyor...</p>
      )}

      {state.kind === 'healthy' && (
        <section role="status" aria-live="polite">
          <p>
            <strong>Sistem Hazır</strong>
          </p>
          {state.timestampUtc && (
            <p>Son kontrol (UTC): {state.timestampUtc}</p>
          )}
        </section>
      )}

      {state.kind === 'error' && (
        <p role="alert" style={{ color: '#991b1b', fontWeight: 600 }}>
          {state.message}
        </p>
      )}
    </main>
  );
}
