import { afterEach, describe, expect, it, vi } from 'vitest';
import { ApiError, apiRequest, updateWeatherSettings } from './client';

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

describe('updateWeatherSettings', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  async function sentBody(...args: Parameters<typeof updateWeatherSettings>) {
    const fetchMock = vi.fn(async (input: RequestInfo | URL, _init?: RequestInit) => {
      if (String(input).endsWith('/api/auth/antiforgery')) {
        return jsonResponse({ token: 'csrf-token' });
      }

      return jsonResponse({ details: ['humidity'], location: null });
    });
    vi.stubGlobal('fetch', fetchMock);

    await updateWeatherSettings(...args);

    const putCall = fetchMock.mock.calls.find(
      ([input, init]) =>
        String(input).endsWith('/api/signage/weather/settings') && init?.method === 'PUT'
    );
    expect(putCall).toBeDefined();
    return JSON.parse(String((putCall![1] as RequestInit).body)) as Record<string, unknown>;
  }

  it('omits the location field when no location argument is given', async () => {
    const body = await sentBody(['humidity']);

    expect(body).toEqual({ details: ['humidity'] });
    expect(body).not.toHaveProperty('location');
  });

  it('sends an explicit null location to clear the saved location', async () => {
    const body = await sentBody(['humidity'], null);

    expect(body).toEqual({ details: ['humidity'], location: null });
  });

  it('sends the selected location object', async () => {
    const location = { name: 'İstanbul', latitude: 41.0083, longitude: 28.9784 };
    const body = await sentBody(['humidity'], location);

    expect(body).toEqual({ details: ['humidity'], location });
  });
});
