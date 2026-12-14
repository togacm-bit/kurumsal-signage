import { act, fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { NoPermissionPage } from '../errors/NoPermissionPage';
import { SessionExpiredPage } from '../errors/SessionExpiredPage';
import { RoleHomePage } from '../home/RoleHomePage';
import { AuthProvider } from './AuthContext';
import { LoginPage } from './LoginPage';
import { RequireAuth, RequireRole } from './RequireAuth';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

const viewer = {
  id: '2',
  username: 'viewer',
  displayName: 'Ekran',
  role: 'Viewer',
  mustChangePassword: false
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
          <Route path="/no-permission" element={<NoPermissionPage />} />
          <Route path="/session-expired" element={<SessionExpiredPage />} />
          <Route
            path="/admin/users"
            element={
              <RequireAuth>
                <RequireRole role="Admin">
                  <h1>Kullanıcı yönetimi</h1>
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

  it('redirects each role to its home after login', async () => {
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
          return jsonResponse({ status: 'healthy' });
        })
      );

      const view = renderRoutes('/login');
      fireEvent.change(await screen.findByLabelText('Kullanıcı adı'), {
        target: { value: role }
      });
      fireEvent.change(screen.getByLabelText('Parola'), { target: { value: 'password-123' } });
      fireEvent.click(screen.getByRole('button', { name: 'Giriş yap' }));

      expect(
        await screen.findByRole('heading', {
          name: 'Kurumsal Dijital Signage ve İSG Eğitim Uygulaması'
        })
      ).toBeInTheDocument();
      view.unmount();
    }
  });
});
