import { useState, type FormEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { ApiError } from '../../shared/api/client';
import { texts } from '../../shared/texts';
import { Button, FormField, Notice } from '../../shared/ui';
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
    <main className="ks-auth-page">
      <h1>{texts.loginTitle}</h1>
      <form onSubmit={handleSubmit} noValidate>
        <FormField
          id="username"
          label={texts.username}
          name="username"
          autoComplete="username"
          value={username}
          onChange={setUsername}
          required
        />
        <FormField
          id="password"
          label={texts.password}
          name="password"
          type="password"
          autoComplete="current-password"
          value={password}
          onChange={setPassword}
          required
        />
        {error && <Notice variant="error">{error}</Notice>}
        <Button type="submit" disabled={submitting}>
          {submitting ? texts.loading : texts.loginButton}
        </Button>
        {submitting && <Notice variant="info">{texts.loading}</Notice>}
      </form>
    </main>
  );
}
