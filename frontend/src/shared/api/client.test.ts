import { afterEach, describe, expect, it, vi } from 'vitest';
import { ApiError, apiRequest } from './client';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

describe('apiRequest', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('attaches the antiforgery token to mutating requests', async () => {
    const fetchMock = vi.fn(async (input: RequestInfo | URL, _init?: RequestInit) => {
      const url = String(input);
      if (url.endsWith('/api/auth/antiforgery')) {
        return jsonResponse({ token: 'csrf-token' });
      }

      return jsonResponse({ ok: true });
    });
    vi.stubGlobal('fetch', fetchMock);

    await apiRequest('/api/users', { method: 'POST', body: { username: 'ali' } });

    const postCall = fetchMock.mock.calls.find(([input]) => String(input).endsWith('/api/users'));
    const requestInit = postCall?.[1] as unknown as RequestInit;
    expect(new Headers(requestInit.headers).get('X-XSRF-TOKEN')).toBe('csrf-token');
  });

  it('throws an ApiError carrying the ProblemDetails title', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).endsWith('/api/auth/antiforgery')) {
          return jsonResponse({ token: 'csrf-token' });
        }

        return jsonResponse({ title: 'Bu kullanıcı adı zaten kullanılıyor.' }, 400);
      })
    );

    await expect(
      apiRequest('/api/users', { method: 'POST', body: {} })
    ).rejects.toEqual(
      expect.objectContaining({ status: 400, title: 'Bu kullanıcı adı zaten kullanılıyor.' })
    );
  });

  it('announces an expired session on 401 unless asked not to', async () => {
    const listener = vi.fn();
    window.addEventListener('auth:unauthorized', listener);
    vi.stubGlobal('fetch', vi.fn(async () => jsonResponse({}, 401)));

    await expect(apiRequest('/api/auth/me')).rejects.toBeInstanceOf(ApiError);
    expect(listener).toHaveBeenCalledTimes(1);

    listener.mockClear();
    await expect(
      apiRequest('/api/auth/me', { skipUnauthorizedEvent: true })
    ).rejects.toBeInstanceOf(ApiError);
    expect(listener).not.toHaveBeenCalled();

    window.removeEventListener('auth:unauthorized', listener);
  });
});
