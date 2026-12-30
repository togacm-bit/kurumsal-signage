import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { QuizImportRowError, QuizQuestion } from '../../shared/api/client';
import { texts } from '../../shared/texts';
import { QuizQuestionBankPage } from './QuizQuestionBankPage';

const XLSX_MIME = 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

function expectTabOrder(expected: HTMLElement[]) {
  for (const element of expected) {
    expect(element).toBeVisible();
    expect(element).not.toHaveAttribute('tabindex', '-1');
    element.focus();
    expect(document.activeElement).toBe(element);
  }

  for (let index = 1; index < expected.length; index += 1) {
    const relation = expected[index - 1].compareDocumentPosition(expected[index]);
    expect(relation & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  }
}

function question(overrides: Partial<QuizQuestion> = {}): QuizQuestion {
  return {
    id: 'q1',
    text: 'Yangın söndürücü hangi renktir?',
    options: ['Kırmızı', 'Mavi', 'Yeşil'],
    correctAnswer: 'A',
    durationSeconds: 20,
    ...overrides
  };
}

function rowError(rowNumber: number, ...messages: string[]): QuizImportRowError {
  return { rowNumber, messages };
}

interface ApiHandlers {
  list?: () => Response | Promise<Response>;
  create?: (body: Record<string, unknown>) => Response | Promise<Response>;
  update?: (id: string, body: Record<string, unknown>) => Response | Promise<Response>;
  remove?: (id: string) => Response | Promise<Response>;
  template?: () => Response | Promise<Response>;
  import?: (form: FormData) => Response | Promise<Response>;
}

function stubApi(handlers: ApiHandlers) {
  return vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input);
    const method = init?.method ?? 'GET';
    if (url.endsWith('/api/auth/antiforgery')) {
      return jsonResponse({ token: 'token' });
    }
    if (url.endsWith('/api/quiz/questions/template') && method === 'GET') {
      return handlers.template?.() ?? jsonResponse({}, 404);
    }
    if (url.endsWith('/api/quiz/questions/import') && method === 'POST') {
      return handlers.import?.(init?.body as FormData) ?? jsonResponse({}, 500);
    }
    if (url.endsWith('/api/quiz/questions') && method === 'GET') {
      return handlers.list?.() ?? jsonResponse([]);
    }
    if (url.endsWith('/api/quiz/questions') && method === 'POST') {
      return (
        handlers.create?.(JSON.parse(String(init?.body)) as Record<string, unknown>) ??
        jsonResponse({}, 500)
      );
    }

    const idMatch = url.match(/\/api\/quiz\/questions\/([^/]+)$/);
    if (idMatch && method === 'PUT') {
      return (
        handlers.update?.(idMatch[1], JSON.parse(String(init?.body)) as Record<string, unknown>) ??
        jsonResponse({}, 500)
      );
    }
    if (idMatch && method === 'DELETE') {
      return handlers.remove?.(idMatch[1]) ?? jsonResponse({}, 500);
    }

    return jsonResponse({}, 404);
  });
}

function rowFor(text: string): HTMLTableRowElement {
  return screen.getByText(text).closest('tr') as HTMLTableRowElement;
}

describe('QuizQuestionBankPage', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('renders loading, empty list, question list and error states', async () => {
    vi.stubGlobal('fetch', vi.fn(() => new Promise<Response>(() => {})));
    const loadingView = render(<QuizQuestionBankPage />);
    expect(screen.getByRole('heading', { name: 'Soru Bankası' })).toHaveClass(
      'ks-page-header__title'
    );
    expect(screen.getByRole('status')).toHaveTextContent('Yükleniyor...');
    loadingView.unmount();

    vi.stubGlobal('fetch', stubApi({ list: () => jsonResponse([]) }));
    const emptyView = render(<QuizQuestionBankPage />);
    expect(await screen.findByText('Henüz soru yok')).toBeInTheDocument();
    expect(screen.getByText('Henüz soru yok').closest('.ks-empty-state')).not.toBeNull();
    expect(screen.getByRole('button', { name: 'Yeni soru' })).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
    emptyView.unmount();

    const questions = [
      question(),
      question({
        id: 'q2',
        text: 'KKD ne demektir?',
        options: ['Kişisel koruyucu donanım', 'Kurumsal kontrol dosyası'],
        correctAnswer: 'A',
        durationSeconds: 30
      })
    ];
    vi.stubGlobal('fetch', stubApi({ list: () => jsonResponse(questions) }));
    const listView = render(<QuizQuestionBankPage />);
    expect(await screen.findByText('Yangın söndürücü hangi renktir?')).toBeInTheDocument();
    const table = screen.getByRole('table');
    expect(table).toHaveClass('ks-schedule');
    expect(within(table).getByText('Soru bankası çizelgesi')).toBeInTheDocument();
    const headers = within(table).getAllByRole('columnheader');
    expect(headers.map((header) => header.textContent)).toEqual([
      'Soru',
      'Seçenek sayısı',
      'Doğru cevap',
      'Süre (sn)',
      'İşlemler'
    ]);
    for (const header of headers) {
      expect(header).toHaveAttribute('scope', 'col');
    }
    const cells = within(rowFor('Yangın söndürücü hangi renktir?'))
      .getAllByRole('cell')
      .map((cell) => cell.textContent);
    expect(cells.slice(0, 4)).toEqual(['Yangın söndürücü hangi renktir?', '3', 'A', '20']);
    expect(
      within(rowFor('Yangın söndürücü hangi renktir?'))
        .getAllByRole('cell')
        .map((cell) => cell.getAttribute('data-label'))
    ).toEqual(['Soru', 'Seçenek sayısı', 'Doğru cevap', 'Süre (sn)', 'İşlemler']);
    expect(within(rowFor('KKD ne demektir?')).getByText('2')).toBeInTheDocument();
    expect(within(rowFor('KKD ne demektir?')).getByText('30')).toBeInTheDocument();
    listView.unmount();

    vi.stubGlobal(
      'fetch',
      stubApi({ list: () => jsonResponse({ title: 'Sunucu hatası oluştu.' }, 500) })
    );
    const errorView = render(<QuizQuestionBankPage />);
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Sunucu hatası oluştu.'));
    errorView.unmount();

    vi.stubGlobal(
      'fetch',
      stubApi({ list: () => jsonResponse({ title: 'Bu işlem için yetkiniz yok.' }, 403) })
    );
    render(<QuizQuestionBankPage />);
    expect(await screen.findByRole('heading', { name: 'Yetkiniz yok' })).toBeInTheDocument();
  });

  it('creates a question and shows validation error keeping entered values', async () => {
    let current: QuizQuestion[] = [];
    const postedBodies: Record<string, unknown>[] = [];
    const createdQuestion = question({
      id: 'q3',
      text: 'Yeni soru metni',
      options: ['Bir', 'İki'],
      correctAnswer: 'A',
      durationSeconds: 45
    });

    vi.stubGlobal(
      'fetch',
      stubApi({
        list: () => jsonResponse(current),
        create: (body) => {
          postedBodies.push(body);
          current = [createdQuestion, ...current];
          return jsonResponse(createdQuestion, 201);
        }
      })
    );

    render(<QuizQuestionBankPage />);
    await screen.findByText('Henüz soru yok');

    fireEvent.click(screen.getByRole('button', { name: 'Yeni soru' }));
    expect(screen.getByRole('heading', { name: 'Yeni soru' })).toBeInTheDocument();

    fireEvent.change(screen.getByLabelText('Seçenek A'), { target: { value: 'Bir' } });
    fireEvent.change(screen.getByLabelText('Seçenek B'), { target: { value: 'İki' } });
    fireEvent.click(screen.getByRole('radio', { name: 'A' }));
    fireEvent.change(screen.getByLabelText('Süre (saniye)'), { target: { value: '45' } });

    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Soru metni zorunludur.'));
    expect(screen.getByLabelText('Seçenek A')).toHaveValue('Bir');
    expect(screen.getByLabelText('Seçenek B')).toHaveValue('İki');
    expect(screen.getByRole('radio', { name: 'A' })).toBeChecked();
    expect(screen.getByLabelText('Süre (saniye)')).toHaveValue('45');
    expect(postedBodies).toHaveLength(0);

    fireEvent.change(screen.getByLabelText('Soru metni'), {
      target: { value: '  Yeni soru metni  ' }
    });
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Soru kaydedildi.'));
    expect(postedBodies).toEqual([
      {
        text: 'Yeni soru metni',
        options: ['Bir', 'İki'],
        correctAnswer: 'A',
        durationSeconds: 45
      }
    ]);
    expect(screen.queryByRole('heading', { name: 'Yeni soru' })).not.toBeInTheDocument();
    expect(await screen.findByText('Yeni soru metni')).toBeInTheDocument();
    const createdRow = rowFor('Yeni soru metni');
    expect(within(createdRow).getByText('2')).toBeInTheDocument();
    expect(within(createdRow).getByText('45')).toBeInTheDocument();
  });

  it('edits and deletes a question with confirmation', async () => {
    const first = question();
    const second = question({
      id: 'q2',
      text: 'KKD ne demektir?',
      options: ['Kişisel koruyucu donanım', 'Kurumsal kontrol dosyası'],
      correctAnswer: 'A',
      durationSeconds: 30
    });
    let current: QuizQuestion[] = [first, second];
    const updates: { id: string; body: Record<string, unknown> }[] = [];
    let resolveDelete: ((response: Response) => void) | null = null;
    const deleteCalls: string[] = [];

    vi.stubGlobal(
      'fetch',
      stubApi({
        list: () => jsonResponse(current),
        update: (id, body) => {
          updates.push({ id, body });
          const updated = question({
            id,
            text: String(body.text),
            options: body.options as string[],
            correctAnswer: String(body.correctAnswer),
            durationSeconds: Number(body.durationSeconds)
          });
          current = current.map((item) => (item.id === id ? updated : item));
          return jsonResponse(updated);
        },
        remove: (id) => {
          deleteCalls.push(id);
          return new Promise<Response>((resolve) => {
            resolveDelete = resolve;
          });
        }
      })
    );

    render(<QuizQuestionBankPage />);
    await screen.findByText('Yangın söndürücü hangi renktir?');

    fireEvent.click(within(rowFor('Yangın söndürücü hangi renktir?')).getByRole('button', { name: 'Düzenle' }));
    expect(screen.getByRole('heading', { name: 'Soruyu düzenle' })).toBeInTheDocument();
    expect(screen.getByLabelText('Soru metni')).toHaveValue('Yangın söndürücü hangi renktir?');
    expect(screen.getByLabelText('Seçenek A')).toHaveValue('Kırmızı');
    expect(screen.getByLabelText('Seçenek B')).toHaveValue('Mavi');
    expect(screen.getByLabelText('Seçenek C')).toHaveValue('Yeşil');
    expect(screen.getByLabelText('Seçenek D')).toHaveValue('');
    expect(screen.getByRole('radio', { name: 'A' })).toBeChecked();
    expect(screen.getByRole('radio', { name: 'D' })).toBeDisabled();
    expect(screen.getByLabelText('Süre (saniye)')).toHaveValue('20');

    fireEvent.change(screen.getByLabelText('Soru metni'), {
      target: { value: 'Güncel soru' }
    });
    fireEvent.click(screen.getByRole('radio', { name: 'B' }));
    fireEvent.change(screen.getByLabelText('Süre (saniye)'), { target: { value: '45' } });
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Soru güncellendi.'));
    expect(updates).toEqual([
      {
        id: 'q1',
        body: {
          text: 'Güncel soru',
          options: ['Kırmızı', 'Mavi', 'Yeşil'],
          correctAnswer: 'B',
          durationSeconds: 45
        }
      }
    ]);
    expect(await screen.findByText('Güncel soru')).toBeInTheDocument();
    const updatedRow = rowFor('Güncel soru');
    expect(within(updatedRow).getByText('B')).toBeInTheDocument();
    expect(within(updatedRow).getByText('45')).toBeInTheDocument();

    fireEvent.click(within(updatedRow).getByRole('button', { name: 'Sil' }));
    expect(screen.getByText('Bu soruyu silmek istediğinize emin misiniz?')).toBeInTheDocument();
    expect(updatedRow.querySelector('.ks-schedule__actions .ks-button--danger')).not.toBeNull();
    fireEvent.click(within(updatedRow).getByRole('button', { name: 'Vazgeç' }));
    expect(
      screen.queryByText('Bu soruyu silmek istediğinize emin misiniz?')
    ).not.toBeInTheDocument();
    expect(deleteCalls).toHaveLength(0);

    fireEvent.click(within(updatedRow).getByRole('button', { name: 'Sil' }));
    fireEvent.click(within(updatedRow).getByRole('button', { name: 'Evet' }));
    expect(await screen.findByRole('button', { name: 'Siliniyor...' })).toBeDisabled();
    expect(deleteCalls).toEqual(['q1']);

    resolveDelete!(new Response(null, { status: 204 }));
    current = current.filter((item) => item.id !== 'q1');

    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Soru silindi.'));
    await waitFor(() => expect(screen.queryByText('Güncel soru')).not.toBeInTheDocument());
    expect(screen.getByText('KKD ne demektir?')).toBeInTheDocument();
  });

  it('downloads the Excel template', async () => {
    const templateBytes = new Uint8Array([0x50, 0x4b, 0x03, 0x04]);
    const fetchMock = stubApi({
      list: () => jsonResponse([]),
      template: () =>
        new Response(templateBytes, {
          status: 200,
          headers: { 'Content-Type': XLSX_MIME }
        })
    });
    vi.stubGlobal('fetch', fetchMock);

    const createObjectURL = vi.fn((_blob: Blob) => 'blob:quiz-template');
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
      render(<QuizQuestionBankPage />);
      await screen.findByText('Henüz soru yok');

      fireEvent.click(screen.getByRole('button', { name: 'Excel şablonu indir' }));

      await waitFor(() => expect(clicked).toHaveLength(1));
      expect(createObjectURL).toHaveBeenCalledTimes(1);
      expect(createObjectURL.mock.calls[0][0]).toBeInstanceOf(Blob);
      expect(clicked[0]).toEqual({
        download: 'soru-bankasi-sablonu.xlsx',
        href: 'blob:quiz-template'
      });
      expect(revokeObjectURL).toHaveBeenCalledWith('blob:quiz-template');
      const templateCall = fetchMock.mock.calls.find(([input]) =>
        String(input).endsWith('/api/quiz/questions/template')
      );
      expect(templateCall?.[1]?.method ?? 'GET').toBe('GET');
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

  it('imports questions and shows row errors keeping the list unchanged', async () => {
    const existing = question();
    let current: QuizQuestion[] = [existing];
    const importedQuestion = question({
      id: 'q-import',
      text: 'Excel sorusu',
      options: ['Evet', 'Hayır'],
      correctAnswer: 'A',
      durationSeconds: 20
    });
    let resolveFirstImport: ((response: Response) => void) | null = null;
    let importCalls = 0;
    const capturedForms: FormData[] = [];
    const fetchMock = stubApi({
      list: () => jsonResponse(current),
      import: (form) => {
        importCalls += 1;
        capturedForms.push(form);
        if (importCalls === 1) {
          return new Promise<Response>((resolve) => {
            resolveFirstImport = resolve;
          });
        }
        current = [importedQuestion, ...current];
        return jsonResponse({ importedCount: 2 });
      }
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<QuizQuestionBankPage />);
    await screen.findByText('Yangın söndürücü hangi renktir?');

    const file = new File(['xlsx-bytes'], 'sorular.xlsx', { type: XLSX_MIME });
    fireEvent.change(screen.getByLabelText('Excel dosyası'), {
      target: { files: [file] }
    });
    fireEvent.click(screen.getByRole('button', { name: 'İçe aktar' }));

    const importingButton = await screen.findByRole('button', { name: 'İçe aktarılıyor...' });
    expect(importingButton).toBeDisabled();
    expect(importCalls).toBe(1);

    resolveFirstImport!(
      jsonResponse(
        {
          title: 'Excel içe aktarılamadı.',
          errors: [
            rowError(2, 'Süre 5 ile 120 saniye arasında tam sayı olmalıdır.'),
            rowError(3, 'Soru metni zorunludur.', 'Doğru cevap dolu seçeneklerden biri olmalıdır (A–F).')
          ]
        },
        400
      )
    );

    const alert = screen.getByRole('alert');
    await waitFor(() => expect(alert).toHaveTextContent('Excel içe aktarılamadı.'));
    expect(alert).toHaveTextContent('Hatalı satırlar');
    expect(alert).toHaveTextContent('Satır 2: Süre 5 ile 120 saniye arasında tam sayı olmalıdır.');
    expect(alert).toHaveTextContent(
      'Satır 3: Soru metni zorunludur. Doğru cevap dolu seçeneklerden biri olmalıdır (A–F).'
    );
    expect(screen.queryByText('Excel sorusu')).not.toBeInTheDocument();
    expect(screen.getAllByRole('row')).toHaveLength(2);
    expect(capturedForms[0].get('file')).toBeInstanceOf(File);
    expect((capturedForms[0].get('file') as File).name).toBe('sorular.xlsx');
    const firstImportCall = fetchMock.mock.calls.find(([input, init]) =>
      String(input).endsWith('/api/quiz/questions/import') && init?.method === 'POST'
    );
    expect((firstImportCall?.[1]?.headers as Headers).get('X-XSRF-TOKEN')).toBe('token');

    const secondFile = new File(['xlsx-bytes-2'], 'sorular-2.xlsx', { type: XLSX_MIME });
    const fileInput = screen.getByLabelText('Excel dosyası') as HTMLInputElement;
    let assignedValue: string | null = null;
    const valueDescriptor = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value')!;
    Object.defineProperty(fileInput, 'value', {
      configurable: true,
      get() {
        return valueDescriptor.get!.call(this);
      },
      set(next: string) {
        assignedValue = next;
        valueDescriptor.set!.call(this, next);
      }
    });
    fireEvent.change(fileInput, {
      target: { files: [secondFile] }
    });
    fireEvent.click(screen.getByRole('button', { name: 'İçe aktar' }));

    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent(
      'Excel içe aktarıldı: 2 soru eklendi.'
    ));
    expect(await screen.findByText('Excel sorusu')).toBeInTheDocument();
    expect(screen.getByRole('alert')).toBeEmptyDOMElement();
    expect(importCalls).toBe(2);
    expect(assignedValue).toBe('');
    expect(fileInput.value).toBe('');
  });

  it('updates persistent live regions without replacing them', async () => {
    let current: QuizQuestion[] = [];
    const createdQuestion = question({
      id: 'q-persistent',
      text: 'Kalıcı bölge sorusu',
      options: ['Bir', 'İki'],
      correctAnswer: 'A',
      durationSeconds: 20
    });
    vi.stubGlobal(
      'fetch',
      stubApi({
        list: () => jsonResponse(current),
        create: () => {
          current = [createdQuestion, ...current];
          return jsonResponse(createdQuestion, 201);
        }
      })
    );

    render(<QuizQuestionBankPage />);
    await screen.findByText('Henüz soru yok');

    const statusRegion = screen.getByRole('status');
    const alertRegion = screen.getByRole('alert');
    await waitFor(() => expect(statusRegion).toBeEmptyDOMElement());
    expect(alertRegion).toBeEmptyDOMElement();

    fireEvent.click(screen.getByRole('button', { name: 'Yeni soru' }));
    fireEvent.change(screen.getByLabelText('Seçenek A'), { target: { value: 'Bir' } });
    fireEvent.change(screen.getByLabelText('Seçenek B'), { target: { value: 'İki' } });
    fireEvent.click(screen.getByRole('radio', { name: 'A' }));
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => expect(alertRegion).toHaveTextContent('Soru metni zorunludur.'));
    expect(screen.getByRole('alert')).toBe(alertRegion);
    expect(statusRegion).toBeEmptyDOMElement();
    const visibleError = screen.getByText('Soru metni zorunludur.', {
      selector: 'p.ks-notice--error'
    });
    expect(visibleError).not.toHaveAttribute('role');
    expect(visibleError).not.toHaveAttribute('aria-live');

    fireEvent.change(screen.getByLabelText('Soru metni'), {
      target: { value: 'Kalıcı bölge sorusu' }
    });
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => expect(statusRegion).toHaveTextContent('Soru kaydedildi.'));
    expect(screen.getByRole('status')).toBe(statusRegion);
    expect(screen.getByRole('alert')).toBe(alertRegion);
    expect(alertRegion).toBeEmptyDOMElement();
    const visibleStatus = screen.getByText('Soru kaydedildi.', {
      selector: 'p.ks-notice--success'
    });
    expect(visibleStatus).not.toHaveAttribute('role');
  });

  it('keeps a logical keyboard order through the editor and Excel form', async () => {
    vi.stubGlobal('fetch', stubApi({ list: () => jsonResponse([]) }));

    render(<QuizQuestionBankPage />);
    await screen.findByText(texts.quizEmpty);
    fireEvent.click(screen.getByRole('button', { name: texts.quizNewQuestion }));

    const questionText = screen.getByLabelText(texts.quizQuestionText);
    const optionA = screen.getByLabelText('Seçenek A');
    const optionB = screen.getByLabelText('Seçenek B');
    const optionC = screen.getByLabelText('Seçenek C');
    const optionD = screen.getByLabelText('Seçenek D');
    fireEvent.change(optionA, { target: { value: 'Birinci' } });
    fireEvent.change(optionB, { target: { value: 'İkinci' } });
    fireEvent.change(optionC, { target: { value: 'Üçüncü' } });
    fireEvent.change(optionD, { target: { value: 'Dördüncü' } });

    const addOption = screen.getByRole('button', { name: texts.quizAddOption });
    const correctGroup = screen.getByRole('group', { name: texts.quizCorrectAnswerLegend });
    const radios = within(correctGroup).getAllByRole('radio');
    const duration = screen.getByLabelText(texts.quizDuration);
    const save = screen.getByRole('button', { name: texts.quizSave });
    const cancel = screen.getByRole('button', { name: texts.quizCancel });
    const template = screen.getByRole('button', { name: texts.quizTemplateButton });
    const file = screen.getByLabelText(texts.quizImportFileLabel);
    const importButton = screen.getByRole('button', { name: texts.quizImportButton });

    expectTabOrder([
      questionText,
      optionA,
      optionB,
      optionC,
      optionD,
      addOption,
      ...radios,
      duration,
      save,
      cancel,
      template,
      file,
      importButton
    ]);
  });

  it('shows file error from Excel import', async () => {
    const existing = question();
    let importCalls = 0;
    const fetchMock = stubApi({
      list: () => jsonResponse([existing]),
      import: () => {
        importCalls += 1;
        return jsonResponse(
          { title: 'Yalnız Excel (.xlsx) dosyaları yükleyebilirsiniz.' },
          400
        );
      }
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<QuizQuestionBankPage />);
    await screen.findByText('Yangın söndürücü hangi renktir?');

    fireEvent.click(screen.getByRole('button', { name: 'İçe aktar' }));
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Excel dosyası seçmelisiniz.'));
    expect(importCalls).toBe(0);
    expect(screen.getByText('Yangın söndürücü hangi renktir?')).toBeInTheDocument();

    const wrongFile = new File(['merhaba'], 'notlar.txt', { type: 'text/plain' });
    fireEvent.change(screen.getByLabelText('Excel dosyası'), {
      target: { files: [wrongFile] }
    });
    fireEvent.click(screen.getByRole('button', { name: 'İçe aktar' }));

    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent(
      'Yalnız Excel (.xlsx) dosyaları yükleyebilirsiniz.'
    ));
    expect(importCalls).toBe(1);
    expect(screen.getByText('Yangın söndürücü hangi renktir?')).toBeInTheDocument();
    expect(screen.getAllByRole('row')).toHaveLength(2);
  });

  it('has labeled fields and announces errors', async () => {
    const fetchMock = stubApi({
      list: () => jsonResponse([]),
      create: () => jsonResponse({ title: 'Soru bankası kaydı çakıştı.' }, 409)
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<QuizQuestionBankPage />);
    await screen.findByText('Henüz soru yok');
    fireEvent.click(screen.getByRole('button', { name: 'Yeni soru' }));

    expect(screen.getByRole('heading', { name: 'Yeni soru' }).closest('.ks-panel')).not.toBeNull();
    expect(screen.getByLabelText('Soru metni')).toHaveValue('');
    const optionsGroup = screen.getByRole('group', { name: 'Seçenekler' });
    expect(optionsGroup).toHaveClass('ks-fieldset');
    expect(within(optionsGroup).getByLabelText('Seçenek A')).toHaveValue('');
    expect(within(optionsGroup).getByLabelText('Seçenek D')).toHaveValue('');
    expect(screen.queryByLabelText('Seçenek E')).not.toBeInTheDocument();

    const addOption = screen.getByRole('button', { name: 'Seçenek ekle' });
    fireEvent.click(addOption);
    expect(screen.getByLabelText('Seçenek E')).toBeInTheDocument();
    fireEvent.click(addOption);
    expect(screen.getByLabelText('Seçenek F')).toBeInTheDocument();
    expect(addOption).toBeDisabled();

    const answerGroup = screen.getByRole('group', { name: 'Doğru cevap' });
    expect(answerGroup.querySelector('.ks-checkbox-list')).not.toBeNull();
    expect(answerGroup.querySelector('label')).toHaveClass('ks-checkbox-row');
    expect(within(answerGroup).getAllByRole('radio')).toHaveLength(6);
    expect(within(answerGroup).getByRole('radio', { name: 'A' })).toBeDisabled();

    fireEvent.change(screen.getByLabelText('Seçenek A'), { target: { value: 'Bir' } });
    fireEvent.change(screen.getByLabelText('Seçenek B'), { target: { value: 'İki' } });
    expect(within(answerGroup).getByRole('radio', { name: 'A' })).toBeEnabled();
    expect(within(answerGroup).getByRole('radio', { name: 'C' })).toBeDisabled();
    fireEvent.click(within(answerGroup).getByRole('radio', { name: 'A' }));
    expect(within(answerGroup).getByRole('radio', { name: 'A' })).toBeChecked();

    fireEvent.change(screen.getByLabelText('Soru metni'), { target: { value: 'Deneme sorusu' } });
    fireEvent.change(screen.getByLabelText('Süre (saniye)'), { target: { value: '20.5' } });
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent(
      'Süre 5 ile 120 saniye arasında tam sayı olmalıdır.'
    ));
    expect(screen.getByLabelText('Süre (saniye)')).toHaveValue('20.5');
    expect(screen.getByLabelText('Seçenek A')).toHaveValue('Bir');
    expect(within(answerGroup).getByRole('radio', { name: 'A' })).toBeChecked();

    fireEvent.change(screen.getByLabelText('Süre (saniye)'), { target: { value: '30' } });
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Soru bankası kaydı çakıştı.'));
    expect(screen.getByLabelText('Soru metni')).toBeInTheDocument();
    expect(screen.getByLabelText('Seçenek B')).toHaveValue('İki');
    expect(screen.getByLabelText('Süre (saniye)')).toHaveValue('30');
  });

  it('renders long questions and row errors without overflow and announces status', async () => {
    const longQuestionText = 'UzunSoruMetni'.repeat(34);
    const longErrorMessage = 'UzunHataMesaji'.repeat(30);
    let current: QuizQuestion[] = [question({ text: longQuestionText })];
    let importCalls = 0;
    const addedQuestion = question({
      id: 'q-imported',
      text: 'İçe aktarılan uzun soru',
      options: ['Evet', 'Hayır'],
      correctAnswer: 'A',
      durationSeconds: 20
    });

    vi.stubGlobal(
      'fetch',
      stubApi({
        list: () => jsonResponse(current),
        import: () => {
          importCalls += 1;
          if (importCalls === 1) {
            return jsonResponse(
              {
                title: 'Excel içe aktarılamadı.',
                errors: [rowError(7, longErrorMessage)]
              },
              400
            );
          }

          current = [addedQuestion, ...current];
          return jsonResponse({ importedCount: 1 });
        }
      })
    );

    render(<QuizQuestionBankPage />);
    const cell = await screen.findByText(longQuestionText);
    const td = cell.closest('td') as HTMLTableCellElement;
    expect(td).toHaveStyle({ overflowWrap: 'anywhere' });
    const tableWrapper = screen.getByRole('table').parentElement as HTMLElement;
    expect(tableWrapper).toHaveStyle({ overflowX: 'auto' });

    const file = new File(['xlsx'], 'uzun.xlsx', { type: XLSX_MIME });
    fireEvent.change(screen.getByLabelText('Excel dosyası'), { target: { files: [file] } });
    fireEvent.click(screen.getByRole('button', { name: 'İçe aktar' }));

    const alertRegion = screen.getByRole('alert');
    await waitFor(() => expect(alertRegion).toHaveTextContent('Excel içe aktarılamadı.'));
    expect(alertRegion).toHaveTextContent(new RegExp(`Satır 7: ${longErrorMessage}`));
    const visibleAlert = (
      await screen.findByText('Excel içe aktarılamadı.', { selector: 'p' })
    ).closest('div.ks-import-errors') as HTMLElement;
    expect(visibleAlert).not.toBeNull();
    expect(visibleAlert).toHaveClass('ks-notice', 'ks-notice--error', 'ks-import-errors');
    expect(visibleAlert).not.toHaveAttribute('role');
    expect(visibleAlert).not.toHaveAttribute('aria-live');
    const rowItem = within(visibleAlert).getByText(new RegExp(`^Satır 7: ${longErrorMessage}$`));
    expect(rowItem).toHaveStyle({ overflowWrap: 'anywhere' });
    expect(visibleAlert).toHaveStyle({ overflowWrap: 'anywhere' });

    fireEvent.change(screen.getByLabelText('Excel dosyası'), { target: { files: [file] } });
    fireEvent.click(screen.getByRole('button', { name: 'İçe aktar' }));

    const status = screen.getByRole('status');
    await waitFor(() => expect(status).toHaveTextContent('Excel içe aktarıldı: 1 soru eklendi.'));
    expect(screen.getByRole('alert')).toBe(alertRegion);
    expect(alertRegion).toBeEmptyDOMElement();
    expect(await screen.findByText('İçe aktarılan uzun soru')).toBeInTheDocument();
    expect(texts.quizImportRowErrorsHeading).toBe('Hatalı satırlar');
  });

  it('disables save and cancel while saving a question', async () => {
    let resolveSave: ((response: Response) => void) | null = null;
    vi.stubGlobal(
      'fetch',
      stubApi({
        list: () => jsonResponse([]),
        create: () =>
          new Promise<Response>((resolve) => {
            resolveSave = resolve;
          })
      })
    );

    render(<QuizQuestionBankPage />);
    await screen.findByText('Henüz soru yok');
    fireEvent.click(screen.getByRole('button', { name: 'Yeni soru' }));
    fireEvent.change(screen.getByLabelText('Soru metni'), {
      target: { value: 'Kaydedilecek soru' }
    });
    fireEvent.change(screen.getByLabelText('Seçenek A'), { target: { value: 'Bir' } });
    fireEvent.change(screen.getByLabelText('Seçenek B'), { target: { value: 'İki' } });
    fireEvent.click(screen.getByRole('radio', { name: 'A' }));
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));

    const savingButton = await screen.findByRole('button', { name: 'Kaydediliyor...' });
    expect(savingButton).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Vazgeç' })).toBeDisabled();

    resolveSave!(jsonResponse(question({ text: 'Kaydedilecek soru' })));
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Soru kaydedildi.'));
  });

  it('disables template download while busy and shows template error', async () => {
    let resolveTemplate: ((response: Response) => void) | null = null;
    vi.stubGlobal(
      'fetch',
      stubApi({
        list: () => jsonResponse([]),
        template: () =>
          new Promise<Response>((resolve) => {
            resolveTemplate = resolve;
          })
      })
    );

    render(<QuizQuestionBankPage />);
    await screen.findByText('Henüz soru yok');
    fireEvent.click(screen.getByRole('button', { name: 'Excel şablonu indir' }));

    const busyButton = await screen.findByRole('button', { name: 'Şablon indiriliyor...' });
    expect(busyButton).toBeDisabled();
    resolveTemplate!(jsonResponse({ title: 'Şablon sunucuda üretilemedi.' }, 500));

    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent(
      'Şablon sunucuda üretilemedi.'
    ));
    expect(screen.getByRole('button', { name: 'Excel şablonu indir' })).toBeEnabled();
  });

  it('pins validation bounds, field limits and the default duration', async () => {
    let current: QuizQuestion[] = [];
    const postedBodies: Record<string, unknown>[] = [];
    vi.stubGlobal(
      'fetch',
      stubApi({
        list: () => jsonResponse(current),
        create: (body) => {
          postedBodies.push(body);
          const created = question({
            id: `q${postedBodies.length}`,
            text: String(body.text),
            options: body.options as string[],
            correctAnswer: String(body.correctAnswer),
            durationSeconds: Number(body.durationSeconds)
          });
          current = [created, ...current];
          return jsonResponse(created, 201);
        }
      })
    );

    render(<QuizQuestionBankPage />);
    await screen.findByText('Henüz soru yok');
    fireEvent.click(screen.getByRole('button', { name: 'Yeni soru' }));

    const textField = screen.getByLabelText('Soru metni');
    expect(textField).toHaveAttribute('maxlength', '500');
    expect(screen.getByLabelText('Seçenek A')).toHaveAttribute('maxlength', '200');
    expect(screen.getByLabelText('Süre (saniye)')).toHaveAttribute('inputmode', 'numeric');

    fireEvent.change(textField, { target: { value: 'S'.repeat(501) } });
    fireEvent.change(screen.getByLabelText('Seçenek A'), { target: { value: 'Bir' } });
    fireEvent.change(screen.getByLabelText('Seçenek B'), { target: { value: 'İki' } });
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent(
      'Soru metni en fazla 500 karakter olabilir.'
    ));
    expect(postedBodies).toHaveLength(0);

    fireEvent.change(textField, { target: { value: 'Sınır sorusu' } });
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent(
      'Doğru cevap dolu seçeneklerden biri olmalıdır (A–F).'
    ));

    fireEvent.change(screen.getByLabelText('Seçenek B'), { target: { value: '' } });
    fireEvent.change(screen.getByLabelText('Seçenek C'), { target: { value: 'Üç' } });
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent(
      'Seçenekler boşluk bırakılmadan doldurulmalıdır.'
    ));

    fireEvent.change(screen.getByLabelText('Seçenek C'), { target: { value: '' } });
    fireEvent.change(screen.getByLabelText('Seçenek B'), { target: { value: 'B'.repeat(201) } });
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent(
      'Seçenek en fazla 200 karakter olabilir.'
    ));
    expect(postedBodies).toHaveLength(0);

    fireEvent.change(screen.getByLabelText('Seçenek B'), { target: { value: '' } });
    fireEvent.click(screen.getByRole('radio', { name: 'A' }));
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent(
      'Soru 2 ile 6 arasında seçenek içermelidir.'
    ));
    expect(postedBodies).toHaveLength(0);

    fireEvent.change(screen.getByLabelText('Seçenek B'), { target: { value: 'İki' } });
    fireEvent.click(screen.getByRole('radio', { name: 'A' }));
    fireEvent.change(screen.getByLabelText('Süre (saniye)'), { target: { value: '4' } });
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent(
      'Süre 5 ile 120 saniye arasında tam sayı olmalıdır.'
    ));
    fireEvent.change(screen.getByLabelText('Süre (saniye)'), { target: { value: '121' } });
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));
    expect(screen.getByRole('alert')).toHaveTextContent(
      'Süre 5 ile 120 saniye arasında tam sayı olmalıdır.'
    );
    expect(postedBodies).toHaveLength(0);

    fireEvent.change(screen.getByLabelText('Süre (saniye)'), { target: { value: '5' } });
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));
    expect(await screen.findByRole('cell', { name: 'Sınır sorusu' })).toBeInTheDocument();
    expect(postedBodies[0]).toMatchObject({ durationSeconds: 5 });

    fireEvent.click(screen.getByRole('button', { name: 'Yeni soru' }));
    fireEvent.change(screen.getByLabelText('Soru metni'), { target: { value: 'Üst sınır' } });
    fireEvent.change(screen.getByLabelText('Seçenek A'), { target: { value: 'Bir' } });
    fireEvent.change(screen.getByLabelText('Seçenek B'), { target: { value: 'İki' } });
    fireEvent.click(screen.getByRole('radio', { name: 'A' }));
    fireEvent.change(screen.getByLabelText('Süre (saniye)'), { target: { value: '120' } });
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));
    expect(await screen.findByRole('cell', { name: 'Üst sınır' })).toBeInTheDocument();
    expect(postedBodies[1]).toMatchObject({ durationSeconds: 120 });

    fireEvent.click(screen.getByRole('button', { name: 'Yeni soru' }));
    fireEvent.change(screen.getByLabelText('Soru metni'), {
      target: { value: 'Varsayılan süre' }
    });
    fireEvent.change(screen.getByLabelText('Seçenek A'), { target: { value: 'Bir' } });
    fireEvent.change(screen.getByLabelText('Seçenek B'), { target: { value: 'İki' } });
    fireEvent.click(screen.getByRole('radio', { name: 'A' }));
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));
    expect(await screen.findByRole('cell', { name: 'Varsayılan süre' })).toBeInTheDocument();
    expect(postedBodies[2]).toMatchObject({ durationSeconds: 20 });
  });

  it('shows a Turkish alert when deleting a question fails', async () => {
    const existing = question();
    vi.stubGlobal(
      'fetch',
      stubApi({
        list: () => jsonResponse([existing]),
        remove: () => jsonResponse({ title: 'Soru silinemedi.' }, 500)
      })
    );

    render(<QuizQuestionBankPage />);
    await screen.findByText(existing.text);
    const row = rowFor(existing.text);
    fireEvent.click(within(row).getByRole('button', { name: 'Sil' }));
    fireEvent.click(within(row).getByRole('button', { name: 'Evet' }));

    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Soru silinemedi.'));
    expect(screen.getByText(existing.text)).toBeInTheDocument();
    expect(within(row).getByRole('button', { name: 'Evet' })).toBeEnabled();
  });
});
