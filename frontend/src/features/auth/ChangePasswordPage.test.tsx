import { waitFor, fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AuthProvider } from './AuthContext';
import { ChangePasswordPage } from './ChangePasswordPage';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

function renderPage() {
  return render(
    <MemoryRouter initialEntries={['/change-password']}>
      <AuthProvider>
        <Routes>
          <Route path="/change-password" element={<ChangePasswordPage />} />
          <Route path="/" element={<h1>Ana sayfa</h1>} />
        </Routes>
      </AuthProvider>
    </MemoryRouter>
  );
}

describe('ChangePasswordPage', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('shows the Turkish policy error from the server', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url.endsWith('/api/auth/me')) {
          return jsonResponse({
            id: '1',
            username: 'admin',
            displayName: 'Yönetici',
            role: 'Admin',
            mustChangePassword: true
          });
        }
        if (url.endsWith('/api/auth/antiforgery')) return jsonResponse({ token: 'token' });
        return jsonResponse({ title: 'Parola en az 8 karakter olmalıdır.' }, 400);
      })
    );

    renderPage();
    fireEvent.change(await screen.findByLabelText('Mevcut parola'), { target: { value: 'old-pass' } });
    fireEvent.change(screen.getByLabelText('Yeni parola'), { target: { value: 'short' } });
    fireEvent.click(screen.getByRole('button', { name: 'Parolayı değiştir' }));

    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Parola en az 8 karakter olmalıdır.'));
  });

  it('returns to the role home after a successful change', async () => {
    let meCalls = 0;
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url.endsWith('/api/auth/me')) {
          meCalls += 1;
          return jsonResponse({
            id: '1',
            username: 'admin',
            displayName: 'Yönetici',
            role: 'Admin',
            mustChangePassword: meCalls === 1
          });
        }
        if (url.endsWith('/api/auth/antiforgery')) return jsonResponse({ token: 'token' });
        return new Response(null, { status: 204 });
      })
    );

    renderPage();
    fireEvent.change(await screen.findByLabelText('Mevcut parola'), { target: { value: 'old-pass-123' } });
    fireEvent.change(screen.getByLabelText('Yeni parola'), { target: { value: 'new-pass-123' } });
    fireEvent.click(screen.getByRole('button', { name: 'Parolayı değiştir' }));

    expect(await screen.findByRole('heading', { name: 'Ana sayfa' })).toBeInTheDocument();
  });
});
