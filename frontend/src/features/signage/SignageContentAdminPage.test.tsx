import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { SignageContentAdminPage } from './SignageContentAdminPage';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

interface ContentSummary {
  id: string;
  type: string;
  title: string;
  body: string | null;
  url: string | null;
  durationSeconds: number;
  isActive: boolean;
  sortOrder: number;
  mediaUrl: string | null;
  mediaContentType: string | null;
  mediaSizeBytes: number | null;
  updatedAtUtc: string;
}

function content(overrides: Partial<ContentSummary> = {}): ContentSummary {
  return {
    id: 'c1',
    type: 'Text',
    title: 'Duyuru',
    body: 'Gövde metni',
    url: null,
    durationSeconds: 10,
    isActive: true,
    sortOrder: 1,
    mediaUrl: null,
    mediaContentType: null,
    mediaSizeBytes: null,
    updatedAtUtc: '2026-12-17T09:00:00Z',
    ...overrides
  };
}

interface ApiHandlers {
  list: () => Response | Promise<Response>;
  create?: (form: FormData) => Response | Promise<Response>;
  update?: (id: string, form: FormData) => Response | Promise<Response>;
  remove?: (id: string) => Response | Promise<Response>;
  reorder?: (ids: string[]) => Response | Promise<Response>;
}

function stubApi(handlers: ApiHandlers) {
  return vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input);
    const method = init?.method ?? 'GET';
    if (url.endsWith('/api/auth/antiforgery')) return jsonResponse({ token: 'token' });
    if (url.endsWith('/api/signage/contents') && method === 'GET') return handlers.list();
    if (url.endsWith('/api/signage/contents') && method === 'POST') {
      return handlers.create?.(init?.body as FormData) ?? jsonResponse({}, 500);
    }
    if (url.includes('/api/signage/contents/') && url.endsWith('/order') && method === 'PUT') {
      const body = JSON.parse(String(init?.body)) as { ids: string[] };
      return handlers.reorder?.(body.ids) ?? jsonResponse({}, 500);
    }
    const updateMatch = url.match(/\/api\/signage\/contents\/([^/]+)$/);
    if (updateMatch && method === 'PUT') {
      return handlers.update?.(updateMatch[1], init?.body as FormData) ?? jsonResponse({}, 500);
    }
    if (updateMatch && method === 'DELETE') {
      return handlers.remove?.(updateMatch[1]) ?? jsonResponse({}, 500);
    }
    return jsonResponse({}, 404);
  });
}

describe('SignageContentAdminPage', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('loads and shows the current contents', async () => {
    vi.stubGlobal(
      'fetch',
      stubApi({
        list: () =>
          jsonResponse([
            content(),
            content({
              id: 'c2',
              type: 'WebPage',
              title: 'İSG portalı',
              body: null,
              url: 'https://example.com/isg',
              durationSeconds: 30,
              isActive: false,
              sortOrder: 2
            })
          ])
      })
    );

    render(<SignageContentAdminPage />);

    expect(await screen.findByText('Duyuru')).toBeInTheDocument();
    expect(screen.getByText('İSG portalı')).toBeInTheDocument();
    expect(screen.getByText('Metin')).toBeInTheDocument();
    expect(screen.getByText('Web sayfası')).toBeInTheDocument();
    expect(screen.getByText('30')).toBeInTheDocument();
    expect(screen.getByText('Pasif')).toBeInTheDocument();
  });

  it('creates a content item and refreshes the list', async () => {
    const items: ContentSummary[] = [];
    let captured: FormData | null = null;
    const fetchMock = stubApi({
      list: () => jsonResponse(items),
      create: (form) => {
        captured = form;
        const created = content({
          id: 'new-1',
          title: String(form.get('title')),
          body: String(form.get('body')),
          durationSeconds: Number(form.get('durationSeconds'))
        });
        items.push(created);
        return jsonResponse(created, 201);
      }
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<SignageContentAdminPage />);
    expect(await screen.findByText('Henüz içerik yok')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Yeni içerik' }));
    fireEvent.change(screen.getByLabelText('Başlık'), { target: { value: 'Yeni duyuru' } });
    fireEvent.change(screen.getByLabelText('Metin / gövde'), { target: { value: 'Günün notu' } });
    fireEvent.change(screen.getByLabelText('Süre (saniye)'), { target: { value: '25' } });
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByText('Yeni duyuru')).toBeInTheDocument();
    expect(screen.getByText('İçerik kaydedildi.', { selector: 'p.ks-notice--success' })).toBeInTheDocument();
    expect(screen.queryByText('Henüz içerik yok')).not.toBeInTheDocument();

    const form = captured!;
    expect(form.get('type')).toBe('Text');
    expect(form.get('title')).toBe('Yeni duyuru');
    expect(form.get('body')).toBe('Günün notu');
    expect(form.get('durationSeconds')).toBe('25');
    expect(form.get('isActive')).toBe('true');
    expect(form.get('file')).toBeNull();
  });

  it('uploads a file content as multipart', async () => {
    const items: ContentSummary[] = [];
    let capturedForm: FormData | null = null;
    let capturedInit: RequestInit | undefined;
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      const method = init?.method ?? 'GET';
      if (url.endsWith('/api/auth/antiforgery')) return jsonResponse({ token: 'token' });
      if (url.endsWith('/api/signage/contents') && method === 'GET') return jsonResponse(items);
      if (url.endsWith('/api/signage/contents') && method === 'POST') {
        capturedForm = init?.body as FormData;
        capturedInit = init;
        const created = content({
          id: 'img-1',
          type: 'Image',
          title: 'Fabrika görseli',
          body: null,
          mediaUrl: '/api/signage/contents/img-1/file',
          mediaContentType: 'image/png',
          mediaSizeBytes: 4
        });
        items.push(created);
        return jsonResponse(created, 201);
      }
      return jsonResponse({}, 404);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<SignageContentAdminPage />);
    await screen.findByText('Henüz içerik yok');

    fireEvent.click(screen.getByRole('button', { name: 'Yeni içerik' }));
    fireEvent.change(screen.getByLabelText('İçerik türü'), { target: { value: 'Image' } });
    expect(screen.queryByLabelText('Metin / gövde')).not.toBeInTheDocument();
    fireEvent.change(screen.getByLabelText('Başlık'), { target: { value: 'Fabrika görseli' } });

    const file = new File([new Uint8Array([0x89, 0x50, 0x4e, 0x47])], 'photo.png', {
      type: 'image/png'
    });
    fireEvent.change(screen.getByLabelText('Dosya'), { target: { files: [file] } });
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByText('Fabrika görseli')).toBeInTheDocument();

    const form = capturedForm!;
    expect(form.get('type')).toBe('Image');
    const uploaded = form.get('file');
    expect(uploaded).toBeInstanceOf(File);
    expect((uploaded as File).name).toBe('photo.png');
    // Multipart sınırı tarayıcı üretsin: Content-Type elle yazılmaz, antiforgery başlığı vardır.
    const headers = capturedInit?.headers as Headers;
    expect(headers.get('X-XSRF-TOKEN')).toBe('token');
    expect(headers.get('Content-Type')).toBeNull();
  });

  it('edits duration and active state and deletes content', async () => {
    const items: ContentSummary[] = [content({ title: 'Düzenlenecek' })];
    let updateForm: FormData | null = null;
    let updateId = '';
    let deletedId = '';
    vi.stubGlobal(
      'fetch',
      stubApi({
        list: () => jsonResponse(items),
        update: (id, form) => {
          updateId = id;
          updateForm = form;
          const updated = {
            ...items[0],
            durationSeconds: Number(form.get('durationSeconds')),
            isActive: form.get('isActive') === 'true'
          };
          items[0] = updated;
          return jsonResponse(updated);
        },
        remove: (id) => {
          deletedId = id;
          items.splice(0, items.length);
          return new Response(null, { status: 204 });
        }
      })
    );

    render(<SignageContentAdminPage />);
    expect(await screen.findByText('Düzenlenecek')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Düzenle: Düzenlenecek' }));
    expect(screen.getByLabelText('İçerik türü')).toBeDisabled();
    fireEvent.change(screen.getByLabelText('Süre (saniye)'), { target: { value: '45' } });
    fireEvent.click(screen.getByLabelText('Aktif'));
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => expect(screen.getByText('45')).toBeInTheDocument());
    expect(screen.getByText('Pasif')).toBeInTheDocument();
    expect(updateId).toBe('c1');
    expect(updateForm!.get('durationSeconds')).toBe('45');
    expect(updateForm!.get('isActive')).toBe('false');

    fireEvent.click(screen.getByRole('button', { name: 'Sil: Düzenlenecek' }));
    expect(await screen.findByText('Henüz içerik yok')).toBeInTheDocument();
    expect(screen.getByText('İçerik silindi.', { selector: 'p.ks-notice--success' })).toBeInTheDocument();
    expect(deletedId).toBe('c1');
  });

  it('reorders contents with move up and down', async () => {
    const items: ContentSummary[] = [
      content({ id: 'c1', title: 'Birinci', sortOrder: 1 }),
      content({ id: 'c2', title: 'İkinci', sortOrder: 2 }),
      content({ id: 'c3', title: 'Üçüncü', sortOrder: 3 })
    ];
    let requestedIds: string[] = [];
    vi.stubGlobal(
      'fetch',
      stubApi({
        list: () => jsonResponse(items),
        reorder: (ids) => {
          requestedIds = ids;
          const reordered = ids.map((id, index) => ({
            ...items.find((item) => item.id === id)!,
            sortOrder: index + 1
          }));
          items.splice(0, items.length, ...reordered);
          return jsonResponse(reordered);
        }
      })
    );

    render(<SignageContentAdminPage />);
    expect(await screen.findByText('Birinci')).toBeInTheDocument();

    expect(screen.getByRole('button', { name: 'Yukarı taşı: Birinci' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Aşağı taşı: Üçüncü' })).toBeDisabled();

    fireEvent.click(screen.getByRole('button', { name: 'Aşağı taşı: Birinci' }));

    await waitFor(() => expect(requestedIds).toEqual(['c2', 'c1', 'c3']));
    const rows = screen.getAllByRole('row').slice(1);
    expect(within(rows[0]).getByText('İkinci')).toBeInTheDocument();
    expect(within(rows[0]).getByText('1')).toBeInTheDocument();
    expect(within(rows[1]).getByText('Birinci')).toBeInTheDocument();
    expect(within(rows[1]).getByText('2')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Yukarı taşı: Üçüncü' }));
    await waitFor(() => expect(requestedIds).toEqual(['c2', 'c3', 'c1']));
  });

  it('renders loading, empty and error states', async () => {
    vi.stubGlobal('fetch', vi.fn(() => new Promise<Response>(() => {})));
    const loadingView = render(<SignageContentAdminPage />);
    expect(screen.getByRole('status')).toHaveTextContent('Yükleniyor...');
    loadingView.unmount();

    vi.stubGlobal('fetch', stubApi({ list: () => jsonResponse([]) }));
    const emptyView = render(<SignageContentAdminPage />);
    expect(await screen.findByText('Henüz içerik yok')).toBeInTheDocument();
    emptyView.unmount();

    vi.stubGlobal(
      'fetch',
      stubApi({ list: () => jsonResponse({ title: 'Sunucu hatası oluştu.' }, 500) })
    );
    render(<SignageContentAdminPage />);
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Sunucu hatası oluştu.'));
  });

  it('shows saving state and success feedback after create', async () => {
    const items: ContentSummary[] = [];
    let resolveCreate: ((response: Response) => void) | null = null;
    vi.stubGlobal(
      'fetch',
      stubApi({
        list: () => jsonResponse(items),
        create: () =>
          new Promise<Response>((resolve) => {
            resolveCreate = resolve;
          })
      })
    );

    render(<SignageContentAdminPage />);
    await screen.findByText('Henüz içerik yok');

    fireEvent.click(screen.getByRole('button', { name: 'Yeni içerik' }));
    fireEvent.change(screen.getByLabelText('Başlık'), { target: { value: 'Bekleyen' } });
    fireEvent.change(screen.getByLabelText('Metin / gövde'), { target: { value: 'Gövde' } });
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));

    const savingButton = await screen.findByRole('button', { name: 'Kaydediliyor...' });
    expect(savingButton).toBeDisabled();

    const created = content({ id: 'new-1', title: 'Bekleyen', body: 'Gövde' });
    items.push(created);
    resolveCreate!(jsonResponse(created, 201));

    expect(await screen.findByText('İçerik kaydedildi.', { selector: 'p.ks-notice--success' })).toBeInTheDocument();
    expect(screen.getByText('Bekleyen')).toBeInTheDocument();
  });

  it('shows validation error in Turkish and keeps entered values', async () => {
    vi.stubGlobal(
      'fetch',
      stubApi({
        list: () => jsonResponse([]),
        create: () => jsonResponse({ title: 'Başlık en fazla 120 karakter olabilir.' }, 400)
      })
    );

    render(<SignageContentAdminPage />);
    await screen.findByText('Henüz içerik yok');

    fireEvent.click(screen.getByRole('button', { name: 'Yeni içerik' }));
    fireEvent.change(screen.getByLabelText('Başlık'), { target: { value: 'Korunacak başlık' } });
    fireEvent.change(screen.getByLabelText('Metin / gövde'), { target: { value: 'Korunacak gövde' } });
    fireEvent.change(screen.getByLabelText('Süre (saniye)'), { target: { value: '42' } });
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent(
      'Başlık en fazla 120 karakter olabilir.'
    ));
    expect(screen.getByLabelText('Başlık')).toHaveValue('Korunacak başlık');
    expect(screen.getByLabelText('Metin / gövde')).toHaveValue('Korunacak gövde');
    expect(screen.getByLabelText('Süre (saniye)')).toHaveValue(42);
  });

  it('has labeled fields and announces validation errors', async () => {
    vi.stubGlobal(
      'fetch',
      stubApi({
        list: () => jsonResponse([]),
        create: () => jsonResponse({ title: 'Başlık zorunludur.' }, 400)
      })
    );

    render(<SignageContentAdminPage />);
    await screen.findByText('Henüz içerik yok');

    fireEvent.click(screen.getByRole('button', { name: 'Yeni içerik' }));

    // Tüm alanlar etiketli ve sekme sırasında erişilebilir; submit native form düğmesidir.
    const typeSelect = screen.getByLabelText('İçerik türü');
    const titleInput = screen.getByLabelText('Başlık');
    const bodyInput = screen.getByLabelText('Metin / gövde');
    const durationInput = screen.getByLabelText('Süre (saniye)');
    const activeCheckbox = screen.getByLabelText('Aktif');
    for (const control of [typeSelect, titleInput, bodyInput, durationInput, activeCheckbox]) {
      expect(control).toBeVisible();
      expect(control).not.toHaveAttribute('tabindex', '-1');
    }

    const formElement = titleInput.closest('form')!;
    const saveButton = within(formElement).getByRole('button', { name: 'Kaydet' });
    expect(saveButton).toHaveAttribute('type', 'submit');
    expect(saveButton).toBeEnabled();

    // Klavye ile form gönderimi (native submit — Enter/Tab akışıyla aynı yol) doğrulama hatasını duyurur.
    fireEvent.submit(formElement);
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Başlık zorunludur.'));
    expect(titleInput).toBeVisible();

    // Türe özgü alanlar etiketleriyle görünür.
    fireEvent.change(typeSelect, { target: { value: 'WebPage' } });
    expect(screen.getByLabelText('Web adresi')).toBeVisible();
    expect(screen.queryByLabelText('Metin / gövde')).not.toBeInTheDocument();

    fireEvent.change(typeSelect, { target: { value: 'Video' } });
    expect(screen.getByLabelText('Dosya')).toBeVisible();
    expect(screen.getByLabelText('Dosya')).toHaveAttribute('accept', 'video/mp4,video/webm');
  });

  it('renders the content board with schedule semantics and active status marker', async () => {
    vi.stubGlobal(
      'fetch',
      stubApi({
        list: () =>
          jsonResponse([
            content({ id: 'c1', title: 'Aktif duyuru', isActive: true, sortOrder: 1 }),
            content({
              id: 'c2',
              title: 'Pasif duyuru',
              isActive: false,
              sortOrder: 2
            })
          ])
      })
    );

    render(<SignageContentAdminPage />);

    expect(await screen.findByText('Aktif duyuru')).toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 1, name: 'Signage içerikleri' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Yeni içerik' })).toHaveClass('ks-button--primary');

    const table = screen.getByRole('table');
    expect(table).toHaveClass('ks-schedule');
    expect(table).toHaveAccessibleName('Signage içerik yayın çizelgesi');
    expect(screen.getAllByRole('columnheader').map((header) => header.textContent)).toEqual([
      'Sıra',
      'Başlık',
      'Tür',
      'Süre (sn)',
      'Durum',
      'İşlemler'
    ]);

    const rows = screen.getAllByRole('row').slice(1);
    expect(rows[0]).toHaveAttribute('data-active', 'true');
    expect(rows[1]).toHaveAttribute('data-active', 'false');
    const activeBadge = within(rows[0]).getByText('Aktif');
    expect(activeBadge).toHaveAttribute('data-tone', 'active');
    const passiveBadge = within(rows[1]).getByText('Pasif');
    expect(passiveBadge).toHaveAttribute('data-tone', 'passive');
    expect(within(rows[0]).getByRole('button', { name: 'Sil: Aktif duyuru' })).toHaveClass(
      'ks-button--danger'
    );
  });

  it('guides the user to create the first content in the styled empty state', async () => {
    vi.stubGlobal('fetch', stubApi({ list: () => jsonResponse([]) }));

    render(<SignageContentAdminPage />);

    const empty = await screen.findByText('Henüz içerik yok');
    expect(empty.closest('.ks-empty-state')).not.toBeNull();
    expect(
      screen.getByText('İlk içeriği eklemek için "Yeni içerik" düğmesini kullanın.')
    ).toBeInTheDocument();
    expect(screen.getAllByRole('button', { name: 'Yeni içerik' })).toHaveLength(1);
  });
});
