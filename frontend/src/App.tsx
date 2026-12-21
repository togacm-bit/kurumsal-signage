import { BrowserRouter, Navigate, Route, Routes } from 'react-router-dom';
import {
  AuthProvider,
  ChangePasswordPage,
  LoginPage,
  RequireAuth,
  RequireRole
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
                <RoleHomePage />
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
          <Route
            path="/safety-counter"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin', 'SafetySpecialist']}>
                  <SafetyCounterAdminPage />
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route
            path="/signage/content"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin', 'SafetySpecialist']}>
                  <SignageContentAdminPage />
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route
            path="/signage/alert"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin', 'SafetySpecialist']}>
                  <SignageAlertAdminPage />
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route
            path="/signage/weather"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin', 'SafetySpecialist']}>
                  <WeatherSettingsPage />
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route
            path="/training"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin', 'SafetySpecialist']}>
                  <TrainingAdminPage />
                </RequireRole>
              </RequireAuth>
            }
          />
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
          <Route
            path="/training/reports"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin', 'SafetySpecialist']}>
                  <TrainingReportsPage />
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route
            path="/training/reports/:sessionId"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin', 'SafetySpecialist']}>
                  <TrainingReportDetailPage />
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route
            path="/quiz/questions"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin', 'SafetySpecialist']}>
                  <QuizQuestionBankPage />
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route
            path="/quiz/live"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin', 'SafetySpecialist']}>
                  <QuizLiveAdminPage />
                </RequireRole>
              </RequireAuth>
            }
          />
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
          <Route
            path="/quiz/reports"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin', 'SafetySpecialist']}>
                  <QuizReportsPage />
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route
            path="/quiz/reports/:sessionId"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin', 'SafetySpecialist']}>
                  <QuizReportDetailPage />
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route
            path="/admin/users"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin']}>
                  <UserManagementPage />
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route
            path="/admin/audit"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin']}>
                  <AuditLogPage />
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route
            path="/consent"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin', 'SafetySpecialist', 'Participant']}>
                  <ConsentPage />
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route
            path="/admin/consent"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin']}>
                  <ConsentRecordsPage />
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route path="*" element={<Navigate to="/" replace />} />
        </Routes>
      </AuthProvider>
    </BrowserRouter>
  );
}
