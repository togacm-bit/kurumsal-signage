import { useState, type FormEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { ApiError, changePassword } from '../../shared/api/client';
import { texts } from '../../shared/texts';
import { Button, FormField, Notice } from '../../shared/ui';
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
    <main className="ks-auth-page">
      <h1>{texts.changePasswordTitle}</h1>
      <p>{texts.changePasswordHint}</p>
      <form onSubmit={handleSubmit} noValidate>
        <FormField
          id="current-password"
          label={texts.currentPassword}
          name="currentPassword"
          type="password"
          autoComplete="current-password"
          value={currentPassword}
          onChange={setCurrentPassword}
          required
        />
        <FormField
          id="new-password"
          label={texts.newPassword}
          name="newPassword"
          type="password"
          autoComplete="new-password"
          minLength={8}
          value={newPassword}
          onChange={setNewPassword}
          hint={texts.passwordMinimum}
          required
        />
        {error && <Notice variant="error">{error}</Notice>}
        <Button type="submit" disabled={submitting}>
          {submitting ? texts.loading : texts.changePasswordButton}
        </Button>
      </form>
    </main>
  );
}
