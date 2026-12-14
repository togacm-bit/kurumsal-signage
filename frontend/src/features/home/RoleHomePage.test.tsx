import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AuthProvider } from '../auth/AuthContext';
import { RoleHomePage } from './RoleHomePage';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

describe('RoleHomePage', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('shows the signed-in role, health indicator and the admin link', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url.endsWith('/api/auth/me')) {
          return jsonResponse({
            id: '1',
            username: 'admin',
            displayName: 'Sistem Yöneticisi',
            role: 'Admin',
            mustChangePassword: false
          });
        }
        return jsonResponse({ status: 'healthy', timestampUtc: '2026-12-14T10:00:00Z' });
      })
    );

    render(
      <MemoryRouter>
        <AuthProvider>
          <RoleHomePage />
        </AuthProvider>
      </MemoryRouter>
    );

    expect(await screen.findByText(/Hoş geldiniz/)).toBeInTheDocument();
    expect(screen.getByText(/\(Yönetici\)/)).toBeInTheDocument();
    expect(await screen.findByText('Sistem Hazır')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Kullanıcı yönetimi' })).toBeInTheDocument();
  });
});
