import { waitFor, fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AuthProvider } from './AuthContext';
import { LoginPage } from './LoginPage';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

function renderLogin() {
  return render(
    <MemoryRouter initialEntries={['/login']}>
      <AuthProvider>
        <Routes>
          <Route path="/login" element={<LoginPage />} />
          <Route path="/change-password" element={<h1>Parolanızı değiştirin</h1>} />
          <Route path="/" element={<h1>Ana sayfa</h1>} />
        </Routes>
      </AuthProvider>
    </MemoryRouter>
  );
}

describe('LoginPage', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('shows generic Turkish error on wrong credentials', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url.endsWith('/api/auth/me')) return jsonResponse({}, 401);
        if (url.endsWith('/api/auth/antiforgery')) return jsonResponse({ token: 'token' });
        return jsonResponse({ title: 'Kullanıcı adı veya parola hatalı.' }, 401);
      })
    );

    renderLogin();
    fireEvent.change(screen.getByLabelText('Kullanıcı adı'), { target: { value: 'admin' } });
    fireEvent.change(screen.getByLabelText('Parola'), { target: { value: 'wrong' } });
    fireEvent.click(screen.getByRole('button', { name: 'Giriş yap' }));

    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Kullanıcı adı veya parola hatalı.'));
  });

  it('shows loading state while signing in', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url.endsWith('/api/auth/me')) return jsonResponse({}, 401);
        if (url.endsWith('/api/auth/antiforgery')) return jsonResponse({ token: 'token' });
        return new Promise<Response>(() => {});
      })
    );

    renderLogin();
    fireEvent.change(screen.getByLabelText('Kullanıcı adı'), { target: { value: 'admin' } });
    fireEvent.change(screen.getByLabelText('Parola'), { target: { value: 'admin-pass-123' } });
    fireEvent.click(screen.getByRole('button', { name: 'Giriş yap' }));

    expect(screen.getByRole('status')).toHaveTextContent(/yükleniyor/i);
  });

  it('redirects to password change when required', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url.endsWith('/api/auth/me')) return jsonResponse({}, 401);
        if (url.endsWith('/api/auth/antiforgery')) return jsonResponse({ token: 'token' });
        return jsonResponse({
          user: {
            id: '1',
            username: 'admin',
            displayName: 'Yönetici',
            role: 'Admin',
            mustChangePassword: true
          },
          mustChangePassword: true
        });
      })
    );

    renderLogin();
    fireEvent.change(screen.getByLabelText('Kullanıcı adı'), { target: { value: 'admin' } });
    fireEvent.change(screen.getByLabelText('Parola'), { target: { value: 'admin-pass-123' } });
    fireEvent.click(screen.getByRole('button', { name: 'Giriş yap' }));

    expect(await screen.findByRole('heading', { name: 'Parolanızı değiştirin' })).toBeInTheDocument();
  });
});
