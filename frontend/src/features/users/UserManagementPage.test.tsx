import { waitFor, fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { UserManagementPage } from './UserManagementPage';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

const users = [
  {
    id: '1',
    username: 'ali',
    displayName: 'Ali Veli',
    role: 'Participant',
    isActive: true,
    mustChangePassword: false
  }
];

describe('UserManagementPage', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('lists users and shows the Turkish duplicate error from the server', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
        const url = String(input);
        if (url.endsWith('/api/auth/antiforgery')) return jsonResponse({ token: 'token' });
        if (url.endsWith('/api/users') && (init?.method ?? 'GET') === 'GET') {
          return jsonResponse(users);
        }
        return jsonResponse({ title: 'Bu kullanıcı adı zaten kullanılıyor.' }, 400);
      })
    );

    render(
      <MemoryRouter>
        <UserManagementPage />
      </MemoryRouter>
    );

    expect(await screen.findByText('Ali Veli')).toBeInTheDocument();
    expect(screen.getByText('ali')).toBeInTheDocument();

    fireEvent.change(screen.getByLabelText('Kullanıcı adı'), { target: { value: 'ali' } });
    fireEvent.change(screen.getByLabelText('Görünen ad'), { target: { value: 'Ali Veli' } });
    fireEvent.change(screen.getByLabelText('Geçici parola'), {
      target: { value: 'temporary-pass-123' }
    });
    fireEvent.click(screen.getByRole('button', { name: 'Kullanıcı oluştur' }));

    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent(
      'Bu kullanıcı adı zaten kullanılıyor.'
    ));
  });
});
