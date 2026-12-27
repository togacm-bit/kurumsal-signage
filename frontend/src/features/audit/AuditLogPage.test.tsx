import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter, Route, Routes, useLocation } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AuditLogPage } from './AuditLogPage';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

function auditItem(overrides: Partial<Record<string, unknown>> = {}): Record<string, unknown> {
  return {
    id: 'a1',
    occurredAtUtc: '2026-12-21T10:05:00Z',
    actorUserId: 'u1',
    actorUsername: 'admin',
    actorDisplayName: 'Sistem Yöneticisi',
    action: 'quiz_report_view',
    actionLabel: 'Sınav raporu görüntüleme',
    entityType: 'QuizLiveSession',
    entityTypeLabel: 'Canlı Sınav',
    entityId: 'e1',
    ...overrides
  };
}

function pagePayload(overrides: Partial<Record<string, unknown>> = {}): Record<string, unknown> {
  return {
    items: [auditItem()],
    page: 1,
    pageSize: 50,
    totalCount: 1,
    ...overrides
  };
}

function LocationProbe() {
  const location = useLocation();
  return <span data-testid="location">{`${location.pathname}${location.search}`}</span>;
}

function renderAt(path = '/admin/audit') {
  return render(
    <MemoryRouter initialEntries={[path]}>
      <Routes>
        <Route
          path="/admin/audit"
          element={
            <>
              <AuditLogPage />
              <LocationProbe />
            </>
          }
        />
      </Routes>
    </MemoryRouter>
  );
}

function stubFetch(handler: (url: URL) => Response | Promise<Response>) {
  return vi.fn(async (input: RequestInfo | URL) => {
    const url = new URL(String(input), 'http://localhost');
    if (url.pathname === '/api/audit/logs') {
      return handler(url);
    }
    return jsonResponse({}, 404);
  });
}

function requestedUrls(fetchMock: ReturnType<typeof stubFetch>): URL[] {
  return fetchMock.mock.calls.map(([input]) => new URL(String(input), 'http://localhost'));
}

describe('AuditLogPage', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('renders forbidden state', async () => {
    vi.stubGlobal('fetch', stubFetch(() => jsonResponse({ title: 'Bu işlem için yetkiniz yok.' }, 403)));

    renderAt();

    expect(await screen.findByRole('heading', { name: 'Yetkiniz yok' })).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('renders page range and navigates next and previous', async () => {
    const pageOneItems = Array.from({ length: 50 }, (_, index) =>
      auditItem({ id: `p1-${index}`, entityId: `e-${index}` })
    );
    const pageTwoItems = Array.from({ length: 50 }, (_, index) =>
      auditItem({ id: `p2-${index}`, entityId: `e2-${index}` })
    );
    const fetchMock = stubFetch((url) =>
      jsonResponse(
        pagePayload({
          items: url.searchParams.get('page') === '2' ? pageTwoItems : pageOneItems,
          page: url.searchParams.get('page') === '2' ? 2 : 1,
          totalCount: 123
        })
      )
    );
    vi.stubGlobal('fetch', fetchMock);

    renderAt();

    expect(await screen.findByTestId('audit-page-range')).toHaveTextContent('1–50 / 123');
    expect(screen.getByRole('button', { name: 'Önceki' })).toBeDisabled();

    fireEvent.click(screen.getByRole('button', { name: 'Sonraki' }));

    await waitFor(() =>
      expect(screen.getByTestId('location')).toHaveTextContent('/admin/audit?page=2')
    );
    expect(await screen.findByTestId('audit-page-range')).toHaveTextContent('51–100 / 123');
    expect(requestedUrls(fetchMock).at(-1)?.searchParams.get('page')).toBe('2');
    expect(screen.getByRole('button', { name: 'Sonraki' })).not.toBeDisabled();

    fireEvent.click(screen.getByRole('button', { name: 'Önceki' }));
    await waitFor(() =>
      expect(screen.getByTestId('audit-page-range')).toHaveTextContent('1–50 / 123')
    );
    expect(screen.getByTestId('location')).toHaveTextContent('/admin/audit?page=1');
  });

  it('renders formatted columns labels raw codes and actor fallback', async () => {
    vi.stubGlobal(
      'fetch',
      stubFetch(() =>
        jsonResponse(
          pagePayload({
            items: [
              auditItem(),
              auditItem({
                id: 'a2',
                occurredAtUtc: '2026-12-20T18:30:00Z',
                actorUserId: 'bulunamayan-aktör',
                actorUsername: null,
                actorDisplayName: null,
                action: 'custom_action',
                actionLabel: 'custom_action',
                entityType: 'CustomEntity',
                entityTypeLabel: 'CustomEntity',
                entityId: 'e2'
              })
            ],
            totalCount: 2
          })
        )
      )
    );

    renderAt();

    const table = await screen.findByRole('table', { name: 'Denetim Kayıtları' });
    expect(table).toHaveTextContent('21.12.2026 13:05');
    expect(table).toHaveTextContent('20.12.2026 21:30');
    expect(table).toHaveTextContent('Sistem Yöneticisi (admin)');
    expect(table).toHaveTextContent('Sınav raporu görüntüleme (quiz_report_view)');
    expect(table).toHaveTextContent('Canlı Sınav');
    expect(table).toHaveTextContent('bulunamayan-aktör');
    expect(table).toHaveTextContent('custom_action (custom_action)');
    expect(table).toHaveTextContent('CustomEntity');
  });

  it('applies filters resets page restores from URL and clears', async () => {
    const fetchMock = stubFetch(() => jsonResponse(pagePayload({ totalCount: 1 })));
    vi.stubGlobal('fetch', fetchMock);

    const direct = renderAt('/admin/audit?action=quiz_report_view&page=3');
    expect(await screen.findByRole('table')).toBeInTheDocument();
    expect(screen.getByLabelText('İşlem türü')).toHaveValue('quiz_report_view');
    expect(screen.getByLabelText('Hedef türü')).toHaveValue('');
    expect(screen.getByLabelText('Başlangıç günü')).toHaveValue('');
    const firstUrl = requestedUrls(fetchMock)[0];
    expect(firstUrl.searchParams.get('action')).toBe('quiz_report_view');
    expect(firstUrl.searchParams.get('page')).toBe('3');
    direct.unmount();

    fetchMock.mockClear();
    renderAt('/admin/audit?page=3&action=quiz_report_view');

    fireEvent.change(screen.getByLabelText('İşlem türü'), {
      target: { value: 'training_report_view' }
    });
    fireEvent.change(screen.getByLabelText('Hedef türü'), {
      target: { value: 'TrainingSession' }
    });
    fireEvent.change(screen.getByLabelText('Başlangıç günü'), { target: { value: '2026-12-01' } });
    fireEvent.change(screen.getByLabelText('Bitiş günü'), { target: { value: '2026-12-21' } });
    fireEvent.click(screen.getByRole('button', { name: 'Uygula' }));

    await waitFor(() => {
      const location = screen.getByTestId('location').textContent ?? '';
      expect(location).toContain('/admin/audit?');
      const params = new URLSearchParams(location.split('?')[1]);
      expect(params.get('action')).toBe('training_report_view');
      expect(params.get('entityType')).toBe('TrainingSession');
      expect(params.get('from')).toBe('2026-12-01');
      expect(params.get('to')).toBe('2026-12-21');
      expect(params.get('page')).toBe('1');
    });

    const applied = requestedUrls(fetchMock).at(-1)!;
    expect(applied.searchParams.get('action')).toBe('training_report_view');
    expect(applied.searchParams.get('entityType')).toBe('TrainingSession');
    expect(applied.searchParams.get('from')).toBe('2026-12-01');
    expect(applied.searchParams.get('to')).toBe('2026-12-21');
    expect(applied.searchParams.get('page')).toBe('1');

    fireEvent.click(screen.getByRole('button', { name: 'Temizle' }));

    await waitFor(() => expect(screen.getByTestId('location')).toHaveTextContent(/^\/admin\/audit$/));
    expect(screen.getByLabelText('İşlem türü')).toHaveValue('');
    expect(screen.getByLabelText('Başlangıç günü')).toHaveValue('');
    const cleared = requestedUrls(fetchMock).at(-1)!;
    expect([...cleared.searchParams.entries()]).toEqual([]);
  });

  it('renders loading empty filtered-empty out-of-range and error states', async () => {
    vi.stubGlobal('fetch', vi.fn(() => new Promise<Response>(() => {})));
    const loadingView = renderAt();
    expect(screen.getByRole('status')).toHaveTextContent('Yükleniyor...');
    loadingView.unmount();

    vi.stubGlobal(
      'fetch',
      stubFetch(() => jsonResponse(pagePayload({ items: [], totalCount: 0 })))
    );
    const emptyView = renderAt();
    await waitFor(() =>
      expect(screen.getByRole('status')).toHaveTextContent('Henüz denetim kaydı yok.')
    );
    expect(screen.getByTestId('audit-page-range')).toHaveTextContent('0 / 0');
    emptyView.unmount();

    vi.stubGlobal(
      'fetch',
      stubFetch(() => jsonResponse(pagePayload({ items: [], totalCount: 0 })))
    );
    const filteredView = renderAt('/admin/audit?action=quiz_report_view');
    await waitFor(() =>
      expect(screen.getByRole('status')).toHaveTextContent('Filtreye uyan kayıt yok.')
    );
    filteredView.unmount();

    vi.stubGlobal(
      'fetch',
      stubFetch(() => jsonResponse(pagePayload({ items: [], page: 2, totalCount: 1 })))
    );
    const outOfRangeView = renderAt('/admin/audit?page=2');
    await waitFor(() =>
      expect(screen.getByRole('status')).toHaveTextContent('Bu sayfada kayıt yok.')
    );
    expect(screen.getByTestId('audit-page-range')).toHaveTextContent('0 / 1');
    expect(screen.getByRole('button', { name: 'Önceki' })).not.toBeDisabled();
    outOfRangeView.unmount();

    vi.stubGlobal(
      'fetch',
      stubFetch(() => jsonResponse({ title: 'An error occurred while processing your request.' }, 500))
    );
    const errorView = renderAt();
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent(
      'Denetim kayıtları yüklenemedi. Lütfen tekrar deneyin.'
    ));
    errorView.unmount();

    vi.stubGlobal(
      'fetch',
      stubFetch(() => jsonResponse({ title: 'Geçersiz sayfa numarası.' }, 400))
    );
    renderAt('/admin/audit?page=abc');
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Geçersiz sayfa numarası.'));
  });

  it('renders no export controls', async () => {
    vi.stubGlobal('fetch', stubFetch(() => jsonResponse(pagePayload())));

    renderAt();

    expect(await screen.findByRole('table')).toBeInTheDocument();
    expect(screen.queryByRole('link')).not.toBeInTheDocument();
    expect(document.querySelector('[download]')).toBeNull();
    expect(screen.queryByText(/Excel|\.xlsx|\.csv|\.pdf/i)).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /indir|dışa aktar|excel/i })).not.toBeInTheDocument();
  });

  it('has labeled filters table headers and wraps long text at 390px', async () => {
    vi.stubGlobal('innerWidth', 390);
    const longActor = 'Çok uzun görünen ad bilgisi '.repeat(8);
    const longEntityId = 'a8f0c1de-1234-7abc-9def-0123456789ab-'.repeat(4);
    vi.stubGlobal(
      'fetch',
      stubFetch(() =>
        jsonResponse(
          pagePayload({
            items: [auditItem({ actorDisplayName: longActor, entityId: longEntityId })]
          })
        )
      )
    );

    renderAt();

    expect(await screen.findByRole('table')).toBeInTheDocument();
    expect(screen.getByLabelText('İşlem türü')).toBeInTheDocument();
    expect(screen.getByLabelText('Hedef türü')).toBeInTheDocument();
    expect(screen.getByLabelText('Başlangıç günü')).toBeInTheDocument();
    expect(screen.getByLabelText('Bitiş günü')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Uygula' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Temizle' })).toBeInTheDocument();

    for (const header of ['Zaman', 'Aktör', 'İşlem', 'Hedef türü', 'Hedef kimliği']) {
      const cell = screen.getByRole('columnheader', { name: header });
      expect(cell).toHaveAttribute('scope', 'col');
    }

    const longCell = screen.getByText(longEntityId);
    expect(longCell).toHaveStyle({ overflowWrap: 'anywhere' });
    const wrapper = screen.getByRole('table').parentElement;
    expect(wrapper).toHaveStyle({ overflowX: 'auto', maxWidth: '100%' });
  });
});
