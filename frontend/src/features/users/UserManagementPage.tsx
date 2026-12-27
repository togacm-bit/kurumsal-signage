import { useEffect, useState, type FormEvent } from 'react';
import {
  ApiError,
  changeUserRole,
  createUser,
  deactivateUser,
  listUsers,
  resetUserPassword,
  type Role,
  type UserSummary
} from '../../shared/api/client';
import { texts } from '../../shared/texts';
import { LiveMessage } from '../../shared/ui';
import { roleLabel } from '../auth';

const roles: Role[] = ['Admin', 'SafetySpecialist', 'Viewer', 'Participant'];

function messageOf(error: unknown): string {
  return error instanceof ApiError && error.title ? error.title : texts.requestFailed;
}

export function UserManagementPage() {
  const [users, setUsers] = useState<UserSummary[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const [username, setUsername] = useState('');
  const [displayName, setDisplayName] = useState('');
  const [role, setRole] = useState<Role>('Participant');
  const [temporaryPassword, setTemporaryPassword] = useState('');
  const [creating, setCreating] = useState(false);

  async function reload() {
    try {
      setUsers(await listUsers());
      setError(null);
    } catch (caught) {
      setError(messageOf(caught));
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => {
    void reload();
  }, []);

  async function handleCreate(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setCreating(true);
    setError(null);

    try {
      await createUser({ username, displayName, role, temporaryPassword });
      setUsername('');
      setDisplayName('');
      setRole('Participant');
      setTemporaryPassword('');
      await reload();
    } catch (caught) {
      setError(messageOf(caught));
    } finally {
      setCreating(false);
    }
  }

  async function handleRoleChange(userId: string, nextRole: Role) {
    try {
      await changeUserRole(userId, nextRole);
      await reload();
    } catch (caught) {
      setError(messageOf(caught));
    }
  }

  async function handleDeactivate(userId: string) {
    try {
      await deactivateUser(userId);
      await reload();
    } catch (caught) {
      setError(messageOf(caught));
    }
  }

  async function handleReset(userId: string, password: string) {
    try {
      await resetUserPassword(userId, password);
      await reload();
    } catch (caught) {
      setError(messageOf(caught));
    }
  }

  return (
    <main style={{ fontFamily: 'var(--ks-font-family)', maxWidth: '64rem', margin: '3rem auto', padding: '0 1rem' }}>
      <h1>{texts.usersTitle}</h1>
      <p>{texts.usersSubtitle}</p>

      {error && (
        <LiveMessage tone="alert" style={{ color: 'var(--ks-color-feedback-error)', fontWeight: 'var(--ks-font-weight-semibold)' }}>
          {error}
        </LiveMessage>
      )}

      <section aria-labelledby="create-user-heading">
        <h2 id="create-user-heading">{texts.createUser}</h2>
        <form onSubmit={handleCreate} noValidate>
          <p>
            <label htmlFor="new-username">{texts.username}</label>{' '}
            <input
              id="new-username"
              value={username}
              onChange={(event) => setUsername(event.target.value)}
              required
            />
          </p>
          <p>
            <label htmlFor="new-display-name">{texts.displayName}</label>{' '}
            <input
              id="new-display-name"
              value={displayName}
              onChange={(event) => setDisplayName(event.target.value)}
              required
            />
          </p>
          <p>
            <label htmlFor="new-role">{texts.role}</label>{' '}
            <select
              id="new-role"
              value={role}
              onChange={(event) => setRole(event.target.value as Role)}
            >
              {roles.map((item) => (
                <option key={item} value={item}>
                  {roleLabel(item)}
                </option>
              ))}
            </select>
          </p>
          <p>
            <label htmlFor="new-temporary-password">{texts.temporaryPassword}</label>{' '}
            <input
              id="new-temporary-password"
              type="password"
              minLength={8}
              value={temporaryPassword}
              onChange={(event) => setTemporaryPassword(event.target.value)}
              required
            />
          </p>
          <button type="submit" disabled={creating}>
            {creating ? texts.loading : texts.createUser}
          </button>
        </form>
      </section>

      <section aria-labelledby="user-list-heading" style={{ marginTop: '2rem' }}>
        <h2 id="user-list-heading">Kullanıcılar</h2>
        {loading ? (
          <LiveMessage>{texts.loading}</LiveMessage>
        ) : (
          <table>
            <thead>
              <tr>
                <th scope="col">{texts.username}</th>
                <th scope="col">{texts.displayName}</th>
                <th scope="col">{texts.role}</th>
                <th scope="col">Durum</th>
                <th scope="col">İşlemler</th>
              </tr>
            </thead>
            <tbody>
              {users.map((user) => (
                <UserRow
                  key={user.id}
                  user={user}
                  onRoleChange={handleRoleChange}
                  onDeactivate={handleDeactivate}
                  onReset={handleReset}
                />
              ))}
            </tbody>
          </table>
        )}
      </section>
    </main>
  );
}

function UserRow({
  user,
  onRoleChange,
  onDeactivate,
  onReset
}: {
  user: UserSummary;
  onRoleChange: (userId: string, role: Role) => Promise<void>;
  onDeactivate: (userId: string) => Promise<void>;
  onReset: (userId: string, password: string) => Promise<void>;
}) {
  const [password, setPassword] = useState('');

  return (
    <tr>
      <td>{user.username}</td>
      <td>{user.displayName}</td>
      <td>
        <select
          aria-label={`${user.username} ${texts.role}`}
          value={user.role}
          onChange={(event) => void onRoleChange(user.id, event.target.value as Role)}
        >
          {roles.map((item) => (
            <option key={item} value={item}>
              {roleLabel(item)}
            </option>
          ))}
        </select>
      </td>
      <td>{user.isActive ? texts.active : texts.passive}</td>
      <td>
        <label>
          <input
            aria-label={`${user.username} ${texts.temporaryPassword}`}
            type="password"
            minLength={8}
            value={password}
            onChange={(event) => setPassword(event.target.value)}
          />
        </label>{' '}
        <button type="button" onClick={() => void onReset(user.id, password)}>
          {texts.resetPassword}
        </button>{' '}
        <button type="button" onClick={() => void onDeactivate(user.id)} disabled={!user.isActive}>
          {texts.deactivate}
        </button>
      </td>
    </tr>
  );
}
