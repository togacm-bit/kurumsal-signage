import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { SignageAlertAdminPage } from './SignageAlertAdminPage';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

interface AlertView {
  level: 'Info' | 'Warning' | 'Critical';
  title: string;
  message: string;
  sentAtUtc: string;
  expiresAtUtc: string;
  remainingSeconds: number;
}

function alertView(overrides: Partial<AlertView> = {}): AlertView {
  return {
    level: 'Warning',
    title: 'Bakım uyarısı',
    message: 'Hattında bakım yapılacak.',
    sentAtUtc: '2026-12-17T10:00:00Z',
    expiresAtUtc: '2026-12-17T10:00:20Z',
    remainingSeconds: 20,
    ...overrides
  };
}

interface ApiHandlers {
  active: () => Response | Promise<Response>;
  send?: (body: Record<string, unknown>) => Response | Promise<Response>;
  cancel?: () => Response | Promise<Response>;
}

function stubApi(handlers: ApiHandlers) {
  return vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input);
    const method = init?.method ?? 'GET';
    if (url.endsWith('/api/auth/antiforgery')) return jsonResponse({ token: 'token' });
    if (url.endsWith('/api/signage/alerts/active') && method === 'GET') return handlers.active();
    if (url.endsWith('/api/signage/alerts') && method === 'POST') {
      const body = JSON.parse(String(init?.body)) as Record<string, unknown>;
      return handlers.send?.(body) ?? jsonResponse({}, 500);
    }
    if (url.endsWith('/api/signage/alerts/active') && method === 'DELETE') {
      return handlers.cancel?.() ?? new Response(null, { status: 204 });
    }
    return jsonResponse({}, 404);
  });
}

describe('SignageAlertAdminPage', () => {
  afterEach(() => {
    vi.useRealTimers();
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('renders loading, no active alert, active alert and error states', async () => {
    vi.stubGlobal('fetch', vi.fn(() => new Promise<Response>(() => {})));
    const loadingView = render(<SignageAlertAdminPage />);
    expect(screen.getByRole('status')).toHaveTextContent('Yükleniyor...');
    loadingView.unmount();

    vi.stubGlobal('fetch', stubApi({ active: () => jsonResponse({ alert: null }) }));
    const emptyView = render(<SignageAlertAdminPage />);
    expect(await screen.findByText('Aktif uyarı yok')).toBeInTheDocument();
    emptyView.unmount();

    vi.stubGlobal(
      'fetch',
      stubApi({ active: () => jsonResponse({ alert: alertView({ level: 'Critical', title: 'Tahliye' }) }) })
    );
    const activeView = render(<SignageAlertAdminPage />);
    expect(await screen.findByText('Tahliye')).toBeInTheDocument();
    const activeCard = screen.getByText('Tahliye').closest('[data-level]') as HTMLElement;
    expect(within(activeCard).getByText('Acil')).toBeInTheDocument();
    expect(within(activeCard).getByText('Hattında bakım yapılacak.')).toBeInTheDocument();
    expect(within(activeCard).getByText('Kalan süre (saniye):')).toBeInTheDocument();
    expect(within(activeCard).getByRole('button', { name: 'Uyarıyı kaldır' })).toBeInTheDocument();
    activeView.unmount();

    vi.stubGlobal(
      'fetch',
      stubApi({ active: () => jsonResponse({ title: 'Sunucu hatası oluştu.' }, 500) })
    );
    render(<SignageAlertAdminPage />);
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Sunucu hatası oluştu.'));
  });

  it('shows validation error in Turkish and keeps entered values', async () => {
    vi.stubGlobal(
      'fetch',
      stubApi({
        active: () => jsonResponse({ alert: null }),
        send: () => jsonResponse({ title: 'Uyarı başlığı en fazla 120 karakter olabilir.' }, 400)
      })
    );

    render(<SignageAlertAdminPage />);
    await screen.findByText('Aktif uyarı yok');

    fireEvent.change(screen.getByLabelText('Seviye'), { target: { value: 'Critical' } });
    fireEvent.change(screen.getByLabelText('Başlık'), { target: { value: 'Korunacak başlık' } });
    fireEvent.change(screen.getByLabelText('Mesaj'), { target: { value: 'Korunacak mesaj' } });
    fireEvent.change(screen.getByLabelText('Ekranda kalma süresi (saniye)'), {
      target: { value: '45' }
    });
    fireEvent.click(screen.getByRole('button', { name: 'Uyarı gönder' }));

    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent(
      'Uyarı başlığı en fazla 120 karakter olabilir.'
    ));
    expect(screen.getByLabelText('Seviye')).toHaveValue('Critical');
    expect(screen.getByLabelText('Başlık')).toHaveValue('Korunacak başlık');
    expect(screen.getByLabelText('Mesaj')).toHaveValue('Korunacak mesaj');
    expect(screen.getByLabelText('Ekranda kalma süresi (saniye)')).toHaveValue(45);
  });

  it('sends an alert and shows saving and success states', async () => {
    let capturedBody: Record<string, unknown> | null = null;
    let resolveSend: ((response: Response) => void) | null = null;
    const fetchMock = stubApi({
      active: () => jsonResponse({ alert: null }),
      send: (body) => {
        capturedBody = body;
        return new Promise<Response>((resolve) => {
          resolveSend = resolve;
        });
      }
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<SignageAlertAdminPage />);
    await screen.findByText('Aktif uyarı yok');

    fireEvent.change(screen.getByLabelText('Seviye'), { target: { value: 'Warning' } });
    fireEvent.change(screen.getByLabelText('Başlık'), { target: { value: 'Yangın tatbikatı' } });
    fireEvent.change(screen.getByLabelText('Mesaj'), {
      target: { value: 'Bugün 14:00te tatbikat yapılacaktır.' }
    });
    fireEvent.change(screen.getByLabelText('Ekranda kalma süresi (saniye)'), {
      target: { value: '45' }
    });
    fireEvent.click(screen.getByRole('button', { name: 'Uyarı gönder' }));

    const savingButton = await screen.findByRole('button', { name: 'Gönderiliyor...' });
    expect(savingButton).toBeDisabled();
    expect(capturedBody).toEqual({
      level: 'Warning',
      title: 'Yangın tatbikatı',
      message: 'Bugün 14:00te tatbikat yapılacaktır.',
      durationSeconds: 45
    });

    resolveSend!(
      jsonResponse(
        alertView({
          level: 'Warning',
          title: 'Yangın tatbikatı',
          message: 'Bugün 14:00te tatbikat yapılacaktır.',
          remainingSeconds: 45
        })
      )
    );

    expect(await screen.findByText('Uyarı gönderildi.', { selector: 'p' })).toBeInTheDocument();
    expect(screen.getByText('Yangın tatbikatı')).toBeInTheDocument();
    expect(screen.getByLabelText('Başlık')).toHaveValue('');
    expect(screen.getByLabelText('Mesaj')).toHaveValue('');
    const postCall = fetchMock.mock.calls.find(
      ([input, init]) =>
        String(input).endsWith('/api/signage/alerts') && init?.method === 'POST'
    );
    const headers = postCall?.[1]?.headers as Headers;
    expect(headers.get('X-XSRF-TOKEN')).toBe('token');
  });

  it('cancels the active alert and shows remaining time', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    let deleted = false;
    vi.stubGlobal(
      'fetch',
      stubApi({
        active: () => jsonResponse({ alert: alertView({ remainingSeconds: 20 }) }),
        cancel: () => {
          deleted = true;
          return new Response(null, { status: 204 });
        }
      })
    );

    render(<SignageAlertAdminPage />);
    expect(await screen.findByText('Bakım uyarısı')).toBeInTheDocument();

    const card = screen.getByText('Bakım uyarısı').closest('div')!;
    expect(within(card).getByText('20')).toBeInTheDocument();

    await act(async () => {
      await vi.advanceTimersByTimeAsync(3000);
    });
    expect(within(card).getByText('17')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Uyarıyı kaldır' }));

    expect(await screen.findByText('Uyarı kaldırıldı.', { selector: 'p' })).toBeInTheDocument();
    expect(deleted).toBe(true);
    expect(screen.getByText('Aktif uyarı yok')).toBeInTheDocument();
    expect(screen.queryByText('Bakım uyarısı')).not.toBeInTheDocument();
  });

  it('refreshes to no active alert when the countdown ends', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    let activeCalls = 0;
    const fetchMock = stubApi({
      active: () => {
        activeCalls += 1;
        return jsonResponse({
          alert: activeCalls === 1 ? alertView({ remainingSeconds: 2 }) : null
        });
      }
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<SignageAlertAdminPage />);
    expect(await screen.findByText('Bakım uyarısı')).toBeInTheDocument();

    await act(async () => {
      await vi.advanceTimersByTimeAsync(2000);
    });

    await waitFor(() => expect(screen.getByText('Aktif uyarı yok')).toBeInTheDocument());
    expect(screen.queryByText('Bakım uyarısı')).not.toBeInTheDocument();
    expect(activeCalls).toBe(2);
  });

  it('rejects non-integer duration in Turkish without calling the API', async () => {
    const fetchMock = stubApi({ active: () => jsonResponse({ alert: null }) });
    vi.stubGlobal('fetch', fetchMock);

    render(<SignageAlertAdminPage />);
    await screen.findByText('Aktif uyarı yok');

    fireEvent.change(screen.getByLabelText('Başlık'), { target: { value: 'Başlık' } });
    fireEvent.change(screen.getByLabelText('Mesaj'), { target: { value: 'Mesaj' } });
    fireEvent.change(screen.getByLabelText('Ekranda kalma süresi (saniye)'), {
      target: { value: '12.5' }
    });
    fireEvent.click(screen.getByRole('button', { name: 'Uyarı gönder' }));

    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent(
      'Süre 10 ile 300 saniye arasında bir tam sayı olmalıdır.'
    ));
    expect(screen.getByLabelText('Ekranda kalma süresi (saniye)')).toHaveValue(12.5);
    expect(
      fetchMock.mock.calls.some(
        ([input, init]) => String(input).endsWith('/api/signage/alerts') && init?.method === 'POST'
      )
    ).toBe(false);
  });

  it('has labeled fields and announces validation errors', async () => {
    vi.stubGlobal(
      'fetch',
      stubApi({
        active: () => jsonResponse({ alert: null }),
        send: () => jsonResponse({ title: 'Uyarı başlığı zorunludur.' }, 400)
      })
    );

    render(<SignageAlertAdminPage />);
    await screen.findByText('Aktif uyarı yok');

    const levelSelect = screen.getByLabelText('Seviye');
    const titleInput = screen.getByLabelText('Başlık');
    const messageInput = screen.getByLabelText('Mesaj');
    const durationInput = screen.getByLabelText('Ekranda kalma süresi (saniye)');
    for (const control of [levelSelect, titleInput, messageInput, durationInput]) {
      expect(control).toBeVisible();
      expect(control).not.toHaveAttribute('tabindex', '-1');
    }

    const formElement = titleInput.closest('form')!;
    const submitButton = within(formElement).getByRole('button', { name: 'Uyarı gönder' });
    expect(submitButton).toHaveAttribute('type', 'submit');
    expect(submitButton).toBeEnabled();

    fireEvent.submit(formElement);
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Uyarı başlığı zorunludur.'));
    expect(screen.getByLabelText('Seviye')).toHaveValue('Info');
  });

  it('presents the active alert in a tone badge and board panels', async () => {
    vi.stubGlobal(
      'fetch',
      stubApi({
        active: () =>
          jsonResponse({
            alert: alertView({ level: 'Critical', title: 'Tahliye', message: 'Binayı terk edin.' })
          })
      })
    );

    render(<SignageAlertAdminPage />);

    const card = (await screen.findByText('Tahliye')).closest('[data-level]') as HTMLElement;
    expect(card).toHaveClass('ks-alert-card');
    expect(card).toHaveAttribute('data-level', 'Critical');
    const badge = within(card).getByText('Acil');
    expect(badge).toHaveClass('ks-status-badge');
    expect(badge).toHaveAttribute('data-tone', 'critical');
    expect(within(card).getByText('Binayı terk edin.')).toHaveClass('ks-alert-card__message');
    expect(document.querySelector('.ks-page-header')).not.toBeNull();
    expect(
      screen.getByRole('heading', { name: 'Aktif uyarı' }).closest('.ks-panel')
    ).not.toBeNull();
    expect(
      screen.getByRole('heading', { name: 'Uyarı gönder' }).closest('.ks-panel')
    ).not.toBeNull();
    expect(document.getElementById('alert-level')).toHaveClass('ks-field__control');
  });
});
