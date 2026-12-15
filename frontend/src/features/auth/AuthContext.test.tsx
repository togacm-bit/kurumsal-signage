import { act, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AuthProvider, useAuth } from './AuthContext';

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

function Probe() {
  const { state, signIn } = useAuth();
  return (
    <div>
      <span data-testid="state-kind">{state.kind}</span>
      <button type="button" onClick={() => void signIn('viewer', 'password-123')}>
        oturum aç
      </button>
    </div>
  );
}

describe('AuthProvider startup load', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
    window.localStorage.clear();
  });

  it('keeps a successful sign-in when the startup /me response arrives late with 401', async () => {
    let resolveMe!: (response: Response) => void;
    const meResponse = new Promise<Response>((resolve) => {
      resolveMe = resolve;
    });

    vi.stubGlobal(
      'fetch',
      vi.fn((input: RequestInfo | URL) => {
        const url = String(input);
        if (url.endsWith('/api/auth/me')) return meResponse;
        if (url.endsWith('/api/auth/antiforgery')) {
          return Promise.resolve(jsonResponse({ token: 'token' }));
        }
        if (url.endsWith('/api/auth/login')) {
          return Promise.resolve(
            jsonResponse({ user: viewer, mustChangePassword: false })
          );
        }
        return Promise.resolve(jsonResponse({ status: 'healthy' }));
      })
    );

    render(
      <MemoryRouter>
        <AuthProvider>
          <Probe />
        </AuthProvider>
      </MemoryRouter>
    );

    // The startup load is still pending while the user signs in successfully.
    expect(screen.getByTestId('state-kind')).toHaveTextContent('loading');
    fireEvent.click(screen.getByRole('button', { name: 'oturum aç' }));
    await waitFor(() =>
      expect(screen.getByTestId('state-kind')).toHaveTextContent('authenticated')
    );

    // The stale /me request finally fails with 401 after the successful sign-in.
    await act(async () => {
      resolveMe(jsonResponse({}, 401));
      await meResponse;
    });

    expect(screen.getByTestId('state-kind')).toHaveTextContent('authenticated');
  });
});
