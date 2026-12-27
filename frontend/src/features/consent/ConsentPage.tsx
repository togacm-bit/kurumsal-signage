import { useEffect, useState } from 'react';
import {
  ApiError,
  fetchMyConsent,
  submitConsentEvent,
  type ConsentEvent,
  type ConsentType,
  type MyConsentItem
} from '../../shared/api/client';
import { texts } from '../../shared/texts';
import { LiveMessage } from '../../shared/ui';

function messageOf(error: unknown, fallback: string): string {
  // 4xx iş kuralı hatalarında sunucunun Türkçe başlığı korunur; 500/network için Türkçe fallback.
  return error instanceof ApiError && error.status < 500 && error.title ? error.title : fallback;
}

/**
 * Açık rıza ekranı (spec 0017 R-1..R-3, R-7): `Yönetici`, `İSG Sorumlusu` ve `Katılımcı` kendi
 * Ses ve Görüntü rıza durumlarını görür, ayrı ayrı verir veya geri çeker. Yetki kapısı rol/rota ve
 * sunucu tarafında zorlanır; sayfa 403 durumunda "Yetkiniz yok" gösterir.
 */
export function ConsentPage() {
  const [loadState, setLoadState] = useState<'loading' | 'ready' | 'error'>('loading');
  const [forbidden, setForbidden] = useState(false);
  const [items, setItems] = useState<MyConsentItem[]>([]);
  const [pendingType, setPendingType] = useState<ConsentType | null>(null);
  const [statusMessage, setStatusMessage] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    void (async () => {
      try {
        const response = await fetchMyConsent();
        if (!cancelled) {
          setItems(response.items);
          setLoadState('ready');
        }
      } catch (caught) {
        if (cancelled) {
          return;
        }

        if (caught instanceof ApiError && caught.status === 403) {
          setForbidden(true);
          setLoadState('ready');
          return;
        }

        setError(messageOf(caught, texts.consentLoadError));
        setLoadState('error');
      }
    })();

    return () => {
      cancelled = true;
    };
  }, []);

  async function handleAction(item: MyConsentItem) {
    const event: ConsentEvent = item.status === 'granted' ? 'withdrawn' : 'granted';
    setPendingType(item.type);
    setStatusMessage(null);
    setError(null);

    try {
      const updated = await submitConsentEvent(item.type, event);
      setItems(updated.items);
      setStatusMessage(
        event === 'granted' ? texts.consentGrantSuccess : texts.consentWithdrawSuccess
      );
    } catch (caught) {
      if (caught instanceof ApiError && caught.status === 403) {
        setForbidden(true);
        return;
      }

      setError(messageOf(caught, texts.consentActionError));
    } finally {
      setPendingType(null);
    }
  }

  if (forbidden) {
    return (
      <main style={{ fontFamily: 'var(--ks-font-family)', maxWidth: '42rem', margin: '3rem auto', padding: '0 1rem' }}>
        <h1>{texts.noPermissionTitle}</h1>
        <p>{texts.noPermissionMessage}</p>
      </main>
    );
  }

  if (loadState === 'loading') {
    return (
      <main style={{ fontFamily: 'var(--ks-font-family)', maxWidth: '42rem', margin: '3rem auto', padding: '0 1rem' }}>
        <h1>{texts.consentTitle}</h1>
        <LiveMessage>{texts.loading}</LiveMessage>
      </main>
    );
  }

  if (loadState === 'error') {
    return (
      <main style={{ fontFamily: 'var(--ks-font-family)', maxWidth: '42rem', margin: '3rem auto', padding: '0 1rem' }}>
        <h1>{texts.consentTitle}</h1>
        <LiveMessage tone="alert" style={{ color: 'var(--ks-color-feedback-error)', fontWeight: 'var(--ks-font-weight-semibold)' }}>
          {error}
        </LiveMessage>
      </main>
    );
  }

  return (
    <main style={{ fontFamily: 'var(--ks-font-family)', maxWidth: '42rem', margin: '3rem auto', padding: '0 1rem' }}>
      <h1>{texts.consentTitle}</h1>
      <p>{texts.consentSubtitle}</p>

      {error && (
        <LiveMessage tone="alert" style={{ color: 'var(--ks-color-feedback-error)', fontWeight: 'var(--ks-font-weight-semibold)' }}>
          {error}
        </LiveMessage>
      )}
      {statusMessage && <LiveMessage>{statusMessage}</LiveMessage>}

      {items.map((item) => (
        <section key={item.type} aria-labelledby={`consent-${item.type}-title`} style={{ overflowWrap: 'anywhere' }}>
          <h2 id={`consent-${item.type}-title`}>{item.typeLabel}</h2>
          <p>{texts.consentVersionLabel.replace('{version}', item.textVersion)}</p>
          <p>{item.text}</p>
          <p>{item.statusLabel}</p>
          <button
            type="button"
            disabled={pendingType !== null}
            onClick={() => void handleAction(item)}
          >
            {item.status === 'granted' ? texts.consentWithdrawButton : texts.consentGrantButton}
          </button>
        </section>
      ))}
    </main>
  );
}
