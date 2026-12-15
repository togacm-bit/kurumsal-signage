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
    <main style={{ fontFamily: 'system-ui, sans-serif', maxWidth: '64rem', margin: '3rem auto', padding: '0 1rem' }}>
      <h1>{texts.safetyCounterTitle}</h1>
      <p>{texts.safetyCounterSubtitle}</p>

      {error && (
        <p role="alert" style={{ color: '#991b1b', fontWeight: 600 }}>
          {error}
        </p>
      )}

      <section aria-labelledby="settings-heading">
        <h2 id="settings-heading">{texts.saveSettings}</h2>
        <form onSubmit={handleSaveSettings} noValidate>
          <p>
            <label htmlFor="counter-start-date">{texts.counterStartDate}</label>{' '}
            <input
              id="counter-start-date"
              type="date"
              value={startDate}
              onChange={(event) => setStartDate(event.target.value)}
            />
          </p>
          <p>
            <label htmlFor="info-text">{texts.infoText}</label>{' '}
            <textarea
              id="info-text"
              rows={4}
              value={infoText}
              onChange={(event) => setInfoText(event.target.value)}
            />
          </p>
          <button type="submit">{texts.saveSettings}</button>
        </form>
      </section>

      <section aria-labelledby="accidents-heading" style={{ marginTop: '2rem' }}>
        <h2 id="accidents-heading">{texts.accidentsTitle}</h2>
        <form onSubmit={handleAddAccident} noValidate>
          <p>
            <label htmlFor="accident-date">{texts.accidentDate}</label>{' '}
            <input
              id="accident-date"
              type="date"
              value={accidentDate}
              onChange={(event) => setAccidentDate(event.target.value)}
              required
            />
          </p>
          <p>
            <label htmlFor="accident-description">{texts.accidentDescription}</label>{' '}
            <input
              id="accident-description"
              value={accidentDescription}
              onChange={(event) => setAccidentDescription(event.target.value)}
            />
          </p>
          <button type="submit">{texts.addAccident}</button>
        </form>

        {accidents === null ? (
          <p role="status">{texts.loading}</p>
        ) : accidents.length === 0 ? (
          <p>{texts.noAccidents}</p>
        ) : (
          <table>
            <thead>
              <tr>
                <th scope="col">{texts.accidentDate}</th>
                <th scope="col">{texts.accidentDescription}</th>
              </tr>
            </thead>
            <tbody>
              {accidents.map((accident) => (
                <tr key={accident.id}>
                  <td>{accident.date}</td>
                  <td>{accident.description ?? ''}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </section>
    </main>
  );
}
