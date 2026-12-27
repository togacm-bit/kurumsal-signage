import { texts } from '../../shared/texts';
import { HealthIndicator } from './HealthIndicator';

export function HealthStatusPage() {
  return (
    <main style={{ fontFamily: 'var(--ks-font-family)', maxWidth: '42rem', margin: '3rem auto', padding: '0 1rem', color: 'var(--ks-color-text-strong)' }}>
      <h1>{texts.appTitle}</h1>
      <HealthIndicator />
    </main>
  );
}
