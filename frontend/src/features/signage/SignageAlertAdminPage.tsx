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
import { Button, FormField, LiveMessage, Notice, PageHeader, StatusBadge } from '../../shared/ui';

const levelOptions: { value: SignageAlertLevel; label: string }[] = [
  { value: 'Info', label: texts.alertLevelInfo },
  { value: 'Warning', label: texts.alertLevelWarning },
  { value: 'Critical', label: texts.alertLevelCritical }
];

const levelTones: Record<SignageAlertLevel, 'info' | 'warning' | 'critical'> = {
  Info: 'info',
  Warning: 'warning',
  Critical: 'critical'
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
    <main className="ks-board-page">
      <PageHeader title={texts.alertTitle} description={texts.alertSubtitle} />

      {loadError && <Notice variant="error">{loadError}</Notice>}
      {statusMessage && <Notice variant="success">{statusMessage}</Notice>}

      <section className="ks-panel" aria-labelledby="active-alert-heading">
        <h2 id="active-alert-heading" className="ks-board-section__title">
          {texts.alertActiveTitle}
        </h2>
        {activeAlert === undefined ? (
          !loadError && <LiveMessage>{texts.loading}</LiveMessage>
        ) : activeAlert === null ? (
          <p>{texts.alertNoActive}</p>
        ) : (
          <div className="ks-alert-card" data-level={activeAlert.level}>
            <StatusBadge tone={levelTones[activeAlert.level]}>
              {levelLabel(activeAlert.level)}
            </StatusBadge>
            <p className="ks-alert-card__title">{activeAlert.title}</p>
            <p className="ks-alert-card__message">{activeAlert.message}</p>
            <p>
              {texts.alertRemainingLabel}: <strong>{remaining}</strong>
            </p>
            <Button
              type="button"
              variant="danger"
              onClick={() => void handleCancel()}
              disabled={cancelling}
            >
              {cancelling ? texts.alertCancelling : texts.alertCancel}
            </Button>
          </div>
        )}
      </section>

      <section className="ks-panel" aria-labelledby="send-alert-heading">
        <h2 id="send-alert-heading" className="ks-board-section__title">
          {texts.alertSend}
        </h2>
        {formError && <Notice variant="error">{formError}</Notice>}
        <form onSubmit={handleSubmit} noValidate className="ks-form-grid">
          <div className="ks-field">
            <label className="ks-field__label" htmlFor="alert-level">
              {texts.alertLevel}
            </label>
            <select
              id="alert-level"
              className="ks-field__control"
              value={level}
              onChange={(event) => setLevel(event.target.value as SignageAlertLevel)}
            >
              {levelOptions.map((option) => (
                <option key={option.value} value={option.value}>
                  {option.label}
                </option>
              ))}
            </select>
          </div>
          <FormField
            id="alert-title"
            label={texts.alertTitleField}
            value={title}
            required
            onChange={setTitle}
          />
          <div className="ks-field--full">
            <FormField
              id="alert-message"
              label={texts.alertMessageField}
              value={message}
              multiline
              rows={3}
              required
              onChange={setMessage}
            />
          </div>
          <FormField
            id="alert-duration"
            label={texts.alertDurationField}
            value={durationSeconds}
            type="number"
            min={10}
            max={300}
            onChange={setDurationSeconds}
          />
          <div className="ks-form-actions ks-field--full">
            <Button type="submit" disabled={sending}>
              {sending ? texts.alertSending : texts.alertSend}
            </Button>
          </div>
        </form>
      </section>
    </main>
  );
}
