import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { QuizReportDetail } from '../../shared/api/client';
import { QuizReportDetailPage } from './QuizReportDetailPage';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

function renderPage(sessionId = 's1') {
  return render(
    <MemoryRouter initialEntries={[`/quiz/reports/${sessionId}`]}>
      <Routes>
        <Route path="/quiz/reports/:sessionId" element={<QuizReportDetailPage />} />
      </Routes>
    </MemoryRouter>
  );
}

const detail: QuizReportDetail = {
  sessionId: 's1',
  startedAtUtc: '2026-12-18T10:00:00Z',
  endedAtUtc: '2026-12-18T10:05:00Z',
  questionCount: 2,
  participantCount: 2,
  averageCorrect: 2.5,
  participants: [
    {
      userId: 'u1',
      displayName: 'Ayşe Yılmaz',
      correctCount: 2,
      totalQuestions: 2,
      joinedAtUtc: '2026-12-18T10:00:30Z'
    },
    {
      userId: 'u2',
      displayName: 'Mehmet Kaya',
      correctCount: 1,
      totalQuestions: 2,
      joinedAtUtc: '2026-12-18T10:01:00Z'
    }
  ],
  questions: [
    {
      questionId: 'q1',
      order: 1,
      text: 'Birinci rapor sorusu',
      correctAnswer: 'B',
      correctAnswerCount: 1,
      options: [
        { optionIndex: 0, text: 'Birinci', answerCount: 1 },
        { optionIndex: 1, text: 'İkinci', answerCount: 1 },
        { optionIndex: 2, text: 'Üçüncü', answerCount: 0 }
      ]
    },
    {
      questionId: 'q2',
      order: 2,
      text: 'İkinci rapor sorusu',
      correctAnswer: 'A',
      correctAnswerCount: 1,
      options: [
        { optionIndex: 0, text: 'Doğru', answerCount: 1 },
        { optionIndex: 1, text: 'Yanlış', answerCount: 0 }
      ]
    }
  ]
};

describe('QuizReportDetailPage', () => {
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
      await screen.findByRole('heading', { name: 'Sınav Raporu' })
    ).toHaveClass('ks-page-header__title');
    const main = screen.getByRole('main');
    expect(main).toHaveClass('ks-board-page');
    const backLink = screen.getByRole('link', { name: 'Rapor listesine dön' });
    expect(backLink).toHaveAttribute('href', '/quiz/reports');
    const summaryHeading = screen.getByRole('heading', { name: 'Sınav özeti' });
    expect(summaryHeading).toHaveAttribute('id', 'quiz-report-summary-heading');
    expect(summaryHeading.closest('section')).toHaveAttribute(
      'aria-labelledby',
      'quiz-report-summary-heading'
    );
    expect(summaryHeading.closest('.ks-panel')).not.toBeNull();
    expect(summaryHeading.closest('.ks-panel')!.querySelector('dl.ks-summary-grid')).not.toBeNull();
    const participantsHeading = screen.getByRole('heading', { name: 'Katılımcı sonuçları' });
    expect(participantsHeading).toHaveAttribute('id', 'quiz-report-participants-heading');
    expect(participantsHeading.closest('section')).toHaveAttribute(
      'aria-labelledby',
      'quiz-report-participants-heading'
    );
    const questionsHeading = screen.getByRole('heading', { name: 'Soru bazlı dağılım' });
    expect(questionsHeading).toHaveAttribute('id', 'quiz-report-questions-heading');
    expect(questionsHeading.closest('section')).toHaveAttribute(
      'aria-labelledby',
      'quiz-report-questions-heading'
    );
    expect(screen.getAllByText('18.12.2026 13:00').length).toBeGreaterThan(0);
    expect(screen.getByText('18.12.2026 13:05')).toBeInTheDocument();
    expect(screen.getByText('2,50')).toBeInTheDocument();

    const exportButton = screen.getByRole('button', { name: 'Excel indir' });
    expect(exportButton).toHaveClass('ks-button', 'ks-button--primary');
    expect(backLink.compareDocumentPosition(exportButton) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    for (const control of [backLink, exportButton]) {
      expect(control).toBeVisible();
      control.focus();
      expect(document.activeElement).toBe(control);
    }

    const participantTable = screen.getByRole('table', { name: 'Katılımcı sonuçları' });
    expect(participantTable).toHaveClass('ks-schedule');
    const participantCaption = within(participantTable).getByText('Katılımcı sonuçları');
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
    ).toEqual(['Ad soyad', 'Doğru', 'Toplam soru', 'Katılım zamanı']);
    expect(participantRows[1]).toHaveTextContent('Ayşe Yılmaz');
    expect(participantRows[1]).toHaveTextContent('18.12.2026 13:00');
    expect(participantRows[2]).toHaveTextContent('Mehmet Kaya');
    expect(participantRows[2]).toHaveTextContent('18.12.2026 13:01');

    const questionHeading = screen.getByRole('heading', { name: 'Soru 1: Birinci rapor sorusu' });
    expect(questionHeading).toBeInTheDocument();
    expect(questionHeading.closest('.ks-report-question')).not.toBeNull();
    const questionTable = screen.getByRole('table', { name: 'Soru 1: Birinci rapor sorusu' });
    expect(questionTable).toHaveClass('ks-schedule');
    const questionCaption = within(questionTable).getByText('Soru 1: Birinci rapor sorusu');
    expect(questionCaption.tagName).toBe('CAPTION');
    expect(questionCaption).toHaveClass('ks-visually-hidden');
    for (const header of within(questionTable).getAllByRole('columnheader')) {
      expect(header).toHaveAttribute('scope', 'col');
    }
    expect(
      within(within(questionTable).getAllByRole('row')[1])
        .getAllByRole('cell')
        .map((cell) => cell.getAttribute('data-label'))
    ).toEqual(['Seçenek', 'Seçenek metni', 'Cevap sayısı']);
    expect(within(questionTable).getByText('Birinci')).toBeInTheDocument();
    expect(within(questionTable).getByText('İkinci')).toBeInTheDocument();
    const correctLabels = screen.getAllByText(/Doğru cevap:/);
    expect(correctLabels).toHaveLength(2);
    expect(correctLabels[0]).toHaveTextContent('Doğru cevap: B');
    cleanup();

    vi.stubGlobal(
      'fetch',
      vi.fn(async () =>
        jsonResponse({
          ...detail,
          participantCount: 0,
          averageCorrect: null,
          participants: []
        })
      )
    );
    renderPage();
    const emptyParticipants = await screen.findByText('Bu sınavda katılımcı yok.');
    expect(emptyParticipants.closest('.ks-empty-state')).not.toBeNull();
    expect(screen.getByText('—')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Soru 2: İkinci rapor sorusu' })).toBeInTheDocument();
    expect(screen.queryByRole('table', { name: 'Katılımcı sonuçları' })).not.toBeInTheDocument();
    cleanup();

    vi.stubGlobal(
      'fetch',
      vi.fn(async () => jsonResponse({ title: 'Sınav bulunamadı.' }, 404))
    );
    renderPage();
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Sınav bulunamadı.'));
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

    const createObjectURL = vi.fn((_blob: Blob) => 'blob:quiz-report');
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
      expect(clicked[0]).toEqual({ download: 'sunucu-adi.xlsx', href: 'blob:quiz-report' });
      expect(revokeObjectURL).toHaveBeenCalledWith('blob:quiz-report');

      exportMode = 'ok-no-header';
      fireEvent.click(await screen.findByRole('button', { name: 'Excel indir' }));
      await waitFor(() => expect(clicked).toHaveLength(2));
      expect(clicked[1].download).toBe('sinav-raporu-20261218-1300.xlsx');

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
    const longText = `Uzun soru metni ${'çok uzun '.repeat(40)}sonu`;
    const longOption = `Uzun seçenek ${'parça '.repeat(40)}`.trim();
    vi.stubGlobal(
      'fetch',
      vi.fn(async () =>
        jsonResponse({
          ...detail,
          questions: [
            {
              questionId: 'q1',
              order: 1,
              text: longText,
              correctAnswer: 'B',
              correctAnswerCount: 1,
              options: [
                { optionIndex: 0, text: longOption, answerCount: 1 },
                { optionIndex: 1, text: 'İkinci', answerCount: 0 }
              ]
            }
          ]
        })
      )
    );
    renderPage();

    expect(await screen.findByRole('heading', { name: 'Sınav Raporu' })).toBeInTheDocument();
    const main = screen.getByRole('main');
    expect(main).toHaveClass('ks-board-page');

    const participantTable = screen.getByRole('table', { name: 'Katılımcı sonuçları' });
    expect(
      within(participantTable)
        .getAllByRole('columnheader')
        .map((header) => header.textContent)
    ).toEqual(['Ad soyad', 'Doğru', 'Toplam soru', 'Katılım zamanı']);

    const questionTable = screen.getByRole('table', { name: `Soru 1: ${longText}` });
    expect(questionTable).toHaveClass('ks-schedule');
    expect(
      within(questionTable)
        .getAllByRole('columnheader')
        .map((header) => header.textContent)
    ).toEqual(['Seçenek', 'Seçenek metni', 'Cevap sayısı']);
    expect(
      within(within(questionTable).getAllByRole('row')[1])
        .getAllByRole('cell')
        .map((cell) => cell.getAttribute('data-label'))
    ).toEqual(['Seçenek', 'Seçenek metni', 'Cevap sayısı']);
    expect(screen.getByText(longOption)).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: `Soru 1: ${longText}` })).toBeInTheDocument();
    expect(screen.getByRole('alert')).toBeEmptyDOMElement();
  });
});
