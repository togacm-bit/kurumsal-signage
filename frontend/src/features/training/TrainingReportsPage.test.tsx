import { waitFor, cleanup, render, screen, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { TrainingReportsPage } from './TrainingReportsPage';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

function renderPage() {
  return render(
    <MemoryRouter>
      <TrainingReportsPage />
    </MemoryRouter>
  );
}

const sessions = [
  {
    sessionId: 's1',
    title: 'Kimya güvenliği',
    startedAtUtc: '2026-12-18T10:00:00Z',
    endedAtUtc: '2026-12-18T10:05:00Z',
    participantCount: 2,
    totalDurationSeconds: 330
  },
  {
    sessionId: 's2',
    title: 'Forklift eğitimi',
    startedAtUtc: '2026-12-17T09:30:00Z',
    endedAtUtc: '2026-12-17T09:35:00Z',
    participantCount: 0,
    totalDurationSeconds: 0
  }
];

describe('TrainingReportsPage', () => {
  afterEach(() => {
    cleanup();
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('renders loading, empty, list, error and forbidden states', async () => {
    const pending: { resolve: ((value: Response) => void) | null } = { resolve: null };
    vi.stubGlobal(
      'fetch',
      vi.fn(
        () =>
          new Promise<Response>((resolve) => {
            pending.resolve = resolve;
          })
      )
    );
    renderPage();
    expect(screen.getByRole('status')).toHaveTextContent('Yükleniyor...');
    pending.resolve?.(jsonResponse({ sessions: [] }));
    const emptyText = await screen.findByText('Henüz bitmiş eğitim yok.', { selector: 'p' });
    expect(emptyText).not.toHaveAttribute('role');
    expect(emptyText.closest('.ks-empty-state')).not.toBeNull();
    await waitFor(() =>
      expect(screen.getByRole('status')).toHaveTextContent('Henüz bitmiş eğitim yok.')
    );
    cleanup();

    vi.stubGlobal(
      'fetch',
      vi.fn(async () => jsonResponse({ sessions }))
    );
    renderPage();
    const table = await screen.findByRole('table', { name: 'Bitmiş eğitimler' });
    expect(within(table).getByText('Kimya güvenliği')).toBeInTheDocument();
    expect(within(table).getByText('Forklift eğitimi')).toBeInTheDocument();
    expect(within(table).getByText('18.12.2026 13:00')).toBeInTheDocument();
    expect(within(table).getByText('18.12.2026 13:05')).toBeInTheDocument();
    expect(within(table).getByText('5 dk 30 sn')).toBeInTheDocument();
    expect(within(table).getByText('0 dk 0 sn')).toBeInTheDocument();
    const rows = within(table).getAllByRole('row');
    expect(rows).toHaveLength(3);
    expect(within(rows[1]).getByText('2')).toBeInTheDocument();
    expect(within(rows[2]).getByText('0')).toBeInTheDocument();
    cleanup();

    vi.stubGlobal(
      'fetch',
      vi.fn(async () => jsonResponse({ title: 'Sunucu hatası.' }, 500))
    );
    renderPage();
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Sunucu hatası.'));
    cleanup();

    vi.stubGlobal(
      'fetch',
      vi.fn(async () => jsonResponse({ title: 'Bu işlem için yetkiniz yok.' }, 403))
    );
    renderPage();
    expect(await screen.findByRole('heading', { name: 'Yetkiniz yok' })).toBeInTheDocument();
    expect(screen.getByRole('main')).toHaveClass('ks-board-page');
    cleanup();

    vi.stubGlobal(
      'fetch',
      vi.fn(async () => {
        throw new Error('network down');
      })
    );
    renderPage();
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent(
      'İşlem tamamlanamadı. Lütfen tekrar deneyin.'
    ));
  });

  it('has labeled accessible table and links to detail', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async () => jsonResponse({ sessions }))
    );
    renderPage();

    const main = screen.getByRole('main');
    expect(main).toHaveClass('ks-board-page');
    expect(screen.getByRole('heading', { level: 1, name: 'Eğitim Raporları' })).toHaveClass(
      'ks-page-header__title'
    );

    const table = await screen.findByRole('table', { name: 'Bitmiş eğitimler' });
    const listHeading = screen.getByRole('heading', { level: 2, name: 'Bitmiş eğitimler' });
    expect(listHeading).toHaveAttribute('id', 'training-report-list-heading');
    expect(listHeading.closest('section')).toHaveAttribute(
      'aria-labelledby',
      'training-report-list-heading'
    );
    const panel = listHeading.closest('.ks-panel');
    expect(panel).not.toBeNull();
    expect(table).toHaveClass('ks-schedule');
    const caption = within(table).getByText('Bitmiş eğitimler');
    expect(caption.tagName).toBe('CAPTION');
    expect(caption).toHaveClass('ks-visually-hidden');
    const headers = within(table)
      .getAllByRole('columnheader')
      .map((header) => header.textContent);
    expect(headers).toEqual(
      expect.arrayContaining([
        'Eğitim',
        'Başlangıç',
        'Bitiş',
        'Katılımcı sayısı',
        'Toplam süre'
      ])
    );
    for (const header of within(table).getAllByRole('columnheader')) {
      expect(header).toHaveAttribute('scope', 'col');
    }
    expect(
      within(within(table).getAllByRole('row')[1])
        .getAllByRole('cell')
        .map((cell) => cell.getAttribute('data-label'))
    ).toEqual(['Eğitim', 'Başlangıç', 'Bitiş', 'Katılımcı sayısı', 'Toplam süre', 'Raporu aç']);

    const links = within(table).getAllByRole('link', { name: 'Raporu aç' });
    expect(links).toHaveLength(2);
    expect(links[0]).toHaveAttribute('href', '/training/reports/s1');
    expect(links[1]).toHaveAttribute('href', '/training/reports/s2');
    for (const link of links) {
      expect(link).toBeVisible();
      expect(link).not.toHaveAttribute('tabindex', '-1');
      link.focus();
      expect(document.activeElement).toBe(link);
    }
    expect(
      links[0].compareDocumentPosition(links[1]) & Node.DOCUMENT_POSITION_FOLLOWING
    ).toBeTruthy();
    expect(screen.getByRole('alert')).toBeEmptyDOMElement();
  });
});
