import type { SignageWeather } from '../../shared/api/client';

/**
 * Hava durumu widget'ı (spec 0003 R-8; 0004 R-1): kenar alanda sunucunun önbelleğinden gelen
 * kısa Türkçe açıklama ve tam sayı sıcaklığı gösterir; veri yoksa hiç render edilmez ve yer kaplamaz.
 */
export function WeatherWidget({ weather }: { weather: SignageWeather | null }) {
  if (!weather) {
    return null;
  }

  return (
    <div role="group" aria-label="Hava durumu">
      {weather.description} · {weather.temperatureC}°C
    </div>
  );
}
