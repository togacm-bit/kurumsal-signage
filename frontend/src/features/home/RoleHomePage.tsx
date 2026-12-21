import { Link, useNavigate } from 'react-router-dom';
import { texts } from '../../shared/texts';
import { roleLabel, useAuth } from '../auth';
import { HealthIndicator } from '../health';

export function RoleHomePage() {
  const { state, signOut } = useAuth();
  const navigate = useNavigate();

  if (state.kind !== 'authenticated') {
    return null;
  }

  async function handleLogout() {
    await signOut();
    navigate('/login', { replace: true });
  }

  return (
    <main style={{ fontFamily: 'system-ui, sans-serif', maxWidth: '42rem', margin: '3rem auto', padding: '0 1rem', color: '#111827' }}>
      <h1>{texts.appTitle}</h1>
      <p role="status">
        Hoş geldiniz, <strong>{state.user.displayName}</strong> ({roleLabel(state.user.role)})
      </p>
      <HealthIndicator />
      {state.user.role === 'Admin' && (
        <p>
          <Link to="/admin/users">{texts.usersTitle}</Link>
        </p>
      )}
      {state.user.role === 'Admin' && (
        <p>
          <Link to="/admin/audit">{texts.auditLogsLink}</Link>
        </p>
      )}
      {(state.user.role === 'Admin' ||
        state.user.role === 'SafetySpecialist' ||
        state.user.role === 'Participant') && (
        <p>
          <Link to="/consent">{texts.consentLink}</Link>
        </p>
      )}
      {state.user.role === 'Admin' && (
        <p>
          <Link to="/admin/consent">{texts.consentRecordsLink}</Link>
        </p>
      )}
      {(state.user.role === 'Admin' || state.user.role === 'SafetySpecialist') && (
        <p>
          <Link to="/signage/content">{texts.signageContentLink}</Link>
        </p>
      )}
      {(state.user.role === 'Admin' || state.user.role === 'SafetySpecialist') && (
        <p>
          <Link to="/signage/alert">{texts.alertLink}</Link>
        </p>
      )}
      {(state.user.role === 'Admin' || state.user.role === 'SafetySpecialist') && (
        <p>
          <Link to="/signage/weather">{texts.weatherSettingsLink}</Link>
        </p>
      )}
      {(state.user.role === 'Admin' || state.user.role === 'SafetySpecialist') && (
        <p>
          <Link to="/training">{texts.trainingLink}</Link>
        </p>
      )}
      {(state.user.role === 'Admin' || state.user.role === 'SafetySpecialist') && (
        <p>
          <Link to="/training/reports">{texts.trainingReportsLink}</Link>
        </p>
      )}
      {(state.user.role === 'Admin' || state.user.role === 'SafetySpecialist') && (
        <p>
          <Link to="/quiz/questions">{texts.quizLink}</Link>
        </p>
      )}
      {(state.user.role === 'Admin' || state.user.role === 'SafetySpecialist') && (
        <p>
          <Link to="/quiz/live">{texts.quizLiveLink}</Link>
        </p>
      )}
      {(state.user.role === 'Admin' || state.user.role === 'SafetySpecialist') && (
        <p>
          <Link to="/quiz/reports">{texts.quizReportsLink}</Link>
        </p>
      )}
      {state.user.role === 'Participant' && (
        <p>
          <Link to="/training/join">{texts.trainingLink}</Link>
        </p>
      )}
      {state.user.role === 'Participant' && (
        <p>
          <Link to="/quiz/live/join">{texts.quizLiveJoinLink}</Link>
        </p>
      )}
      <button type="button" onClick={handleLogout}>
        {texts.logoutButton}
      </button>
    </main>
  );
}
