import type { ReactElement } from 'react';
import { BrowserRouter, Navigate, Route, Routes, useNavigate } from 'react-router-dom';
import {
  AuthProvider,
  ChangePasswordPage,
  LoginPage,
  RequireAuth,
  RequireRole,
  roleLabel,
  useAuth
} from './features/auth';
import { AuditLogPage } from './features/audit';
import { ConsentPage, ConsentRecordsPage } from './features/consent';
import { NoPermissionPage } from './features/errors/NoPermissionPage';
import { SessionExpiredPage } from './features/errors/SessionExpiredPage';
import { RoleHomePage } from './features/home/RoleHomePage';
import {
  QuizLiveAdminPage,
  QuizLiveParticipantPage,
  QuizQuestionBankPage,
  QuizReportDetailPage,
  QuizReportsPage
} from './features/quiz';
import { SafetyCounterAdminPage, SignageAlertAdminPage, SignageContentAdminPage, SignageScreenPage, WeatherSettingsPage } from './features/signage';
import {
  TrainingAdminPage,
  TrainingParticipantPage,
  TrainingReportDetailPage,
  TrainingReportsPage
} from './features/training';
import { UserManagementPage } from './features/users/UserManagementPage';
import { AppShell } from './shared/ui';
import type { Role } from './shared/api/client';

const STAFF_ROLES: Role[] = ['Admin', 'SafetySpecialist'];

function StaffShell({ children }: { children: ReactElement }) {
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
    <AppShell
      role={state.user.role}
      displayName={state.user.displayName}
      roleLabel={roleLabel(state.user.role)}
      onLogout={handleLogout}
    >
      {children}
    </AppShell>
  );
}

function staffRoute(roles: Role[], page: ReactElement) {
  return (
    <RequireAuth>
      <RequireRole roles={roles}>
        <StaffShell>{page}</StaffShell>
      </RequireRole>
    </RequireAuth>
  );
}

export function App() {
  return (
    <BrowserRouter>
      <AuthProvider>
        <Routes>
          <Route path="/login" element={<LoginPage />} />
          <Route
            path="/change-password"
            element={
              <RequireAuth>
                <ChangePasswordPage />
              </RequireAuth>
            }
          />
          <Route path="/no-permission" element={<NoPermissionPage />} />
          <Route path="/session-expired" element={<SessionExpiredPage />} />
          <Route
            path="/"
            element={
              <RequireAuth>
                <StaffShell>
                  <RoleHomePage />
                </StaffShell>
              </RequireAuth>
            }
          />
          <Route
            path="/screen"
            element={
              <RequireAuth>
                <SignageScreenPage />
              </RequireAuth>
            }
          />
          <Route path="/safety-counter" element={staffRoute(STAFF_ROLES, <SafetyCounterAdminPage />)} />
          <Route path="/signage/content" element={staffRoute(STAFF_ROLES, <SignageContentAdminPage />)} />
          <Route path="/signage/alert" element={staffRoute(STAFF_ROLES, <SignageAlertAdminPage />)} />
          <Route path="/signage/weather" element={staffRoute(STAFF_ROLES, <WeatherSettingsPage />)} />
          <Route path="/training" element={staffRoute(STAFF_ROLES, <TrainingAdminPage />)} />
          <Route
            path="/training/join"
            element={
              <RequireAuth>
                <RequireRole roles={['Participant']}>
                  <TrainingParticipantPage />
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route path="/training/reports" element={staffRoute(STAFF_ROLES, <TrainingReportsPage />)} />
          <Route
            path="/training/reports/:sessionId"
            element={staffRoute(STAFF_ROLES, <TrainingReportDetailPage />)}
          />
          <Route path="/quiz/questions" element={staffRoute(STAFF_ROLES, <QuizQuestionBankPage />)} />
          <Route path="/quiz/live" element={staffRoute(STAFF_ROLES, <QuizLiveAdminPage />)} />
          <Route
            path="/quiz/live/join"
            element={
              <RequireAuth>
                <RequireRole roles={['Participant']}>
                  <QuizLiveParticipantPage />
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route path="/quiz/reports" element={staffRoute(STAFF_ROLES, <QuizReportsPage />)} />
          <Route
            path="/quiz/reports/:sessionId"
            element={staffRoute(STAFF_ROLES, <QuizReportDetailPage />)}
          />
          <Route path="/admin/users" element={staffRoute(['Admin'], <UserManagementPage />)} />
          <Route path="/admin/audit" element={staffRoute(['Admin'], <AuditLogPage />)} />
          <Route
            path="/consent"
            element={staffRoute(['Admin', 'SafetySpecialist', 'Participant'], <ConsentPage />)}
          />
          <Route path="/admin/consent" element={staffRoute(['Admin'], <ConsentRecordsPage />)} />
          <Route path="*" element={<Navigate to="/" replace />} />
        </Routes>
      </AuthProvider>
    </BrowserRouter>
  );
}
