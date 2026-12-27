import { Link } from 'react-router-dom';
import { texts } from '../../shared/texts';
import { LiveMessage } from '../../shared/ui';

export function SessionExpiredPage() {
  return (
    <main style={{ fontFamily: 'system-ui, sans-serif', maxWidth: '32rem', margin: '4rem auto', padding: '0 1rem' }}>
      <h1>{texts.sessionExpiredTitle}</h1>
      <LiveMessage>{texts.sessionExpiredMessage}</LiveMessage>
      <Link to="/login">{texts.backToLogin}</Link>
    </main>
  );
}
