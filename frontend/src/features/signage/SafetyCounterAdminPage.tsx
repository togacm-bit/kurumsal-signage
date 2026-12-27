import { useEffect, useState, type FormEvent } from 'react';
import {
  addAccident,
  ApiError,
  getSignageSettings,
  listAccidents,
  updateSignageSettings,
  type AccidentSummary
} from '../../shared/api/client';
import { texts } from '../../shared/texts';
import { Button, FormField, LiveMessage, Notice, PageHeader } from '../../shared/ui';

function messageOf(error: unknown): string {
  return error instanceof ApiError && error.title ? error.title : texts.requestFailed;
}

export function SafetyCounterAdminPage() {
  const [accidents, setAccidents] = useState<AccidentSummary[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  const [accidentDate, setAccidentDate] = useState('');
  const [accidentDescription, setAccidentDescription] = useState('');
  const [startDate, setStartDate] = useState('');
  const [infoText, setInfoText] = useState('');

  async function reload() {
    try {
      const [accidentList, settingsState] = await Promise.all([
        listAccidents(),
        getSignageSettings()
      ]);
      setAccidents(accidentList);
      setStartDate(settingsState.counterStartDate ?? '');
      setInfoText(settingsState.infoText);
      setError(null);
    } catch (caught) {
      setError(messageOf(caught));
    }
  }

  useEffect(() => {
    void reload();
  }, []);

  async function handleAddAccident(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setError(null);

    try {
      await addAccident({
        date: accidentDate,
        description: accidentDescription.trim() || null
      });
      setAccidentDate('');
      setAccidentDescription('');
      setAccidents(await listAccidents());
    } catch (caught) {
      setError(messageOf(caught));
    }
  }

  async function handleSaveSettings(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setError(null);

    try {
      const saved = await updateSignageSettings({
        counterStartDate: startDate || null,
        infoText
      });
      setStartDate(saved.counterStartDate ?? '');
      setInfoText(saved.infoText);
    } catch (caught) {
      setError(messageOf(caught));
    }
  }

  return (
    <main className="ks-board-page">
      <PageHeader title={texts.safetyCounterTitle} description={texts.safetyCounterSubtitle} />

      {error && <Notice variant="error">{error}</Notice>}

      <section className="ks-panel" aria-labelledby="settings-heading">
        <h2 id="settings-heading" className="ks-board-section__title">
          {texts.saveSettings}
        </h2>
        <form onSubmit={handleSaveSettings} noValidate className="ks-form-grid">
          <FormField
            id="counter-start-date"
            label={texts.counterStartDate}
            value={startDate}
            type="date"
            onChange={setStartDate}
          />
          <div className="ks-field--full">
            <FormField
              id="info-text"
              label={texts.infoText}
              value={infoText}
              multiline
              rows={4}
              onChange={setInfoText}
            />
          </div>
          <div className="ks-form-actions ks-field--full">
            <Button type="submit">{texts.saveSettings}</Button>
          </div>
        </form>
      </section>

      <section className="ks-panel" aria-labelledby="accidents-heading">
        <h2 id="accidents-heading" className="ks-board-section__title">
          {texts.accidentsTitle}
        </h2>
        <form onSubmit={handleAddAccident} noValidate className="ks-form-grid">
          <FormField
            id="accident-date"
            label={texts.accidentDate}
            value={accidentDate}
            type="date"
            required
            onChange={setAccidentDate}
          />
          <FormField
            id="accident-description"
            label={texts.accidentDescription}
            value={accidentDescription}
            onChange={setAccidentDescription}
          />
          <div className="ks-form-actions ks-field--full">
            <Button type="submit">{texts.addAccident}</Button>
          </div>
        </form>

        {accidents === null ? (
          <LiveMessage>{texts.loading}</LiveMessage>
        ) : accidents.length === 0 ? (
          <div className="ks-empty-state">
            <p>{texts.noAccidents}</p>
          </div>
        ) : (
          <table className="ks-schedule">
            <caption>{texts.accidentsTableCaption}</caption>
            <thead>
              <tr>
                <th scope="col">{texts.accidentDate}</th>
                <th scope="col">{texts.accidentDescription}</th>
              </tr>
            </thead>
            <tbody>
              {accidents.map((accident) => (
                <tr key={accident.id}>
                  <td data-label={texts.accidentDate}>{accident.date}</td>
                  <td data-label={texts.accidentDescription}>{accident.description ?? ''}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </section>
    </main>
  );
}
