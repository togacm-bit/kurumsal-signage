/**
 * Hava durumu widget'ı (spec 0003 R-8): kenar alan için yer tahsis eder; veri yokken hiç
 * render edilmez ve yer kaplamaz. Veri kaynağı (BR-7, dış servis entegrasyonu) kapsam dışı —
 * `weather` prop'u gelene kadar widget görünmez.
 */
export interface WeatherData {
  description: string;
  temperatureC: number;
}

export function WeatherWidget({ weather }: { weather: WeatherData | null }) {
  if (!weather) {
    return null;
  }

  return (
    <div aria-label="Hava durumu">
      {weather.description} · {weather.temperatureC}°C
    </div>
  );
}
