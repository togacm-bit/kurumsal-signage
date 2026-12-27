import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { WeatherSettingsPage } from './WeatherSettingsPage';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

const detailLabels = ['Hissedilen sıcaklık', 'Nem', 'Rüzgâr hızı', 'Rüzgâr yönü', 'Yağış'];

function stubApi(handlers: {
  get?: () => Response | Promise<Response>;
  put?: (body: { details: string[] }) => Response | Promise<Response>;
}) {
  return vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input);
    const method = init?.method ?? 'GET';
    if (url.endsWith('/api/auth/antiforgery')) return jsonResponse({ token: 'token' });
    if (url.endsWith('/api/signage/weather/settings') && method === 'GET') {
      return (handlers.get ?? (() => jsonResponse({ details: [] })))();
    }
    if (url.endsWith('/api/signage/weather/settings') && method === 'PUT') {
      const body = JSON.parse(String(init?.body ?? '{}')) as { details: string[] };
      return (handlers.put ?? ((received) => jsonResponse({ details: received.details })))(body);
    }
    return jsonResponse({}, 404);
  });
}

function putCalls(fetchMock: ReturnType<typeof stubApi>) {
  return fetchMock.mock.calls.filter(
    ([input, init]) =>
      String(input).endsWith('/api/signage/weather/settings') && init?.method === 'PUT'
  );
}

describe('WeatherSettingsPage', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('renders loading, saved form and load error states', async () => {
    vi.stubGlobal('fetch', vi.fn(() => new Promise<Response>(() => {})));
    const loadingView = render(<WeatherSettingsPage />);
    expect(screen.getByRole('status')).toHaveTextContent('Yükleniyor...');
    loadingView.unmount();

    vi.stubGlobal(
      'fetch',
      stubApi({ get: () => jsonResponse({ details: ['humidity', 'wind-direction'] }) })
    );
    const formView = render(<WeatherSettingsPage />);
    expect(await screen.findByLabelText('Nem')).toBeChecked();
    expect(screen.getByLabelText('Rüzgâr yönü')).toBeChecked();
    expect(screen.getByLabelText('Hissedilen sıcaklık')).not.toBeChecked();
    expect(screen.getByLabelText('Rüzgâr hızı')).not.toBeChecked();
    expect(screen.getByLabelText('Yağış')).not.toBeChecked();
    expect(screen.getByRole('heading', { name: 'Hava durumu ayarları' })).toBeInTheDocument();
    formView.unmount();

    let fetches = 0;
    vi.stubGlobal(
      'fetch',
      stubApi({
        get: () => {
          fetches += 1;
          return fetches === 1
            ? jsonResponse({ title: 'Sunucu hatası' }, 500)
            : jsonResponse({ details: ['precipitation'] });
        }
      })
    );
    render(<WeatherSettingsPage />);
    const alert = screen.getByRole('alert');
    await waitFor(() =>
      expect(alert).toHaveTextContent('Hava durumu ayarları yüklenemedi. Lütfen tekrar deneyin.')
    );
    fireEvent.click(screen.getByRole('button', { name: 'Tekrar dene' }));
    expect(await screen.findByLabelText('Yağış')).toBeChecked();
  });

  it('saves selection, shows status and keeps selection on save error', async () => {
    let failSave = false;
    const fetchMock = stubApi({
      get: () => jsonResponse({ details: ['humidity'] }),
      put: (body) =>
        failSave
          ? jsonResponse({ title: 'Geçersiz hava durumu detayı.' }, 400)
          : jsonResponse({ details: body.details })
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<WeatherSettingsPage />);
    expect(await screen.findByLabelText('Nem')).toBeChecked();

    fireEvent.click(screen.getByLabelText('Nem'));
    fireEvent.click(screen.getByLabelText('Yağış'));
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent(
      'Hava durumu ayarları kaydedildi.'
    ));
    expect(putCalls(fetchMock)).toHaveLength(1);
    const sent = JSON.parse(String(putCalls(fetchMock)[0][1]?.body)) as { details: string[] };
    expect(sent.details).toEqual(['precipitation']);

    // Kaydetme hatasında Türkçe alert gösterilir ve kullanıcının seçimi korunur.
    failSave = true;
    fireEvent.click(screen.getByLabelText('Rüzgâr hızı'));
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Geçersiz hava durumu detayı.'));
    expect(screen.getByLabelText('Yağış')).toBeChecked();
    expect(screen.getByLabelText('Rüzgâr hızı')).toBeChecked();
    expect(screen.getByLabelText('Nem')).not.toBeChecked();
  });

  it('shows forbidden state', async () => {
    vi.stubGlobal(
      'fetch',
      stubApi({ get: () => jsonResponse({ title: 'Bu işlem için yetkiniz yok.' }, 403) })
    );

    render(<WeatherSettingsPage />);

    expect(
      await screen.findByRole('heading', { name: 'Yetkiniz yok' })
    ).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Kaydet' })).not.toBeInTheDocument();
  });

  it('has labeled checkboxes operable by keyboard', async () => {
    vi.stubGlobal('fetch', stubApi({ get: () => jsonResponse({ details: [] }) }));

    render(<WeatherSettingsPage />);

    await screen.findByRole('button', { name: 'Kaydet' });
    for (const label of detailLabels) {
      const checkbox = screen.getByRole('checkbox', { name: label });
      expect(checkbox).not.toBeChecked();
      checkbox.focus();
      expect(checkbox).toHaveFocus();
      fireEvent.click(checkbox);
      expect(checkbox).toBeChecked();
    }

    await waitFor(() => {
      expect(screen.getAllByRole('checkbox')).toHaveLength(5);
    });
  });

  it('disables save while saving and renders the board panel and checkbox group', async () => {
    let resolvePut: ((response: Response) => void) | null = null;
    vi.stubGlobal(
      'fetch',
      stubApi({
        get: () => jsonResponse({ details: ['humidity'] }),
        put: () =>
          new Promise<Response>((resolve) => {
            resolvePut = resolve;
          })
      })
    );

    render(<WeatherSettingsPage />);

    expect(await screen.findByLabelText('Nem')).toBeChecked();
    expect(screen.getByRole('group', { name: 'Hava durumu ayarları' })).toBeInTheDocument();
    expect(document.querySelector('.ks-panel .ks-checkbox-list')).not.toBeNull();
    expect(document.querySelector('.ks-page-header')).not.toBeNull();

    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));
    const saving = await screen.findByRole('button', { name: 'Kaydediliyor...' });
    expect(saving).toBeDisabled();

    resolvePut!(jsonResponse({ details: ['humidity'] }));
    expect(await screen.findByRole('button', { name: 'Kaydet' })).toBeEnabled();
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent(
      'Hava durumu ayarları kaydedildi.'
    ));
  });
});
