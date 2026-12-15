import { useState, type FormEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { ApiError, changePassword } from '../../shared/api/client';
import { texts } from '../../shared/texts';
import { useAuth } from './AuthContext';
import { roleHomePath } from './roleHome';

export function ChangePasswordPage() {
  const { state, refresh } = useAuth();
  const navigate = useNavigate();
  const [currentPassword, setCurrentPassword] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setSubmitting(true);
    setError(null);

    try {
      await changePassword(currentPassword, newPassword);
      await refresh();
      navigate(state.kind === 'authenticated' ? roleHomePath(state.user.role) : '/', {
        replace: true
      });
    } catch (caught) {
      setError(caught instanceof ApiError && caught.title ? caught.title : texts.requestFailed);
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <main style={{ fontFamily: 'system-ui, sans-serif', maxWidth: '26rem', margin: '4rem auto', padding: '0 1rem' }}>
      <h1>{texts.changePasswordTitle}</h1>
      <p>{texts.changePasswordHint}</p>
      <form onSubmit={handleSubmit} noValidate>
        <p>
          <label htmlFor="current-password">{texts.currentPassword}</label>
          <br />
          <input
            id="current-password"
            name="currentPassword"
            type="password"
            autoComplete="current-password"
            value={currentPassword}
            onChange={(event) => setCurrentPassword(event.target.value)}
            required
          />
        </p>
        <p>
          <label htmlFor="new-password">{texts.newPassword}</label>
          <br />
          <input
            id="new-password"
            name="newPassword"
            type="password"
            autoComplete="new-password"
            minLength={8}
            value={newPassword}
            onChange={(event) => setNewPassword(event.target.value)}
            required
          />
        </p>
        <p>{texts.passwordMinimum}</p>
        {error && (
          <p role="alert" style={{ color: '#991b1b', fontWeight: 600 }}>
            {error}
          </p>
        )}
        <button type="submit" disabled={submitting}>
          {submitting ? texts.loading : texts.changePasswordButton}
        </button>
      </form>
    </main>
  );
}
