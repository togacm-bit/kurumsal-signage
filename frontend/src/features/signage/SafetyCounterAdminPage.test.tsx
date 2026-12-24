import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { SafetyCounterAdminPage } from './SafetyCounterAdminPage';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

const existingAccidents = [
  {
    id: 'a1',
    date: '2026-12-10',
    description: 'Kayma sonucu düşme',
    recordedAtUtc: '2026-12-10T08:00:00Z'
  }
];

const existingSettings = { counterStartDate: '2026-12-01', infoText: 'Mevcut duyuru' };

function stubApi(handlers: {
  accidents?: () => Response;
  settings?: () => Response;
  addAccident?: () => Response;
  saveSettings?: () => Response;
}) {
  return vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input);
    const method = init?.method ?? 'GET';
    if (url.endsWith('/api/auth/antiforgery')) return jsonResponse({ token: 'token' });
    if (url.endsWith('/api/signage/accidents') && method === 'GET')
      return (handlers.accidents ?? (() => jsonResponse(existingAccidents)))();
    if (url.endsWith('/api/signage/accidents') && method === 'POST')
      return (handlers.addAccident ?? (() => jsonResponse({ id: 'a2', date: '2026-12-14', description: null, recordedAtUtc: '2026-12-14T08:00:00Z' }, 201)))();
    if (url.endsWith('/api/signage/settings') && method === 'GET')
      return (handlers.settings ?? (() => jsonResponse(existingSettings)))();
    if (url.endsWith('/api/signage/settings') && method === 'PUT')
      return (handlers.saveSettings ?? (() => jsonResponse({ counterStartDate: '2026-12-05', infoText: 'Yeni duyuru' })))();
    return jsonResponse({}, 404);
  });
}

describe('SafetyCounterAdminPage', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('loads and shows the current settings and accident list', async () => {
    vi.stubGlobal('fetch', stubApi({}));

    render(<SafetyCounterAdminPage />);

    expect(await screen.findByText('Kayma sonucu düşme')).toBeInTheDocument();
    expect(screen.getByText('2026-12-10')).toBeInTheDocument();
    await waitFor(() => expect(screen.getByLabelText('Başlangıç günü')).toHaveValue('2026-12-01'));
    expect(screen.getByLabelText('Ekran bilgi metni')).toHaveValue('Mevcut duyuru');
  });

  it('adds an accident and refreshes the list', async () => {
    const fetchMock = stubApi({});
    vi.stubGlobal('fetch', fetchMock);

    render(<SafetyCounterAdminPage />);
    expect(await screen.findByText('Kayma sonucu düşme')).toBeInTheDocument();

    fireEvent.change(screen.getByLabelText('Kaza tarihi'), { target: { value: '2026-12-14' } });
    fireEvent.change(screen.getByLabelText('Açıklama (isteğe bağlı)'), {
      target: { value: 'El yaralanması' }
    });
    fireEvent.click(screen.getByRole('button', { name: 'Kaza kaydı ekle' }));

    await waitFor(() => expect(screen.getByLabelText('Kaza tarihi')).toHaveValue(''));
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    const calls = fetchMock.mock.calls.filter(
      ([input, init]) => String(input).endsWith('/api/signage/accidents') && init?.method === 'POST'
    );
    expect(calls).toHaveLength(1);
  });

  it('shows the server validation error for a future accident date', async () => {
    vi.stubGlobal(
      'fetch',
      stubApi({
        addAccident: () =>
          jsonResponse({ title: 'Kaza tarihi bugünden sonraki bir gün olamaz.', status: 400 }, 400)
      })
    );

    render(<SafetyCounterAdminPage />);
    expect(await screen.findByText('Kayma sonucu düşme')).toBeInTheDocument();

    fireEvent.change(screen.getByLabelText('Kaza tarihi'), { target: { value: '2027-01-01' } });
    fireEvent.click(screen.getByRole('button', { name: 'Kaza kaydı ekle' }));

    expect(
      await screen.findByText('Kaza tarihi bugünden sonraki bir gün olamaz.')
    ).toBeInTheDocument();
  });

  it('saves settings including an empty info text', async () => {
    const fetchMock = stubApi({
      saveSettings: () => jsonResponse({ counterStartDate: '2026-12-05', infoText: '' })
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<SafetyCounterAdminPage />);
    await waitFor(() => expect(screen.getByLabelText('Ekran bilgi metni')).toHaveValue('Mevcut duyuru'));

    fireEvent.change(screen.getByLabelText('Başlangıç günü'), { target: { value: '2026-12-05' } });
    fireEvent.change(screen.getByLabelText('Ekran bilgi metni'), { target: { value: '' } });
    fireEvent.click(screen.getByRole('button', { name: 'Ayarları kaydet' }));

    await waitFor(() => expect(screen.getByLabelText('Ekran bilgi metni')).toHaveValue(''));
    const putBody = fetchMock.mock.calls
      .filter(([input, init]) => String(input).endsWith('/api/signage/settings') && init?.method === 'PUT')
      .map(([, init]) => JSON.parse(String(init?.body)))[0];
    expect(putBody).toEqual({ counterStartDate: '2026-12-05', infoText: '' });
  });

  it('shows the empty state when there are no accidents', async () => {
    vi.stubGlobal('fetch', stubApi({ accidents: () => jsonResponse([]) }));

    render(<SafetyCounterAdminPage />);

    const empty = await screen.findByText('Henüz kaza kaydı yok.');
    expect(empty.closest('.ks-empty-state')).not.toBeNull();
  });

  it('renders the accident schedule with caption, scoped headers and board panels', async () => {
    vi.stubGlobal('fetch', stubApi({}));

    render(<SafetyCounterAdminPage />);

    expect(await screen.findByText('Kayma sonucu düşme')).toBeInTheDocument();
    const table = screen.getByRole('table');
    expect(table).toHaveClass('ks-schedule');
    expect(table).toHaveAccessibleName('Kaza kayıtları çizelgesi');
    expect(
      screen.getAllByRole('columnheader').map((header) => `${header.getAttribute('scope')}:${header.textContent}`)
    ).toEqual(['col:Kaza tarihi', 'col:Açıklama (isteğe bağlı)']);
    expect(document.querySelector('.ks-page-header')).not.toBeNull();
    expect(
      screen.getByRole('heading', { name: 'Ayarları kaydet' }).closest('.ks-panel')
    ).not.toBeNull();
    expect(
      screen.getByRole('heading', { name: 'Kaza kayıtları' }).closest('.ks-panel')
    ).not.toBeNull();
  });
});
