import { useEffect, useState, type FormEvent } from 'react';
import {
  ApiError,
  cancelSignageAlert,
  fetchActiveSignageAlert,
  sendSignageAlert,
  type SignageAlertLevel,
  type SignageAlertView
} from '../../shared/api/client';
import { texts } from '../../shared/texts';

const levelOptions: { value: SignageAlertLevel; label: string }[] = [
  { value: 'Info', label: texts.alertLevelInfo },
  { value: 'Warning', label: texts.alertLevelWarning },
  { value: 'Critical', label: texts.alertLevelCritical }
];

const levelStyles: Record<SignageAlertLevel, { backgroundColor: string; color: string; border: string }> = {
  Info: { backgroundColor: '#dbeafe', color: '#1e3a8a', border: '#1d4ed8' },
  Warning: { backgroundColor: '#fef3c7', color: '#78350f', border: '#b45309' },
  Critical: { backgroundColor: '#fee2e2', color: '#7f1d1d', border: '#b91c1c' }
};

function levelLabel(level: SignageAlertLevel): string {
  return levelOptions.find((option) => option.value === level)?.label ?? level;
}

function messageOf(error: unknown): string {
  return error instanceof ApiError && error.title ? error.title : texts.requestFailed;
}

export function SignageAlertAdminPage() {
  const [activeAlert, setActiveAlert] = useState<SignageAlertView | null | undefined>(undefined);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [statusMessage, setStatusMessage] = useState<string | null>(null);
  const [remaining, setRemaining] = useState(0);

  const [level, setLevel] = useState<SignageAlertLevel>('Info');
  const [title, setTitle] = useState('');
  const [message, setMessage] = useState('');
  const [durationSeconds, setDurationSeconds] = useState('30');
  const [formError, setFormError] = useState<string | null>(null);
  const [sending, setSending] = useState(false);
  const [cancelling, setCancelling] = useState(false);

  useEffect(() => {
    void reload();
  }, []);

  async function reload() {
    try {
      const response = await fetchActiveSignageAlert();
      setActiveAlert(response.alert);
      setRemaining(response.alert?.remainingSeconds ?? 0);
      setLoadError(null);
    } catch (caught) {
      setLoadError(messageOf(caught));
    }
  }

  // Aktif uyarı kartının kalan süresi her saniye azalır; 0'a düşünce aktif durum sunucudan tazelenir.
  useEffect(() => {
    if (!activeAlert) {
      return;
    }

    setRemaining(activeAlert.remainingSeconds);
    const timer = window.setInterval(() => {
      setRemaining((previous) => Math.max(0, previous - 1));
    }, 1000);
    return () => window.clearInterval(timer);
  }, [activeAlert]);

  useEffect(() => {
    if (activeAlert && remaining <= 0) {
      void reload();
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps -- yalnız sayaç sıfırlandığında tazelenir
  }, [remaining]);

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setFormError(null);
    setStatusMessage(null);

    const parsedDuration = Number(durationSeconds);
    if (!Number.isInteger(parsedDuration)) {
      setFormError(texts.alertDurationInvalid);
      return;
    }

    setSending(true);

    try {
      const saved = await sendSignageAlert({
        level,
        title,
        message,
        durationSeconds: parsedDuration
      });
      setActiveAlert(saved);
      setRemaining(saved.remainingSeconds);
      setStatusMessage(texts.alertSent);
      setTitle('');
      setMessage('');
    } catch (caught) {
      setFormError(messageOf(caught));
    } finally {
      setSending(false);
    }
  }

  async function handleCancel() {
    setLoadError(null);
    setStatusMessage(null);
    setCancelling(true);

    try {
      await cancelSignageAlert();
      setActiveAlert(null);
      setRemaining(0);
      setStatusMessage(texts.alertCancelled);
    } catch (caught) {
      setLoadError(messageOf(caught));
    } finally {
      setCancelling(false);
    }
  }

  return (
    <main style={{ fontFamily: 'system-ui, sans-serif', maxWidth: '48rem', margin: '3rem auto', padding: '0 1rem' }}>
      <h1>{texts.alertTitle}</h1>
      <p>{texts.alertSubtitle}</p>

      {loadError && (
        <p role="alert" style={{ color: '#991b1b', fontWeight: 600 }}>
          {loadError}
        </p>
      )}

      {statusMessage && (
        <p role="status" style={{ color: '#166534', fontWeight: 600 }}>
          {statusMessage}
        </p>
      )}

      <section aria-labelledby="active-alert-heading" style={{ marginBottom: '2rem' }}>
        <h2 id="active-alert-heading">{texts.alertActiveTitle}</h2>
        {activeAlert === undefined ? (
          !loadError && <p role="status">{texts.loading}</p>
        ) : activeAlert === null ? (
          <p>{texts.alertNoActive}</p>
        ) : (
          <div
            data-level={activeAlert.level}
            style={{
              border: `2px solid ${levelStyles[activeAlert.level].border}`,
              backgroundColor: levelStyles[activeAlert.level].backgroundColor,
              color: levelStyles[activeAlert.level].color,
              padding: '1rem',
              borderRadius: '0.5rem'
            }}
          >
            <p style={{ fontWeight: 700, margin: 0 }}>{levelLabel(activeAlert.level)}</p>
            <p style={{ fontWeight: 700, fontSize: '1.25rem', margin: '0.25rem 0' }}>
              {activeAlert.title}
            </p>
            <p style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{activeAlert.message}</p>
            <p>
              {texts.alertRemainingLabel}: <strong>{remaining}</strong>
            </p>
            <button type="button" onClick={() => void handleCancel()} disabled={cancelling}>
              {cancelling ? texts.alertCancelling : texts.alertCancel}
            </button>
          </div>
        )}
      </section>

      <section aria-labelledby="send-alert-heading">
        <h2 id="send-alert-heading">{texts.alertSend}</h2>
        {formError && (
          <p role="alert" style={{ color: '#991b1b', fontWeight: 600 }}>
            {formError}
          </p>
        )}
        <form onSubmit={handleSubmit} noValidate>
          <p>
            <label htmlFor="alert-level">{texts.alertLevel}</label>{' '}
            <select
              id="alert-level"
              value={level}
              onChange={(event) => setLevel(event.target.value as SignageAlertLevel)}
            >
              {levelOptions.map((option) => (
                <option key={option.value} value={option.value}>
                  {option.label}
                </option>
              ))}
            </select>
          </p>
          <p>
            <label htmlFor="alert-title">{texts.alertTitleField}</label>{' '}
            <input
              id="alert-title"
              value={title}
              required
              onChange={(event) => setTitle(event.target.value)}
            />
          </p>
          <p>
            <label htmlFor="alert-message">{texts.alertMessageField}</label>{' '}
            <textarea
              id="alert-message"
              rows={3}
              value={message}
              required
              onChange={(event) => setMessage(event.target.value)}
            />
          </p>
          <p>
            <label htmlFor="alert-duration">{texts.alertDurationField}</label>{' '}
            <input
              id="alert-duration"
              type="number"
              min={10}
              max={300}
              value={durationSeconds}
              onChange={(event) => setDurationSeconds(event.target.value)}
            />
          </p>
          <button type="submit" disabled={sending}>
            {sending ? texts.alertSending : texts.alertSend}
          </button>
        </form>
      </section>
    </main>
  );
}
