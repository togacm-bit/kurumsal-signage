import { useState, type FormEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { ApiError } from '../../shared/api/client';
import { texts } from '../../shared/texts';
import { useAuth } from './AuthContext';
import { roleHomePath } from './roleHome';

export function LoginPage() {
  const { signIn } = useAuth();
  const navigate = useNavigate();
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setSubmitting(true);
    setError(null);

    try {
      const result = await signIn(username, password);
      navigate(
        result.mustChangePassword ? '/change-password' : roleHomePath(result.user.role),
        { replace: true }
      );
    } catch (caught) {
      setError(caught instanceof ApiError && caught.title ? caught.title : texts.genericLoginError);
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <main style={{ fontFamily: 'system-ui, sans-serif', maxWidth: '26rem', margin: '4rem auto', padding: '0 1rem' }}>
      <h1>{texts.loginTitle}</h1>
      <form onSubmit={handleSubmit} noValidate>
        <p>
          <label htmlFor="username">{texts.username}</label>
          <br />
          <input
            id="username"
            name="username"
            autoComplete="username"
            value={username}
            onChange={(event) => setUsername(event.target.value)}
            required
          />
        </p>
        <p>
          <label htmlFor="password">{texts.password}</label>
          <br />
          <input
            id="password"
            name="password"
            type="password"
            autoComplete="current-password"
            value={password}
            onChange={(event) => setPassword(event.target.value)}
            required
          />
        </p>
        {error && (
          <p role="alert" style={{ color: '#991b1b', fontWeight: 600 }}>
            {error}
          </p>
        )}
        <button type="submit" disabled={submitting}>
          {submitting ? texts.loading : texts.loginButton}
        </button>
        {submitting && <p role="status">{texts.loading}</p>}
      </form>
    </main>
  );
}
