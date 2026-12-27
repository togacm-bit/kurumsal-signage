import { useEffect, useState, type FormEvent } from 'react';
import {
  ApiError,
  getWeatherSettings,
  updateWeatherSettings,
  type WeatherDetailKey
} from '../../shared/api/client';
import { texts } from '../../shared/texts';
import { Button, LiveMessage, Notice, PageHeader } from '../../shared/ui';

const detailOptions: ReadonlyArray<{ key: WeatherDetailKey; label: string }> = [
  { key: 'feels-like', label: texts.weatherDetailFeelsLike },
  { key: 'humidity', label: texts.weatherDetailHumidity },
  { key: 'wind-speed', label: texts.weatherDetailWindSpeed },
  { key: 'wind-direction', label: texts.weatherDetailWindDirection },
  { key: 'precipitation', label: texts.weatherDetailPrecipitation }
];

function messageOf(error: unknown, fallback: string): string {
  // 4xx iş kuralı hatalarında sunucunun Türkçe başlığı korunur; 500/network için Türkçe fallback.
  return error instanceof ApiError && error.status < 500 && error.title ? error.title : fallback;
}

/**
 * Hava durumu detay ayarları (spec 0015 R-2, R-7): `Yönetici`/`İSG Sorumlusu` signage
 * widget'ında gösterilecek detayları seçip kaydeder. Yetki kapısı rol/rota ve sunucu tarafında
 * da zorlanır; sayfa 403 durumunda "Yetkiniz yok" gösterir.
 */
export function WeatherSettingsPage() {
  const [loadState, setLoadState] = useState<'loading' | 'ready' | 'error'>('loading');
  const [forbidden, setForbidden] = useState(false);
  const [selected, setSelected] = useState<WeatherDetailKey[]>([]);
  const [saving, setSaving] = useState(false);
  const [statusMessage, setStatusMessage] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  async function reload() {
    setLoadState('loading');
    setError(null);
    setForbidden(false);
    try {
      const state = await getWeatherSettings();
      setSelected(state.details);
      setLoadState('ready');
    } catch (caught) {
      if (caught instanceof ApiError && caught.status === 403) {
        setForbidden(true);
        setLoadState('ready');
        return;
      }
      setError(messageOf(caught, texts.weatherSettingsLoadError));
      setLoadState('error');
    }
  }

  useEffect(() => {
    void reload();
  }, []);

  function toggle(key: WeatherDetailKey) {
    setStatusMessage(null);
    setSelected((previous) =>
      previous.includes(key) ? previous.filter((item) => item !== key) : [...previous, key]
    );
  }

  async function handleSave(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setSaving(true);
    setStatusMessage(null);
    setError(null);

    try {
      // Sabit sıra sunucuya da gönderilir; yanıttaki kanonik liste esas alınır.
      const ordered = detailOptions
        .map((option) => option.key)
        .filter((key) => selected.includes(key));
      const saved = await updateWeatherSettings(ordered);
      setSelected(saved.details);
      setStatusMessage(texts.weatherSettingsSaved);
    } catch (caught) {
      setError(messageOf(caught, texts.weatherSettingsSaveError));
    } finally {
      setSaving(false);
    }
  }

  if (loadState === 'loading') {
    return (
      <main className="ks-board-page">
        <PageHeader title={texts.weatherSettingsTitle} />
        <LiveMessage>{texts.loading}</LiveMessage>
      </main>
    );
  }

  if (forbidden) {
    return (
      <main className="ks-board-page">
        <PageHeader title={texts.noPermissionTitle} description={texts.noPermissionMessage} />
      </main>
    );
  }

  if (loadState === 'error') {
    return (
      <main className="ks-board-page">
        <PageHeader title={texts.weatherSettingsTitle} />
        <Notice variant="error">{error}</Notice>
        <Button type="button" onClick={() => void reload()}>
          {texts.weatherSettingsRetry}
        </Button>
      </main>
    );
  }

  return (
    <main className="ks-board-page">
      <PageHeader title={texts.weatherSettingsTitle} description={texts.weatherSettingsSubtitle} />

      {error && <Notice variant="error">{error}</Notice>}
      {statusMessage && <Notice variant="success">{statusMessage}</Notice>}

      <section className="ks-panel">
        <form onSubmit={handleSave} noValidate>
          <fieldset className="ks-fieldset">
            <legend className="ks-board-section__title">{texts.weatherSettingsTitle}</legend>
            <div className="ks-checkbox-list">
              {detailOptions.map((option) => (
                <label
                  key={option.key}
                  className="ks-checkbox-row"
                  htmlFor={`weather-detail-${option.key}`}
                >
                  <input
                    id={`weather-detail-${option.key}`}
                    type="checkbox"
                    checked={selected.includes(option.key)}
                    onChange={() => toggle(option.key)}
                  />
                  <span>{option.label}</span>
                </label>
              ))}
            </div>
          </fieldset>
          <div className="ks-form-actions">
            <Button type="submit" disabled={saving}>
              {saving ? texts.weatherSettingsSaving : texts.weatherSettingsSave}
            </Button>
          </div>
        </form>
      </section>
    </main>
  );
}
