import { Link, useNavigate } from 'react-router-dom';
import { texts } from '../../shared/texts';
import { Button, Card, staffNavigation } from '../../shared/ui';
import { roleLabel, useAuth } from '../auth';
import { HealthIndicator } from '../health';

export function RoleHomePage() {
  const { state, signOut } = useAuth();
  const navigate = useNavigate();

  if (state.kind !== 'authenticated') {
    return null;
  }

  const role = state.user.role;
  const isStaff = role === 'Admin' || role === 'SafetySpecialist';
  const staffGroups = isStaff
    ? staffNavigation(role)
        .filter((group) => group.title)
        .map((group) => ({ ...group, items: group.items.filter((item) => item.to !== '/') }))
    : [];

  async function handleLogout() {
    await signOut();
    navigate('/login', { replace: true });
  }

  return (
    <main style={{ maxWidth: '72rem', margin: '0 auto', padding: '0 0 2rem', color: 'var(--ks-color-text)' }}>
      <h1>{texts.appTitle}</h1>
      <p role="status">
        Hoş geldiniz, <strong>{state.user.displayName}</strong> ({roleLabel(role)})
      </p>
      <HealthIndicator />
      {isStaff ? (
        <div className="ks-card-grid">
          {staffGroups.map((group) => (
            <Card key={group.title} title={group.title}>
              <ul className="ks-card-link-list">
                {group.items.map((item) => (
                  <li key={item.to}>
                    <Link className="ks-card-link" to={item.to}>
                      {item.label}
                    </Link>
                  </li>
                ))}
              </ul>
            </Card>
          ))}
        </div>
      ) : (
        <>
          <div className="ks-card-grid">
            <Card title={texts.homeLink}>
              <ul className="ks-card-link-list">
                {role === 'Participant' && (
                  <>
                    <li>
                      <Link className="ks-card-link" to="/training/join">
                        {texts.trainingLink}
                      </Link>
                    </li>
                    <li>
                      <Link className="ks-card-link" to="/quiz/live/join">
                        {texts.quizLiveJoinLink}
                      </Link>
                    </li>
                    <li>
                      <Link className="ks-card-link" to="/consent">
                        {texts.consentLink}
                      </Link>
                    </li>
                  </>
                )}
              </ul>
            </Card>
          </div>
          <Button variant="secondary" onClick={() => void handleLogout()}>
            {texts.logoutButton}
          </Button>
        </>
      )}
    </main>
  );
}
