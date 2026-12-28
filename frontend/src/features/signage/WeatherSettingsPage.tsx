import { useEffect, useState, type FormEvent } from 'react';
import {
  ApiError,
  getWeatherSettings,
  searchWeatherLocations,
  updateWeatherSettings,
  type WeatherDetailKey,
  type WeatherGeocodingResult,
  type WeatherLocation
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

function locationLabel(result: WeatherGeocodingResult): string {
  return [result.name, result.region, result.country].filter(Boolean).join(', ');
}

function sameLocation(first: WeatherLocation | null, second: WeatherGeocodingResult): boolean {
  return (
    first !== null &&
    first.latitude === second.latitude &&
    first.longitude === second.longitude
  );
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
  const [selectedLocation, setSelectedLocation] = useState<WeatherLocation | null>(null);
  const [searchQuery, setSearchQuery] = useState('');
  const [searchResults, setSearchResults] = useState<WeatherGeocodingResult[] | null>(null);
  const [searching, setSearching] = useState(false);
  const [searchError, setSearchError] = useState<string | null>(null);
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
      setSelectedLocation(state.location ?? null);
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

  async function handleSearch() {
    setStatusMessage(null);
    setSearchError(null);
    const query = searchQuery.trim();
    if (query.length < 2) {
      setSearchError(texts.weatherLocationInvalidQuery);
      setSearchResults(null);
      return;
    }

    setSearching(true);
    setSearchResults(null);
    try {
      const results = await searchWeatherLocations(query);
      setSearchResults(results);
    } catch (caught) {
      setSearchError(messageOf(caught, texts.weatherLocationSearchError));
    } finally {
      setSearching(false);
    }
  }

  function selectSearchResult(result: WeatherGeocodingResult) {
    setStatusMessage(null);
    setSearchError(null);
    setSelectedLocation({
      name: result.name,
      latitude: result.latitude,
      longitude: result.longitude
    });
  }

  function clearLocation() {
    setStatusMessage(null);
    setSearchError(null);
    setSelectedLocation(null);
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
      const saved = await updateWeatherSettings(ordered, selectedLocation);
      setSelected(saved.details);
      setSelectedLocation(saved.location ?? null);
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
            <legend className="ks-board-section__title">{texts.weatherLocationLegend}</legend>
            <p>
              {selectedLocation
                ? texts.weatherLocationSelected.replace('{name}', selectedLocation.name)
                : texts.weatherLocationNone}
            </p>
            <div className="ks-field">
              <label className="ks-field__label" htmlFor="weather-location-query">
                {texts.weatherLocationSearchLabel}
              </label>
              <div style={{ display: 'flex', flexWrap: 'wrap', gap: '0.5rem' }}>
                <input
                  id="weather-location-query"
                  className="ks-field__control"
                  type="text"
                  value={searchQuery}
                  onChange={(event) => {
                    setStatusMessage(null);
                    setSearchError(null);
                    setSearchQuery(event.target.value);
                  }}
                  autoComplete="off"
                />
                <Button type="button" variant="secondary" onClick={() => void handleSearch()} disabled={searching}>
                  {searching ? texts.weatherLocationSearching : texts.weatherLocationSearchButton}
                </Button>
                <Button type="button" variant="secondary" onClick={clearLocation} disabled={selectedLocation === null}>
                  {texts.weatherLocationClear}
                </Button>
              </div>
              {searching && <LiveMessage className="ks-field__hint">{texts.weatherLocationSearching}</LiveMessage>}
            </div>
            {searchError && <Notice variant="error">{searchError}</Notice>}
            {searchResults !== null && (
              <fieldset className="ks-fieldset">
                <legend className="ks-board-section__title">{texts.weatherLocationResultsLegend}</legend>
                {searchResults.length === 0 ? (
                  <p>{texts.weatherLocationEmpty}</p>
                ) : (
                  <div className="ks-checkbox-list">
                    {searchResults.map((result) => (
                      <label
                        key={`${result.name}-${result.latitude}-${result.longitude}`}
                        className="ks-checkbox-row"
                      >
                        <input
                          type="radio"
                          name="weather-location-result"
                          checked={sameLocation(selectedLocation, result)}
                          onChange={() => selectSearchResult(result)}
                        />
                        <span>{locationLabel(result)}</span>
                      </label>
                    ))}
                  </div>
                )}
              </fieldset>
            )}
          </fieldset>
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
