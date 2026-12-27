import { waitFor, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { ConsentRecordsPage } from './ConsentRecordsPage';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

function recordRow(overrides: Partial<Record<string, unknown>> = {}): Record<string, unknown> {
  return {
    userId: 'u1',
    username: 'admin',
    displayName: 'Sistem Yöneticisi',
    type: 'audio',
    typeLabel: 'Ses',
    status: 'granted',
    statusLabel: 'Verildi',
    lastEventAtUtc: '2026-12-21T10:05:00Z',
    ...overrides
  };
}

function stubFetch(handler: () => Response | Promise<Response>) {
  return vi.fn(async (input: RequestInfo | URL) => {
    const url = String(input);
    if (url.endsWith('/api/consent/records')) {
      return handler();
    }
    return jsonResponse({}, 404);
  });
}

describe('ConsentRecordsPage', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('renders records with formatted times and user fallback', async () => {
    vi.stubGlobal(
      'fetch',
      stubFetch(() =>
        jsonResponse({
          items: [
            recordRow(),
            recordRow({
              userId: 'u2',
              username: null,
              displayName: null,
              type: 'video',
              typeLabel: 'Görüntü',
              status: 'not_given',
              statusLabel: 'Verilmedi',
              lastEventAtUtc: null
            })
          ]
        })
      )
    );

    render(<ConsentRecordsPage />);

    expect(await screen.findByRole('heading', { name: 'Rıza Kayıtları' })).toBeInTheDocument();
    const table = screen.getByRole('table', { name: 'Rıza Kayıtları' });
    expect(table).toHaveTextContent('Sistem Yöneticisi (admin)');
    expect(table).toHaveTextContent('Ses');
    expect(table).toHaveTextContent('Verildi');
    expect(table).toHaveTextContent('21.12.2026 13:05');
    expect(table).toHaveTextContent('u2');
    expect(table).toHaveTextContent('Görüntü');
    expect(table).toHaveTextContent('Verilmedi');
    expect(table).toHaveTextContent('—');

    const rows = screen.getAllByRole('row');
    expect(rows).toHaveLength(3); // başlık + iki kayıt
    expect(rows[2]).toHaveTextContent('u2');
    expect(rows[2]).toHaveTextContent('—');
  });

  it('renders loading empty error and forbidden states', async () => {
    vi.stubGlobal('fetch', vi.fn(() => new Promise<Response>(() => {})));
    const loadingView = render(<ConsentRecordsPage />);
    expect(screen.getByRole('status')).toHaveTextContent('Yükleniyor...');
    loadingView.unmount();

    vi.stubGlobal('fetch', stubFetch(() => jsonResponse({ items: [] })));
    const emptyView = render(<ConsentRecordsPage />);
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Henüz rıza kaydı yok.'));
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
    emptyView.unmount();

    vi.stubGlobal(
      'fetch',
      stubFetch(() => jsonResponse({ title: 'Bu işlem için yetkiniz yok.' }, 403))
    );
    const forbiddenView = render(<ConsentRecordsPage />);
    expect(await screen.findByRole('heading', { name: 'Yetkiniz yok' })).toBeInTheDocument();
    forbiddenView.unmount();

    vi.stubGlobal(
      'fetch',
      stubFetch(() => jsonResponse({ title: 'Sunucu hatası' }, 500))
    );
    const errorView = render(<ConsentRecordsPage />);
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent(
      'Rıza kayıtları yüklenemedi. Lütfen tekrar deneyin.'
    ));
    errorView.unmount();

    vi.stubGlobal(
      'fetch',
      stubFetch(() => jsonResponse({ title: 'Geçersiz istek.' }, 400))
    );
    render(<ConsentRecordsPage />);
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Geçersiz istek.'));
  });

  it('renders no filter pagination or export controls', async () => {
    vi.stubGlobal(
      'fetch',
      stubFetch(() =>
        jsonResponse({
          items: [
            recordRow(),
            recordRow({
              userId: 'u2',
              username: 'katilimci',
              displayName: 'Katılımcı',
              type: 'video',
              typeLabel: 'Görüntü',
              status: 'withdrawn',
              statusLabel: 'Geri çekildi',
              lastEventAtUtc: '2026-12-21T11:30:00Z'
            })
          ]
        })
      )
    );

    render(<ConsentRecordsPage />);

    expect(await screen.findByRole('table', { name: 'Rıza Kayıtları' })).toBeInTheDocument();
    expect(screen.queryByRole('link')).not.toBeInTheDocument();
    expect(document.querySelector('[download]')).toBeNull();
    expect(screen.queryByRole('button')).not.toBeInTheDocument();
    expect(screen.queryByRole('combobox')).not.toBeInTheDocument();
    expect(screen.queryByRole('textbox')).not.toBeInTheDocument();
    expect(screen.queryByText(/Excel|\.xlsx|\.csv|\.pdf|Önceki|Sonraki|Uygula|Temizle/i)).not.toBeInTheDocument();
  });

  it('has table headers and wraps long text at 390px', async () => {
    vi.stubGlobal('innerWidth', 390);
    const longDisplayName = 'Çok uzun görünen ad bilgisi '.repeat(8).trim();
    const longUserId = 'a8f0c1de-1234-7abc-9def-0123456789ab-'.repeat(4);
    vi.stubGlobal(
      'fetch',
      stubFetch(() =>
        jsonResponse({
          items: [
            recordRow({
              userId: longUserId,
              username: 'uzun-kullanici',
              displayName: longDisplayName
            })
          ]
        })
      )
    );

    render(<ConsentRecordsPage />);

    expect(await screen.findByRole('table', { name: 'Rıza Kayıtları' })).toBeInTheDocument();
    for (const header of ['Kullanıcı', 'Tür', 'Durum', 'Son olay']) {
      const cell = screen.getByRole('columnheader', { name: header });
      expect(cell).toHaveAttribute('scope', 'col');
    }

    expect(screen.getByText(`${longDisplayName} (uzun-kullanici)`)).toBeInTheDocument();
    const wrapper = screen.getByRole('table').parentElement;
    expect(wrapper).toHaveStyle({ overflowX: 'auto', maxWidth: '100%' });
    const firstCell = screen.getByRole('cell', { name: `${longDisplayName} (uzun-kullanici)` });
    expect(firstCell).toHaveStyle({ overflowWrap: 'anywhere' });
  });
});
