import type { ReactElement } from 'react';
import { Navigate, useLocation } from 'react-router-dom';
import type { Role } from '../../shared/api/client';
import { texts } from '../../shared/texts';
import { LiveMessage } from '../../shared/ui';
import { useAuth } from './AuthContext';

export function RequireAuth({ children }: { children: ReactElement }) {
  const { state } = useAuth();
  const location = useLocation();

  if (state.kind === 'loading') {
    return <LiveMessage>{texts.loading}</LiveMessage>;
  }

  if (state.kind === 'expired') {
    return <Navigate to="/session-expired" replace />;
  }

  if (state.kind === 'anonymous') {
    return <Navigate to="/login" replace state={{ from: location.pathname }} />;
  }

  if (state.user.mustChangePassword && location.pathname !== '/change-password') {
    return <Navigate to="/change-password" replace />;
  }

  return children;
}

export function RequireRole({ roles, children }: { roles: Role[]; children: ReactElement }) {
  const { state } = useAuth();

  if (state.kind === 'expired') {
    return <Navigate to="/session-expired" replace />;
  }

  if (state.kind !== 'authenticated') {
    return <Navigate to="/login" replace />;
  }

  if (!roles.includes(state.user.role)) {
    return <Navigate to="/no-permission" replace />;
  }

  return children;
}
