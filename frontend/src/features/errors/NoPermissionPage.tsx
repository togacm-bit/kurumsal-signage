import { Link } from 'react-router-dom';
import { texts } from '../../shared/texts';

export function NoPermissionPage() {
  return (
    <main style={{ fontFamily: 'system-ui, sans-serif', maxWidth: '32rem', margin: '4rem auto', padding: '0 1rem' }}>
      <h1>{texts.noPermissionTitle}</h1>
      <p role="alert">{texts.noPermissionMessage}</p>
      <Link to="/">{texts.appTitle}</Link>
    </main>
  );
}
