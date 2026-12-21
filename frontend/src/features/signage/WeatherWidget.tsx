import type { SignageWeather } from '../../shared/api/client';

/**
 * Hava durumu widget'ı (spec 0003 R-8; 0004 R-1; 0015 R-1, R-4): kenar alanda sunucunun
 * önbelleğinden gelen kısa Türkçe açıklama ve tam sayı sıcaklığı her zaman gösterir; seçili
 * detaylar etiketli satırlar olarak altında listelenir. Veri yoksa hiç render edilmez ve yer
 * kaplamaz.
 */
export function WeatherWidget({ weather }: { weather: SignageWeather | null }) {
  if (!weather) {
    return null;
  }

  const details = weather.details ?? [];

  return (
    <div role="group" aria-label="Hava durumu">
      <div>
        {weather.description} · {weather.temperatureC}°C
      </div>
      {details.length > 0 && (
        <ul
          style={{
            listStyle: 'none',
            margin: '0.5rem 0 0',
            padding: 0,
            display: 'flex',
            flexDirection: 'column',
            gap: '0.25rem',
            overflowWrap: 'anywhere'
          }}
        >
          {details.map((detail) => (
            <li key={detail.key}>
              {detail.label}: {detail.value}
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
