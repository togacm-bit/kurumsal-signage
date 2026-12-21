import { act, fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { NoPermissionPage, SessionExpiredPage } from '../errors';
import { RoleHomePage } from '../home';
import { SignageScreenPage } from '../signage';
import { AuthProvider } from './AuthContext';
import { LoginPage } from './LoginPage';
import { RequireAuth, RequireRole } from './RequireAuth';

vi.mock('../../shared/api/alertHub', () => ({
  createSignageAlertConnection: vi.fn(() => ({
    start: vi.fn(async () => {}),
    stop: vi.fn(async () => {})
  }))
}));

vi.mock('../../shared/api/quizLiveHub', () => ({
  createQuizLiveConnection: vi.fn(() => ({
    start: vi.fn(async () => {}),
    stop: vi.fn(async () => {})
  }))
}));

vi.mock('../../shared/api/trainingHub', () => ({
  createTrainingConnection: vi.fn(() => ({
    start: vi.fn(async () => {}),
    stop: vi.fn(async () => {})
  }))
}));

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

const admin = {
  id: '1',
  username: 'admin',
  displayName: 'Sistem Yöneticisi',
  role: 'Admin',
  mustChangePassword: false
};

const viewer = {
  id: '2',
  username: 'viewer',
  displayName: 'Ekran',
  role: 'Viewer',
  mustChangePassword: false
};

const safetySpecialist = {
  id: '3',
  username: 'isg',
  displayName: 'İSG Sorumlusu',
  role: 'SafetySpecialist',
  mustChangePassword: false
};

const participant = {
  id: '4',
  username: 'katilimci',
  displayName: 'Katılımcı',
  role: 'Participant',
  mustChangePassword: false
};

const screenPayload = {
  counterConfigured: false,
  daysWithoutAccident: null,
  infoText: '',
  weather: null,
  contents: [],
  alert: null
};

function renderRoutes(initialPath: string) {
  return render(
    <MemoryRouter initialEntries={[initialPath]}>
      <AuthProvider>
        <Routes>
          <Route path="/login" element={<LoginPage />} />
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
          <Route path="/no-permission" element={<NoPermissionPage />} />
          <Route path="/session-expired" element={<SessionExpiredPage />} />
          <Route
            path="/admin/users"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin']}>
                  <h1>Kullanıcı yönetimi</h1>
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route
            path="/admin/audit"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin']}>
                  <h1>Denetim Kayıtları</h1>
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route
            path="/consent"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin', 'SafetySpecialist', 'Participant']}>
                  <h1>Açık Rıza</h1>
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route
            path="/admin/consent"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin']}>
                  <h1>Rıza Kayıtları</h1>
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route
            path="/safety-counter"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin', 'SafetySpecialist']}>
                  <h1>Kazasız Gün Sayacı Yönetimi</h1>
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route
            path="/signage/content"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin', 'SafetySpecialist']}>
                  <h1>Signage içerikleri</h1>
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route
            path="/signage/alert"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin', 'SafetySpecialist']}>
                  <h1>Anlık uyarı</h1>
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route
            path="/signage/weather"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin', 'SafetySpecialist']}>
                  <h1>Hava durumu ayarları</h1>
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route
            path="/training"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin', 'SafetySpecialist']}>
                  <h1>Canlı Eğitim</h1>
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route
            path="/training/join"
            element={
              <RequireAuth>
                <RequireRole roles={['Participant']}>
                  <h1>Canlı Eğitim Katılımı</h1>
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route
            path="/quiz/questions"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin', 'SafetySpecialist']}>
                  <h1>Soru Bankası</h1>
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route
            path="/quiz/live"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin', 'SafetySpecialist']}>
                  <h1>Canlı Sınav</h1>
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route
            path="/quiz/live/join"
            element={
              <RequireAuth>
                <RequireRole roles={['Participant']}>
                  <h1>Canlı Sınav Katılımı</h1>
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route
            path="/quiz/reports"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin', 'SafetySpecialist']}>
                  <h1>Sınav Raporları</h1>
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route
            path="/quiz/reports/:sessionId"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin', 'SafetySpecialist']}>
                  <h1>Sınav Raporu</h1>
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route
            path="/training/reports"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin', 'SafetySpecialist']}>
                  <h1>Eğitim Raporları</h1>
                </RequireRole>
              </RequireAuth>
            }
          />
          <Route
            path="/training/reports/:sessionId"
            element={
              <RequireAuth>
                <RequireRole roles={['Admin', 'SafetySpecialist']}>
                  <h1>Eğitim Raporu</h1>
                </RequireRole>
              </RequireAuth>
            }
          />
        </Routes>
      </AuthProvider>
    </MemoryRouter>
  );
}

describe('route guards', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
    window.localStorage.removeItem('ks.hadSession');
  });

  it('redirects anonymous users and shows Turkish no-permission', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => jsonResponse({}, 401)));
    const first = renderRoutes('/');
    expect(await screen.findByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument();
    first.unmount();

    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).endsWith('/api/auth/me')) return jsonResponse(viewer);
        return jsonResponse({ status: 'healthy' });
      })
    );
    renderRoutes('/admin/users');
    expect(await screen.findByRole('heading', { name: 'Yetkiniz yok' })).toBeInTheDocument();
  });

  it('shows Turkish session-expired and returns to login', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).endsWith('/api/auth/me')) return jsonResponse(viewer);
        return jsonResponse({ status: 'healthy' });
      })
    );

    renderRoutes('/');
    expect(await screen.findByText(/Hoş geldiniz/)).toBeInTheDocument();

    act(() => {
      window.dispatchEvent(new CustomEvent('auth:unauthorized'));
    });

    expect(await screen.findByRole('heading', { name: 'Oturumunuz sona erdi' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Giriş sayfasına dön' })).toHaveAttribute('href', '/login');
  });

  it('shows the expired state for an explicit session_expired 401', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).endsWith('/api/auth/me')) {
          return jsonResponse({ title: 'Oturum sona erdi', code: 'session_expired' }, 401);
        }
        return jsonResponse({ status: 'healthy' });
      })
    );

    renderRoutes('/');

    expect(await screen.findByRole('heading', { name: 'Oturumunuz sona erdi' })).toBeInTheDocument();
  });

  it('shows the expired state when a marker exists and /me returns 401', async () => {
    window.localStorage.setItem('ks.hadSession', '1');
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).endsWith('/api/auth/me')) return jsonResponse({ title: '' }, 401);
        return jsonResponse({ status: 'healthy' });
      })
    );

    renderRoutes('/');

    expect(await screen.findByRole('heading', { name: 'Oturumunuz sona erdi' })).toBeInTheDocument();
  });

  it('does not show the expired state when /me fails with a server error', async () => {
    window.localStorage.setItem('ks.hadSession', '1');
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).endsWith('/api/auth/me')) return jsonResponse({ title: '' }, 500);
        return jsonResponse({ status: 'healthy' });
      })
    );

    renderRoutes('/');

    expect(await screen.findByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument();
    expect(
      screen.queryByRole('heading', { name: 'Oturumunuz sona erdi' })
    ).not.toBeInTheDocument();
  });

  it('redirects each role to its home after login', async () => {
    // Admin rol evine (RoleHomePage), Görüntüleyici signage ekranına (/screen) yönelir.
    const expectations: Record<string, () => Promise<HTMLElement>> = {
      Admin: async () =>
        screen.findByRole('heading', {
          name: 'Kurumsal Dijital Signage ve İSG Eğitim Uygulaması'
        }),
      Viewer: async () => screen.findByText('Sayaç yapılandırılmadı')
    };

    for (const role of ['Admin', 'Viewer'] as const) {
      vi.stubGlobal(
        'fetch',
        vi.fn(async (input: RequestInfo | URL) => {
          const url = String(input);
          if (url.endsWith('/api/auth/me')) return jsonResponse({}, 401);
          if (url.endsWith('/api/auth/antiforgery')) return jsonResponse({ token: 'token' });
          if (url.endsWith('/api/auth/login')) {
            return jsonResponse({
              user: {
                id: '1',
                username: role.toLowerCase(),
                displayName: role,
                role,
                mustChangePassword: false
              },
              mustChangePassword: false
            });
          }
          return jsonResponse(screenPayload);
        })
      );

      const view = renderRoutes('/login');
      fireEvent.change(await screen.findByLabelText('Kullanıcı adı'), {
        target: { value: role }
      });
      fireEvent.change(screen.getByLabelText('Parola'), { target: { value: 'password-123' } });
      fireEvent.click(screen.getByRole('button', { name: 'Giriş yap' }));

      expect(await expectations[role]()).toBeInTheDocument();
      view.unmount();
    }
  });

  it('lets a listed role through a multi-role guard and denies others', async () => {
    // Çok rollü guard'ın pozitif yolu: İSG Sorumlusu /safety-counter içeriğini görür...
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).endsWith('/api/auth/me')) return jsonResponse(safetySpecialist);
        return jsonResponse(screenPayload);
      })
    );

    const specialist = renderRoutes('/safety-counter');
    expect(
      await screen.findByRole('heading', { name: 'Kazasız Gün Sayacı Yönetimi' })
    ).toBeInTheDocument();
    specialist.unmount();

    // ...Görüntüleyici ise /no-permission'a düşer.
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).endsWith('/api/auth/me')) return jsonResponse(viewer);
        return jsonResponse(screenPayload);
      })
    );

    renderRoutes('/safety-counter');
    expect(await screen.findByRole('heading', { name: 'Yetkiniz yok' })).toBeInTheDocument();
  });

  it('blocks non-managers from the signage content page', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).endsWith('/api/auth/me')) return jsonResponse(safetySpecialist);
        return jsonResponse(screenPayload);
      })
    );

    const specialist = renderRoutes('/signage/content');
    expect(
      await screen.findByRole('heading', { name: 'Signage içerikleri' })
    ).toBeInTheDocument();
    specialist.unmount();

    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).endsWith('/api/auth/me')) return jsonResponse(viewer);
        return jsonResponse(screenPayload);
      })
    );

    renderRoutes('/signage/content');
    expect(await screen.findByRole('heading', { name: 'Yetkiniz yok' })).toBeInTheDocument();
  });

  it('blocks non-managers from the alert page', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).endsWith('/api/auth/me')) return jsonResponse(safetySpecialist);
        return jsonResponse(screenPayload);
      })
    );

    const specialist = renderRoutes('/signage/alert');
    expect(await screen.findByRole('heading', { name: 'Anlık uyarı' })).toBeInTheDocument();
    specialist.unmount();

    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).endsWith('/api/auth/me')) return jsonResponse(viewer);
        return jsonResponse(screenPayload);
      })
    );

    renderRoutes('/signage/alert');
    expect(await screen.findByRole('heading', { name: 'Yetkiniz yok' })).toBeInTheDocument();
  });

  it('blocks non-managers from the training page', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).endsWith('/api/auth/me')) return jsonResponse(safetySpecialist);
        return jsonResponse(screenPayload);
      })
    );

    const specialist = renderRoutes('/training');
    expect(await screen.findByRole('heading', { name: 'Canlı Eğitim' })).toBeInTheDocument();
    specialist.unmount();

    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).endsWith('/api/auth/me')) return jsonResponse(viewer);
        return jsonResponse(screenPayload);
      })
    );

    renderRoutes('/training');
    expect(await screen.findByRole('heading', { name: 'Yetkiniz yok' })).toBeInTheDocument();
  });

  it('blocks non-participants from the training join page', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).endsWith('/api/auth/me')) return jsonResponse(participant);
        return jsonResponse(screenPayload);
      })
    );

    const participantView = renderRoutes('/training/join');
    expect(
      await screen.findByRole('heading', { name: 'Canlı Eğitim Katılımı' })
    ).toBeInTheDocument();
    participantView.unmount();

    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).endsWith('/api/auth/me')) return jsonResponse(safetySpecialist);
        return jsonResponse(screenPayload);
      })
    );

    renderRoutes('/training/join');
    expect(await screen.findByRole('heading', { name: 'Yetkiniz yok' })).toBeInTheDocument();
  });

  it('blocks non-managers from the question bank page', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).endsWith('/api/auth/me')) return jsonResponse(safetySpecialist);
        return jsonResponse(screenPayload);
      })
    );

    const specialistView = renderRoutes('/quiz/questions');
    expect(await screen.findByRole('heading', { name: 'Soru Bankası' })).toBeInTheDocument();
    specialistView.unmount();

    for (const nonManager of [viewer, participant]) {
      vi.stubGlobal(
        'fetch',
        vi.fn(async (input: RequestInfo | URL) => {
          if (String(input).endsWith('/api/auth/me')) return jsonResponse(nonManager);
          return jsonResponse(screenPayload);
        })
      );

      const denied = renderRoutes('/quiz/questions');
      expect(await screen.findByRole('heading', { name: 'Yetkiniz yok' })).toBeInTheDocument();
      denied.unmount();
    }
  });

  it('blocks non-managers from the live quiz admin page', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).endsWith('/api/auth/me')) return jsonResponse(safetySpecialist);
        return jsonResponse(screenPayload);
      })
    );

    const specialistView = renderRoutes('/quiz/live');
    expect(await screen.findByRole('heading', { name: 'Canlı Sınav' })).toBeInTheDocument();
    specialistView.unmount();

    for (const nonManager of [viewer, participant]) {
      vi.stubGlobal(
        'fetch',
        vi.fn(async (input: RequestInfo | URL) => {
          if (String(input).endsWith('/api/auth/me')) return jsonResponse(nonManager);
          return jsonResponse(screenPayload);
        })
      );

      const denied = renderRoutes('/quiz/live');
      expect(await screen.findByRole('heading', { name: 'Yetkiniz yok' })).toBeInTheDocument();
      denied.unmount();
    }
  });

  it('blocks non-participants from the live quiz join page', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).endsWith('/api/auth/me')) return jsonResponse(participant);
        return jsonResponse(screenPayload);
      })
    );

    const participantView = renderRoutes('/quiz/live/join');
    expect(
      await screen.findByRole('heading', { name: 'Canlı Sınav Katılımı' })
    ).toBeInTheDocument();
    participantView.unmount();

    for (const nonParticipant of [viewer, safetySpecialist]) {
      vi.stubGlobal(
        'fetch',
        vi.fn(async (input: RequestInfo | URL) => {
          if (String(input).endsWith('/api/auth/me')) return jsonResponse(nonParticipant);
          return jsonResponse(screenPayload);
        })
      );

      const denied = renderRoutes('/quiz/live/join');
      expect(await screen.findByRole('heading', { name: 'Yetkiniz yok' })).toBeInTheDocument();
      denied.unmount();
    }
  });

  it('blocks non-managers from the quiz reports page', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).endsWith('/api/auth/me')) return jsonResponse(safetySpecialist);
        return jsonResponse(screenPayload);
      })
    );

    const specialistView = renderRoutes('/quiz/reports');
    expect(await screen.findByRole('heading', { name: 'Sınav Raporları' })).toBeInTheDocument();
    specialistView.unmount();

    for (const nonManager of [viewer, participant]) {
      vi.stubGlobal(
        'fetch',
        vi.fn(async (input: RequestInfo | URL) => {
          if (String(input).endsWith('/api/auth/me')) return jsonResponse(nonManager);
          return jsonResponse(screenPayload);
        })
      );

      const denied = renderRoutes('/quiz/reports');
      expect(await screen.findByRole('heading', { name: 'Yetkiniz yok' })).toBeInTheDocument();
      denied.unmount();
    }
  });

  it('blocks non-managers from the quiz report detail page', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).endsWith('/api/auth/me')) return jsonResponse(safetySpecialist);
        return jsonResponse(screenPayload);
      })
    );

    const specialistView = renderRoutes('/quiz/reports/session-1');
    expect(await screen.findByRole('heading', { name: 'Sınav Raporu' })).toBeInTheDocument();
    specialistView.unmount();

    for (const nonManager of [viewer, participant]) {
      vi.stubGlobal(
        'fetch',
        vi.fn(async (input: RequestInfo | URL) => {
          if (String(input).endsWith('/api/auth/me')) return jsonResponse(nonManager);
          return jsonResponse(screenPayload);
        })
      );

      const denied = renderRoutes('/quiz/reports/session-1');
      expect(await screen.findByRole('heading', { name: 'Yetkiniz yok' })).toBeInTheDocument();
      denied.unmount();
    }
  });

  it('blocks non-managers from the training reports page', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).endsWith('/api/auth/me')) return jsonResponse(safetySpecialist);
        return jsonResponse(screenPayload);
      })
    );

    const specialistView = renderRoutes('/training/reports');
    expect(await screen.findByRole('heading', { name: 'Eğitim Raporları' })).toBeInTheDocument();
    specialistView.unmount();

    for (const nonManager of [viewer, participant]) {
      vi.stubGlobal(
        'fetch',
        vi.fn(async (input: RequestInfo | URL) => {
          if (String(input).endsWith('/api/auth/me')) return jsonResponse(nonManager);
          return jsonResponse(screenPayload);
        })
      );

      const denied = renderRoutes('/training/reports');
      expect(await screen.findByRole('heading', { name: 'Yetkiniz yok' })).toBeInTheDocument();
      denied.unmount();
    }
  });

  it('weather settings route is limited to managers', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).endsWith('/api/auth/me')) return jsonResponse(safetySpecialist);
        return jsonResponse(screenPayload);
      })
    );

    const specialistView = renderRoutes('/signage/weather');
    expect(
      await screen.findByRole('heading', { name: 'Hava durumu ayarları' })
    ).toBeInTheDocument();
    specialistView.unmount();

    for (const nonManager of [viewer, participant]) {
      vi.stubGlobal(
        'fetch',
        vi.fn(async (input: RequestInfo | URL) => {
          if (String(input).endsWith('/api/auth/me')) return jsonResponse(nonManager);
          return jsonResponse(screenPayload);
        })
      );

      const denied = renderRoutes('/signage/weather');
      expect(await screen.findByRole('heading', { name: 'Yetkiniz yok' })).toBeInTheDocument();
      denied.unmount();
    }
  });

  it('audit log route is limited to admin', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).endsWith('/api/auth/me')) return jsonResponse(admin);
        return jsonResponse(screenPayload);
      })
    );

    const adminView = renderRoutes('/admin/audit');
    expect(await screen.findByRole('heading', { name: 'Denetim Kayıtları' })).toBeInTheDocument();
    adminView.unmount();

    for (const nonAdmin of [safetySpecialist, viewer, participant]) {
      vi.stubGlobal(
        'fetch',
        vi.fn(async (input: RequestInfo | URL) => {
          if (String(input).endsWith('/api/auth/me')) return jsonResponse(nonAdmin);
          return jsonResponse(screenPayload);
        })
      );

      const denied = renderRoutes('/admin/audit');
      expect(await screen.findByRole('heading', { name: 'Yetkiniz yok' })).toBeInTheDocument();
      denied.unmount();
    }
  });

  it('consent route admits personnel and denies viewer', async () => {
    for (const allowed of [admin, safetySpecialist, participant]) {
      vi.stubGlobal(
        'fetch',
        vi.fn(async (input: RequestInfo | URL) => {
          if (String(input).endsWith('/api/auth/me')) return jsonResponse(allowed);
          return jsonResponse(screenPayload);
        })
      );

      const view = renderRoutes('/consent');
      expect(await screen.findByRole('heading', { name: 'Açık Rıza' })).toBeInTheDocument();
      view.unmount();
    }

    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).endsWith('/api/auth/me')) return jsonResponse(viewer);
        return jsonResponse(screenPayload);
      })
    );

    renderRoutes('/consent');
    expect(await screen.findByRole('heading', { name: 'Yetkiniz yok' })).toBeInTheDocument();
  });

  it('consent records route is limited to admin', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).endsWith('/api/auth/me')) return jsonResponse(admin);
        return jsonResponse(screenPayload);
      })
    );

    const adminView = renderRoutes('/admin/consent');
    expect(await screen.findByRole('heading', { name: 'Rıza Kayıtları' })).toBeInTheDocument();
    adminView.unmount();

    for (const nonAdmin of [safetySpecialist, viewer, participant]) {
      vi.stubGlobal(
        'fetch',
        vi.fn(async (input: RequestInfo | URL) => {
          if (String(input).endsWith('/api/auth/me')) return jsonResponse(nonAdmin);
          return jsonResponse(screenPayload);
        })
      );

      const denied = renderRoutes('/admin/consent');
      expect(await screen.findByRole('heading', { name: 'Yetkiniz yok' })).toBeInTheDocument();
      denied.unmount();
    }
  });

  it('blocks non-managers from the training report detail page', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).endsWith('/api/auth/me')) return jsonResponse(safetySpecialist);
        return jsonResponse(screenPayload);
      })
    );

    const specialistView = renderRoutes('/training/reports/session-1');
    expect(await screen.findByRole('heading', { name: 'Eğitim Raporu' })).toBeInTheDocument();
    specialistView.unmount();

    for (const nonManager of [viewer, participant]) {
      vi.stubGlobal(
        'fetch',
        vi.fn(async (input: RequestInfo | URL) => {
          if (String(input).endsWith('/api/auth/me')) return jsonResponse(nonManager);
          return jsonResponse(screenPayload);
        })
      );

      const denied = renderRoutes('/training/reports/session-1');
      expect(await screen.findByRole('heading', { name: 'Yetkiniz yok' })).toBeInTheDocument();
      denied.unmount();
    }
  });
});
