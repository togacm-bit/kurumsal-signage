import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { ConsentPage } from './ConsentPage';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

interface ConsentItem {
  type: 'audio' | 'video';
  typeLabel: string;
  textVersion: string;
  text: string;
  status: 'granted' | 'not_given' | 'withdrawn';
  statusLabel: string;
}

function item(
  type: 'audio' | 'video',
  status: ConsentItem['status'],
  overrides: Partial<ConsentItem> = {}
): ConsentItem {
  return {
    type,
    typeLabel: type === 'audio' ? 'Ses' : 'Görüntü',
    textVersion: 'v1',
    text: type === 'audio' ? 'Ses işleme açık rıza metni.' : 'Görüntü işleme açık rıza metni.',
    status,
    statusLabel:
      status === 'granted' ? 'Verildi' : status === 'withdrawn' ? 'Geri çekildi' : 'Verilmedi',
    ...overrides
  };
}

function consentPayload(
  audioStatus: ConsentItem['status'],
  videoStatus: ConsentItem['status']
): { items: ConsentItem[] } {
  return { items: [item('audio', audioStatus), item('video', videoStatus)] };
}

function stubApi(handlers: {
  get?: () => Response | Promise<Response>;
  post?: (body: { type: 'audio' | 'video'; event: 'granted' | 'withdrawn' }) => Response | Promise<Response>;
}) {
  return vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input);
    const method = init?.method ?? 'GET';
    if (url.endsWith('/api/auth/antiforgery')) return jsonResponse({ token: 'token' });
    if (url.endsWith('/api/consent/me') && method === 'GET') {
      return (handlers.get ?? (() => jsonResponse(consentPayload('not_given', 'not_given'))))();
    }
    if (url.endsWith('/api/consent/events') && method === 'POST') {
      const body = JSON.parse(String(init?.body ?? '{}')) as {
        type: 'audio' | 'video';
        event: 'granted' | 'withdrawn';
      };
      return (handlers.post ?? (() => jsonResponse(consentPayload('not_given', 'not_given'))))(body);
    }
    return jsonResponse({}, 404);
  });
}

function postCalls(fetchMock: ReturnType<typeof stubApi>) {
  return fetchMock.mock.calls.filter(
    ([input, init]) => String(input).endsWith('/api/consent/events') && init?.method === 'POST'
  );
}

describe('ConsentPage', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('renders both consent types with versioned text and statuses', async () => {
    vi.stubGlobal(
      'fetch',
      stubApi({ get: () => jsonResponse(consentPayload('granted', 'withdrawn')) })
    );

    const view = render(<ConsentPage />);

    expect(await screen.findByRole('heading', { name: 'Açık Rıza' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Ses' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Görüntü' })).toBeInTheDocument();
    expect(screen.getAllByText('Metin sürümü: v1')).toHaveLength(2);
    expect(screen.getByText('Ses işleme açık rıza metni.')).toBeInTheDocument();
    expect(screen.getByText('Görüntü işleme açık rıza metni.')).toBeInTheDocument();

    const audio = screen.getByRole('region', { name: 'Ses' });
    expect(within(audio).getByText('Verildi')).toBeInTheDocument();
    expect(within(audio).getByRole('button', { name: 'Geri çek' })).toBeEnabled();

    const video = screen.getByRole('region', { name: 'Görüntü' });
    expect(within(video).getByText('Geri çekildi')).toBeInTheDocument();
    expect(within(video).getByRole('button', { name: 'Rıza ver' })).toBeEnabled();

    view.unmount();
  });

  it('does not render consent text editing controls', async () => {
    vi.stubGlobal(
      'fetch',
      stubApi({ get: () => jsonResponse(consentPayload('not_given', 'not_given')) })
    );

    const view = render(<ConsentPage />);
    expect(await screen.findByRole('heading', { name: 'Açık Rıza' })).toBeInTheDocument();

    // Rıza metni düzenleme ekranı yoktur: metin girişi/düzenleme kontrolü bulunmaz.
    expect(screen.queryByRole('textbox')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /düzenle|kaydet/i })).not.toBeInTheDocument();
    expect(view.container.querySelector('textarea, input, [contenteditable="true"]')).toBeNull();
  });

  it('grants and withdraws and disables buttons while saving', async () => {
    let resolveFirstPost: ((response: Response) => void) | null = null;
    let audioStatus: ConsentItem['status'] = 'not_given';
    let videoStatus: ConsentItem['status'] = 'not_given';
    const fetchMock = stubApi({
      get: () => jsonResponse(consentPayload(audioStatus, videoStatus)),
      post: (body) => {
        if (body.type === 'audio' && body.event === 'granted') {
          audioStatus = 'granted';
        } else if (body.type === 'audio' && body.event === 'withdrawn') {
          audioStatus = 'withdrawn';
        }
        const response = () => jsonResponse(consentPayload(audioStatus, videoStatus));
        if (resolveFirstPost === null && body.type === 'audio' && body.event === 'granted') {
          return new Promise<Response>((resolve) => {
            resolveFirstPost = resolve;
          });
        }
        return response();
      }
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<ConsentPage />);
    const audio = await screen.findByRole('region', { name: 'Ses' });
    const video = screen.getByRole('region', { name: 'Görüntü' });

    fireEvent.click(within(audio).getByRole('button', { name: 'Rıza ver' }));

    await waitFor(() =>
      expect(within(audio).getByRole('button', { name: 'Rıza ver' })).toBeDisabled()
    );
    expect(within(video).getByRole('button', { name: 'Rıza ver' })).toBeDisabled();

    resolveFirstPost!(jsonResponse(consentPayload('granted', 'not_given')));

    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Rıza kaydedildi.'));
    expect(within(audio).getByText('Verildi')).toBeInTheDocument();
    expect(within(audio).getByRole('button', { name: 'Geri çek' })).toBeEnabled();
    expect(within(video).getByText('Verilmedi')).toBeInTheDocument();
    expect(within(video).getByRole('button', { name: 'Rıza ver' })).toBeEnabled();

    const firstCall = postCalls(fetchMock)[0];
    expect(JSON.parse(String(firstCall[1]?.body))).toEqual({ type: 'audio', event: 'granted' });

    fireEvent.click(within(audio).getByRole('button', { name: 'Geri çek' }));

    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Rıza geri çekildi.'));
    expect(within(audio).getByText('Geri çekildi')).toBeInTheDocument();
    expect(within(audio).getByRole('button', { name: 'Rıza ver' })).toBeEnabled();
    expect(within(video).getByText('Verilmedi')).toBeInTheDocument();

    const secondCall = postCalls(fetchMock)[1];
    expect(JSON.parse(String(secondCall[1]?.body))).toEqual({
      type: 'audio',
      event: 'withdrawn'
    });
  });

  it('renders loading forbidden and error states without losing state', async () => {
    vi.stubGlobal('fetch', vi.fn(() => new Promise<Response>(() => {})));
    const loadingView = render(<ConsentPage />);
    expect(screen.getByRole('status')).toHaveTextContent('Yükleniyor...');
    loadingView.unmount();

    vi.stubGlobal(
      'fetch',
      stubApi({ get: () => jsonResponse({ title: 'Bu işlem için yetkiniz yok.' }, 403) })
    );
    const forbiddenView = render(<ConsentPage />);
    expect(await screen.findByRole('heading', { name: 'Yetkiniz yok' })).toBeInTheDocument();
    forbiddenView.unmount();

    vi.stubGlobal(
      'fetch',
      stubApi({ get: () => jsonResponse({ title: 'Sunucu hatası' }, 500) })
    );
    const serverErrorView = render(<ConsentPage />);
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent(
      'Rıza bilgileri yüklenemedi. Lütfen tekrar deneyin.'
    ));
    serverErrorView.unmount();

    vi.stubGlobal(
      'fetch',
      stubApi({ get: () => jsonResponse({ title: 'Geçersiz istek.' }, 400) })
    );
    const badRequestView = render(<ConsentPage />);
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Geçersiz istek.'));
    badRequestView.unmount();

    vi.stubGlobal(
      'fetch',
      stubApi({
        get: () => jsonResponse(consentPayload('granted', 'not_given')),
        post: () => jsonResponse({ title: 'Geçersiz rıza olayı.' }, 400)
      })
    );
    render(<ConsentPage />);
    const audio = await screen.findByRole('region', { name: 'Ses' });
    fireEvent.click(within(audio).getByRole('button', { name: 'Geri çek' }));

    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Geçersiz rıza olayı.'));
    expect(within(audio).getByText('Verildi')).toBeInTheDocument();
    expect(within(audio).getByRole('button', { name: 'Geri çek' })).toBeEnabled();
  });

  it('has labeled buttons and wraps long text at 390px', async () => {
    vi.stubGlobal('innerWidth', 390);
    const longText = 'Uzun rıza metni '.repeat(20).trim();
    vi.stubGlobal(
      'fetch',
      stubApi({
        get: () =>
          jsonResponse({
            items: [
              item('audio', 'not_given', { text: longText }),
              item('video', 'not_given', { text: longText })
            ]
          })
      })
    );

    render(<ConsentPage />);

    expect(await screen.findByRole('heading', { name: 'Açık Rıza' })).toBeInTheDocument();
    const audio = screen.getByRole('region', { name: 'Ses' });
    expect(within(audio).getByRole('button', { name: 'Rıza ver' })).toBeInTheDocument();
    expect(within(audio).getByText(longText)).toBeInTheDocument();
    expect(audio).toHaveStyle({ overflowWrap: 'anywhere' });

    const video = screen.getByRole('region', { name: 'Görüntü' });
    expect(within(video).getByRole('button', { name: 'Rıza ver' })).toBeInTheDocument();
    expect(video).toHaveStyle({ overflowWrap: 'anywhere' });
  });
});
