import { texts } from '../../shared/texts';
import { HealthIndicator } from './HealthIndicator';

export function HealthStatusPage() {
  return (
    <main style={{ fontFamily: 'system-ui, sans-serif', maxWidth: '42rem', margin: '3rem auto', padding: '0 1rem', color: '#111827' }}>
      <h1>{texts.appTitle}</h1>
      <HealthIndicator />
    </main>
  );
}
