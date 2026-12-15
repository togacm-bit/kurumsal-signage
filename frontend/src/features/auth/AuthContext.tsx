import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useRef,
  useState,
  type ReactNode
} from 'react';
import { useNavigate } from 'react-router-dom';
import {
  ApiError,
  fetchCurrentUser,
  login as loginRequest,
  logout as logoutRequest,
  type CurrentUser,
  type LoginResponse
} from '../../shared/api/client';

const SESSION_MARKER = 'ks.hadSession';

function hadSession(): boolean {
  try {
    return window.localStorage.getItem(SESSION_MARKER) === '1';
  } catch {
    return false;
  }
}

function rememberSession(remember: boolean): void {
  try {
    if (remember) {
      window.localStorage.setItem(SESSION_MARKER, '1');
    } else {
      window.localStorage.removeItem(SESSION_MARKER);
    }
  } catch {
    // Storage may be unavailable (private mode); the server-side code still covers expiry.
  }
}

export type AuthState =
  | { kind: 'loading' }
  | { kind: 'anonymous' }
  | { kind: 'expired' }
  | { kind: 'authenticated'; user: CurrentUser };

interface AuthContextValue {
  state: AuthState;
  signIn: (username: string, password: string) => Promise<LoginResponse>;
  signOut: () => Promise<void>;
  refresh: () => Promise<void>;
}

const AuthContext = createContext<AuthContextValue | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [state, setState] = useState<AuthState>({ kind: 'loading' });
  const navigate = useNavigate();
  // Every /me request carries an epoch; a later sign-in moves it on so a response that was
  // already in flight can no longer overwrite the state the sign-in just set.
  const requestEpoch = useRef(0);

  const load = useCallback(async () => {
    const epoch = ++requestEpoch.current;
    try {
      const user = await fetchCurrentUser();
      if (epoch !== requestEpoch.current) {
        return;
      }
      rememberSession(true);
      setState({ kind: 'authenticated', user });
    } catch (error) {
      if (epoch !== requestEpoch.current) {
        return;
      }
      // Only a rejected session cookie (401) means the session expired: the explicit code, or a
      // cookie the browser already dropped, recognized from the marker set at sign-in. A 500,
      // a 503 or a network failure is not an expiry: the user is simply not authenticated.
      let expired = false;
      if (error instanceof ApiError && error.status === 401) {
        expired = error.code === 'session_expired' || hadSession();
        if (expired) {
          rememberSession(false);
        }
      }
      setState({ kind: expired ? 'expired' : 'anonymous' });
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  useEffect(() => {
    const handleUnauthorized = () => {
      setState({ kind: 'expired' });
      navigate('/session-expired', { replace: true });
    };

    window.addEventListener('auth:unauthorized', handleUnauthorized);
    return () => window.removeEventListener('auth:unauthorized', handleUnauthorized);
  }, [navigate]);

  const signIn = useCallback(async (username: string, password: string) => {
    const result = await loginRequest(username, password);
    requestEpoch.current += 1;
    rememberSession(true);
    setState({ kind: 'authenticated', user: result.user });
    return result;
  }, []);

  const signOut = useCallback(async () => {
    try {
      await logoutRequest();
    } catch {
      // The session is over either way; the UI returns to login.
    } finally {
      rememberSession(false);
      setState({ kind: 'anonymous' });
    }
  }, []);

  return (
    <AuthContext.Provider value={{ state, signIn, signOut, refresh: load }}>
      {children}
    </AuthContext.Provider>
  );
}

export function useAuth(): AuthContextValue {
  const context = useContext(AuthContext);
  if (context === null) {
    throw new Error('useAuth must be used inside AuthProvider');
  }

  return context;
}
