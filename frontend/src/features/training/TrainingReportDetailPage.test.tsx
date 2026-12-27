import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { TrainingReportDetail } from '../../shared/api/client';
import { TrainingReportDetailPage } from './TrainingReportDetailPage';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

function renderPage(sessionId = 's1') {
  return render(
    <MemoryRouter initialEntries={[`/training/reports/${sessionId}`]}>
      <Routes>
        <Route path="/training/reports/:sessionId" element={<TrainingReportDetailPage />} />
      </Routes>
    </MemoryRouter>
  );
}

const detail: TrainingReportDetail = {
  sessionId: 's1',
  title: 'Kimya güvenliği',
  description: 'Kimyasal kutular',
  equipmentNames: ['Yangın söndürücü', 'Kişisel koruyucu donanım (KKD)'],
  startedAtUtc: '2026-12-18T10:00:00Z',
  endedAtUtc: '2026-12-18T10:05:00Z',
  participantCount: 2,
  totalDurationSeconds: 330,
  participants: [
    {
      userId: 'u1',
      displayName: 'Ayşe Yılmaz',
      joinedAtUtc: '2026-12-18T10:00:30Z',
      leftAtUtc: '2026-12-18T10:02:00Z',
      durationSeconds: 90
    },
    {
      userId: 'u2',
      displayName: 'Mehmet Kaya',
      joinedAtUtc: '2026-12-18T10:01:00Z',
      leftAtUtc: null,
      durationSeconds: 240
    }
  ]
};

describe('TrainingReportDetailPage', () => {
  afterEach(() => {
    cleanup();
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('renders loading, detail tables, empty participants, not found, error and forbidden states', async () => {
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
    pending.resolve?.(jsonResponse(detail));

    expect(
      await screen.findByRole('heading', { name: 'Eğitim Raporu' })
    ).toHaveClass('ks-page-header__title');
    const main = screen.getByRole('main');
    expect(main).toHaveClass('ks-board-page');
    const backLink = screen.getByRole('link', { name: 'Rapor listesine dön' });
    expect(backLink).toHaveAttribute('href', '/training/reports');
    const summaryHeading = screen.getByRole('heading', { name: 'Eğitim özeti' });
    expect(summaryHeading).toHaveAttribute('id', 'training-report-summary-heading');
    expect(summaryHeading.closest('section')).toHaveAttribute(
      'aria-labelledby',
      'training-report-summary-heading'
    );
    expect(summaryHeading.closest('.ks-panel')).not.toBeNull();
    expect(summaryHeading.closest('.ks-panel')!.querySelector('dl.ks-summary-grid')).not.toBeNull();
    const participantsHeading = screen.getByRole('heading', { name: 'Katılımcılar' });
    expect(participantsHeading).toHaveAttribute('id', 'training-report-participants-heading');
    expect(participantsHeading.closest('section')).toHaveAttribute(
      'aria-labelledby',
      'training-report-participants-heading'
    );
    expect(screen.getByText('Kimya güvenliği')).toBeInTheDocument();
    expect(screen.getByText('Açıklama')).toBeInTheDocument();
    expect(screen.getByText('Kimyasal kutular')).toBeInTheDocument();
    expect(screen.getByText('Yangın söndürücü, Kişisel koruyucu donanım (KKD)')).toBeInTheDocument();
    expect(screen.getAllByText('18.12.2026 13:00').length).toBeGreaterThan(0);
    expect(screen.getByText('18.12.2026 13:05')).toBeInTheDocument();
    expect(screen.getByText('5 dk 30 sn')).toBeInTheDocument();

    const exportButton = screen.getByRole('button', { name: 'Excel indir' });
    expect(exportButton).toHaveClass('ks-button', 'ks-button--primary');
    expect(backLink.compareDocumentPosition(exportButton) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    for (const control of [backLink, exportButton]) {
      expect(control).toBeVisible();
      control.focus();
      expect(document.activeElement).toBe(control);
    }

    const participantTable = screen.getByRole('table', { name: 'Katılımcılar' });
    expect(participantTable).toHaveClass('ks-schedule');
    const participantCaption = within(participantTable).getByText('Katılımcılar');
    expect(participantCaption.tagName).toBe('CAPTION');
    expect(participantCaption).toHaveClass('ks-visually-hidden');
    for (const header of within(participantTable).getAllByRole('columnheader')) {
      expect(header).toHaveAttribute('scope', 'col');
    }
    const participantRows = within(participantTable).getAllByRole('row');
    expect(participantRows).toHaveLength(3);
    expect(
      within(participantRows[1])
        .getAllByRole('cell')
        .map((cell) => cell.getAttribute('data-label'))
    ).toEqual(['Ad soyad', 'Katılım zamanı', 'Ayrılma zamanı', 'Katılım süresi']);
    expect(participantRows[1]).toHaveTextContent('Ayşe Yılmaz');
    expect(participantRows[1]).toHaveTextContent('18.12.2026 13:00');
    expect(participantRows[1]).toHaveTextContent('18.12.2026 13:02');
    expect(participantRows[1]).toHaveTextContent('1 dk 30 sn');
    expect(participantRows[2]).toHaveTextContent('Mehmet Kaya');
    expect(participantRows[2]).toHaveTextContent('18.12.2026 13:01');
    expect(participantRows[2]).toHaveTextContent('Oturum sonu');
    expect(participantRows[2]).toHaveTextContent('4 dk 0 sn');
    cleanup();

    vi.stubGlobal(
      'fetch',
      vi.fn(async () =>
        jsonResponse({
          ...detail,
          description: null,
          equipmentNames: [],
          participantCount: 0,
          totalDurationSeconds: 0,
          participants: []
        })
      )
    );
    renderPage();
    const emptyParticipants = await screen.findByText('Bu eğitimde katılımcı yok.');
    expect(emptyParticipants.closest('.ks-empty-state')).not.toBeNull();
    // Boş açıklama ekranda satır olarak gösterilmez (spec 0013 AC-2); — yalnız ekipmanlar içindir.
    expect(screen.queryByText('Açıklama')).not.toBeInTheDocument();
    expect(screen.getAllByText('—')).toHaveLength(1);
    expect(screen.getByText('0 dk 0 sn')).toBeInTheDocument();
    expect(screen.queryByRole('table', { name: 'Katılımcılar' })).not.toBeInTheDocument();
    cleanup();

    vi.stubGlobal(
      'fetch',
      vi.fn(async () => jsonResponse({ title: 'Eğitim bulunamadı.' }, 404))
    );
    renderPage();
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Eğitim bulunamadı.'));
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

  it('exports workbook with server file name, busy and error states', async () => {
    const pendingExport: { resolve: ((value: Response) => void) | null } = { resolve: null };
    let exportMode: 'deferred' | 'ok-no-header' | 'error' | 'network' = 'deferred';
    const fetchMock = vi.fn((input: RequestInfo | URL) => {
      const url = String(input);
      if (url.endsWith('/export')) {
        if (exportMode === 'deferred') {
          return new Promise<Response>((resolve) => {
            pendingExport.resolve = resolve;
          });
        }
        if (exportMode === 'ok-no-header') {
          return Promise.resolve(new Response(new Uint8Array([1, 2, 3]), { status: 200 }));
        }
        if (exportMode === 'error') {
          return Promise.resolve(jsonResponse({ title: 'Rapor oluşturulamadı.' }, 500));
        }
        return Promise.reject(new Error('network down'));
      }
      return Promise.resolve(jsonResponse(detail));
    });
    vi.stubGlobal('fetch', fetchMock);

    const createObjectURL = vi.fn((_blob: Blob) => 'blob:training-report');
    const revokeObjectURL = vi.fn();
    const originalCreate = URL.createObjectURL;
    const originalRevoke = URL.revokeObjectURL;
    Object.defineProperty(URL, 'createObjectURL', {
      configurable: true,
      writable: true,
      value: createObjectURL
    });
    Object.defineProperty(URL, 'revokeObjectURL', {
      configurable: true,
      writable: true,
      value: revokeObjectURL
    });
    const clicked: { download: string; href: string }[] = [];
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
      clicked.push({ download: this.download, href: this.href });
    });

    try {
      renderPage();
      const button = await screen.findByRole('button', { name: 'Excel indir' });

      fireEvent.click(button);
      expect(await screen.findByRole('button', { name: 'İndiriliyor...' })).toBeDisabled();
      expect(screen.getByRole('status')).toHaveTextContent('İndiriliyor...');
      pendingExport.resolve?.(
        new Response(new Uint8Array([1, 2, 3]), {
          status: 200,
          headers: {
            'Content-Type': 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
            'Content-Disposition':
              "attachment; filename=sunucu-adi.xlsx; filename*=UTF-8''sunucu-adi.xlsx"
          }
        })
      );
      await waitFor(() => expect(clicked).toHaveLength(1));
      expect(clicked[0]).toEqual({
        download: 'sunucu-adi.xlsx',
        href: 'blob:training-report'
      });
      expect(revokeObjectURL).toHaveBeenCalledWith('blob:training-report');

      exportMode = 'ok-no-header';
      fireEvent.click(await screen.findByRole('button', { name: 'Excel indir' }));
      await waitFor(() => expect(clicked).toHaveLength(2));
      expect(clicked[1].download).toBe('egitim-raporu-20261218-1300.xlsx');

      exportMode = 'error';
      fireEvent.click(screen.getByRole('button', { name: 'Excel indir' }));
      await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Rapor oluşturulamadı.'));

      exportMode = 'network';
      fireEvent.click(screen.getByRole('button', { name: 'Excel indir' }));
      await waitFor(() =>
        expect(screen.getByRole('alert')).toHaveTextContent(
          'Rapor indirilemedi. Lütfen tekrar deneyin.'
        )
      );
    } finally {
      Object.defineProperty(URL, 'createObjectURL', {
        configurable: true,
        writable: true,
        value: originalCreate
      });
      Object.defineProperty(URL, 'revokeObjectURL', {
        configurable: true,
        writable: true,
        value: originalRevoke
      });
    }
  });

  it('wraps long text, uses table headers and announces status without overflow', async () => {
    const longTitle = `Uzun eğitim başlığı ${'çok uzun '.repeat(40)}sonu`;
    const longDescription = `Uzun açıklama ${'parça '.repeat(40)}`.trim();
    vi.stubGlobal(
      'fetch',
      vi.fn(async () =>
        jsonResponse({
          ...detail,
          title: longTitle,
          description: longDescription
        })
      )
    );
    renderPage();

    expect(await screen.findByRole('heading', { name: 'Eğitim Raporu' })).toBeInTheDocument();
    const main = screen.getByRole('main');
    expect(main).toHaveClass('ks-board-page');

    const participantTable = screen.getByRole('table', { name: 'Katılımcılar' });
    expect(
      within(participantTable)
        .getAllByRole('columnheader')
        .map((header) => header.textContent)
    ).toEqual(['Ad soyad', 'Katılım zamanı', 'Ayrılma zamanı', 'Katılım süresi']);
    expect(screen.getByText(longTitle)).toBeInTheDocument();
    expect(screen.getByText(longDescription)).toBeInTheDocument();
    expect(screen.getByRole('alert')).toBeEmptyDOMElement();
  });
});
