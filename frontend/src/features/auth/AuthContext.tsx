import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useState,
  type ReactNode
} from 'react';
import { useNavigate } from 'react-router-dom';
import {
  fetchCurrentUser,
  login as loginRequest,
  logout as logoutRequest,
  type CurrentUser,
  type LoginResponse
} from '../../shared/api/client';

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

  const load = useCallback(async () => {
    try {
      const user = await fetchCurrentUser();
      setState({ kind: 'authenticated', user });
    } catch {
      setState({ kind: 'anonymous' });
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
    setState({ kind: 'authenticated', user: result.user });
    return result;
  }, []);

  const signOut = useCallback(async () => {
    try {
      await logoutRequest();
    } catch {
      // The session is over either way; the UI returns to login.
    } finally {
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
