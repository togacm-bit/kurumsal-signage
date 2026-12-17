import { act, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { SignageScreenPage } from './SignageScreenPage';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

function screenPayload(overrides: Partial<Record<string, unknown>> = {}): Record<string, unknown> {
  return {
    counterConfigured: true,
    daysWithoutAccident: 42,
    infoText: 'Güvenli ve sağlıklı günler dileriz.',
    weather: null,
    contents: [],
    ...overrides
  };
}

function content(overrides: Partial<Record<string, unknown>> = {}): Record<string, unknown> {
  return {
    id: 'c1',
    type: 'Text',
    title: 'Duyuru',
    body: 'Duyuru gövdesi',
    url: null,
    durationSeconds: 10,
    mediaUrl: null,
    ...overrides
  };
}

function stubScreenFetch(body: unknown = screenPayload(), status = 200) {
  return vi.fn(async () => jsonResponse(body, status));
}

function stubMatchMedia(portrait: boolean) {
  vi.stubGlobal('matchMedia', vi.fn(() => ({
    matches: portrait,
    addEventListener: vi.fn(),
    removeEventListener: vi.fn()
  })));
}

describe('SignageScreenPage', () => {
  beforeEach(() => {
    // shouldAdvanceTime: testing-library'nin bekleme döngüsü gerçek zamanla ilerlesin;
    // bileşen interval'leri advanceTimersByTimeAsync ile tetiklenir.
    vi.useFakeTimers({ shouldAdvanceTime: true });
    vi.setSystemTime(new Date('2026-12-15T10:30:00Z'));
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('shows the counter value, the Istanbul clock and the info text', async () => {
    vi.stubGlobal('fetch', stubScreenFetch());

    render(<SignageScreenPage />);

    expect(await screen.findByTestId('days-without-accident')).toHaveTextContent('42');
    expect(screen.getByText('Kazasız Gün')).toBeInTheDocument();
    expect(screen.getByText('Güvenli ve sağlıklı günler dileriz.')).toBeInTheDocument();
    // 10:30 UTC = 13:30 Europe/Istanbul.
    expect(screen.getByTestId('screen-clock')).toHaveTextContent('13:30');
  });

  it('shows the loading state while the screen data is being fetched', () => {
    // Yanıt gelmeden önce: açık yükleme durumu (plan 0003, I-2 — spec'in listelediği state).
    vi.stubGlobal('fetch', vi.fn(() => new Promise<Response>(() => {})));

    render(<SignageScreenPage />);

    expect(screen.getByRole('status')).toHaveTextContent('Yükleniyor...');
  });

  it('shows the unconfigured state when the counter is not set up', async () => {
    vi.stubGlobal(
      'fetch',
      stubScreenFetch(screenPayload({ counterConfigured: false, daysWithoutAccident: null }))
    );

    render(<SignageScreenPage />);

    expect(await screen.findByText('Sayaç yapılandırılmadı')).toBeInTheDocument();
  });

  it('shows an explicit error state when the screen data cannot be fetched', async () => {
    vi.stubGlobal('fetch', stubScreenFetch({}, 500));

    render(<SignageScreenPage />);

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Ekran bilgileri alınamadı, yeniden deneniyor.'
    );
  });

  it('does not render the weather widget when there is no weather data', async () => {
    vi.stubGlobal('fetch', stubScreenFetch());

    render(<SignageScreenPage />);

    await screen.findByTestId('days-without-accident');
    expect(screen.queryByLabelText('Hava durumu')).not.toBeInTheDocument();
    expect(screen.queryByRole('group', { name: 'Hava durumu' })).not.toBeInTheDocument();
  });

  it('shows the weather widget when the screen payload includes weather', async () => {
    vi.stubGlobal(
      'fetch',
      stubScreenFetch(
        screenPayload({ weather: { description: 'Parçalı bulutlu', temperatureC: 13 } })
      )
    );

    render(<SignageScreenPage />);

    const widget = await screen.findByRole('group', { name: 'Hava durumu' });
    expect(widget).toHaveTextContent('Parçalı bulutlu · 13°C');
  });

  it('does not call an external weather service directly', async () => {
    const fetchMock = vi.fn(async (_input: RequestInfo | URL, _init?: RequestInit) =>
      jsonResponse(
        screenPayload({ weather: { description: 'Açık', temperatureC: 20 } })
      )
    );
    vi.stubGlobal('fetch', fetchMock);

    render(<SignageScreenPage />);

    expect(await screen.findByRole('group', { name: 'Hava durumu' })).toHaveTextContent(
      'Açık · 20°C'
    );
    expect(fetchMock).toHaveBeenCalled();
    for (const [input] of fetchMock.mock.calls) {
      expect(String(input)).toBe('/api/signage/screen');
    }
  });

  it('refreshes weather on the next poll', async () => {
    let weather: { description: string; temperatureC: number } | null = null;
    vi.stubGlobal(
      'fetch',
      vi.fn(async () => jsonResponse(screenPayload({ weather })))
    );

    render(<SignageScreenPage />);
    expect(await screen.findByTestId('days-without-accident')).toHaveTextContent('42');
    expect(screen.queryByRole('group', { name: 'Hava durumu' })).not.toBeInTheDocument();

    weather = { description: 'Yağmurlu', temperatureC: 11 };
    await act(async () => {
      vi.setSystemTime(new Date('2026-12-16T05:00:00Z'));
      await vi.advanceTimersByTimeAsync(60_000);
    });

    expect(screen.getByRole('group', { name: 'Hava durumu' })).toHaveTextContent(
      'Yağmurlu · 11°C'
    );
  });

  it('renders weather in landscape and portrait', async () => {
    for (const portrait of [false, true]) {
      stubMatchMedia(portrait);
      vi.stubGlobal(
        'fetch',
        stubScreenFetch(screenPayload({ weather: { description: 'Açık', temperatureC: 20 } }))
      );

      const view = render(<SignageScreenPage />);
      expect(await screen.findByRole('group', { name: 'Hava durumu' })).toHaveTextContent(
        'Açık · 20°C'
      );
      expect(screen.getByLabelText('Ekran kenar alanı')).toBeInTheDocument();
      expect(screen.getByRole('main')).toHaveAttribute(
        'data-orientation',
        portrait ? 'portrait' : 'landscape'
      );
      view.unmount();
    }
  });

  it('renders a readable layout in landscape and portrait orientations', async () => {
    for (const portrait of [false, true]) {
      stubMatchMedia(portrait);
      vi.stubGlobal('fetch', stubScreenFetch());

      const view = render(<SignageScreenPage />);
      expect(await screen.findByTestId('days-without-accident')).toBeInTheDocument();
      expect(screen.getByLabelText('Ekran kenar alanı')).toBeInTheDocument();
      expect(screen.getByLabelText('Ekran bilgi metni')).toBeInTheDocument();
      expect(screen.getByRole('main')).toHaveAttribute(
        'data-orientation',
        portrait ? 'portrait' : 'landscape'
      );
      view.unmount();
    }
  });

  it('refreshes the counter on a new calendar day via polling', async () => {
    let days = 42;
    vi.stubGlobal(
      'fetch',
      vi.fn(async () => jsonResponse(screenPayload({ daysWithoutAccident: days })))
    );

    render(<SignageScreenPage />);
    expect(await screen.findByTestId('days-without-accident')).toHaveTextContent('42');

    // Yeni takvim günü başlar; sunucu artık bir fazlasını döner, açık ekran polling ile alır.
    days = 43;
    await act(async () => {
      vi.setSystemTime(new Date('2026-12-16T05:00:00Z'));
      await vi.advanceTimersByTimeAsync(60_000);
    });
    expect(screen.getByTestId('days-without-accident')).toHaveTextContent('43');
  });

  it('stops polling when the screen is unmounted', async () => {
    // Unmount sonrası interval temizlenir; ilerleyen zaman artık fetch tetiklemez
    // (plan 0003, I-3 — 7/24 açık ekranda bellek/fetch şişmesi, plan I-6).
    const fetchMock = stubScreenFetch();
    vi.stubGlobal('fetch', fetchMock);

    const view = render(<SignageScreenPage />);
    expect(await screen.findByTestId('days-without-accident')).toHaveTextContent('42');
    view.unmount();

    await act(async () => {
      await vi.advanceTimersByTimeAsync(120_000);
    });
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it('shows active contents in order and rotates after each duration', async () => {
    vi.stubGlobal(
      'fetch',
      stubScreenFetch(
        screenPayload({
          infoText: 'Gizlenen bilgi metni',
          contents: [
            content({ id: 'a', title: 'Birinci', body: 'Birinci gövde', durationSeconds: 5 }),
            content({ id: 'b', title: 'İkinci', body: 'İkinci gövde', durationSeconds: 15 })
          ]
        })
      )
    );

    render(<SignageScreenPage />);

    expect(await screen.findByText('Birinci gövde')).toBeInTheDocument();
    expect(screen.queryByText('Gizlenen bilgi metni')).not.toBeInTheDocument();

    // 5 saniyelik içerik süresi dolmadan değişmez.
    await act(async () => {
      await vi.advanceTimersByTimeAsync(4_000);
    });
    expect(screen.getByText('Birinci gövde')).toBeInTheDocument();

    await act(async () => {
      await vi.advanceTimersByTimeAsync(1_000);
    });
    expect(await screen.findByText('İkinci gövde')).toBeInTheDocument();
    expect(screen.queryByText('Birinci gövde')).not.toBeInTheDocument();

    // 15 saniye sonra son içerikten ilkine dönülür.
    await act(async () => {
      await vi.advanceTimersByTimeAsync(14_000);
    });
    expect(screen.getByText('İkinci gövde')).toBeInTheDocument();

    await act(async () => {
      await vi.advanceTimersByTimeAsync(1_000);
    });
    expect(await screen.findByText('Birinci gövde')).toBeInTheDocument();
  });

  it('keeps long content duration across screen polls', async () => {
    const fetchMock = stubScreenFetch(
      screenPayload({
        contents: [
          content({ id: 'a', title: 'Uzun birinci', body: 'Birinci gövde', durationSeconds: 120 }),
          content({ id: 'b', title: 'Uzun ikinci', body: 'İkinci gövde', durationSeconds: 120 })
        ]
      })
    );
    vi.stubGlobal('fetch', fetchMock);

    render(<SignageScreenPage />);
    expect(await screen.findByText('Birinci gövde')).toBeInTheDocument();

    // 60. saniyedeki poll aynı içerik imzasıyla gelir; döngü başa almaz, sayaç devam eder.
    await act(async () => {
      await vi.advanceTimersByTimeAsync(60_000);
    });
    expect(fetchMock).toHaveBeenCalledTimes(2);
    expect(screen.getByText('Birinci gövde')).toBeInTheDocument();

    await act(async () => {
      await vi.advanceTimersByTimeAsync(59_000);
    });
    expect(screen.getByText('Birinci gövde')).toBeInTheDocument();

    await act(async () => {
      await vi.advanceTimersByTimeAsync(1_000);
    });
    expect(await screen.findByText('İkinci gövde')).toBeInTheDocument();
  });

  it('renders all content types correctly', async () => {
    const cases: { item: Record<string, unknown>; assert: () => Promise<void> | void }[] = [
      {
        item: content({ id: 't', type: 'Text', title: 'Metin başlığı', body: 'Metin gövdesi' }),
        assert: async () => {
          expect(await screen.findByRole('heading', { name: 'Metin başlığı' })).toBeInTheDocument();
          expect(screen.getByText('Metin gövdesi')).toBeInTheDocument();
        }
      },
      {
        item: content({
          id: 'i',
          type: 'Image',
          title: 'Görsel başlık',
          body: null,
          mediaUrl: '/api/signage/contents/i/file'
        }),
        assert: async () => {
          const image = await screen.findByRole('img', { name: 'Görsel başlık' });
          expect(image).toHaveAttribute('src', '/api/signage/contents/i/file');
        }
      },
      {
        item: content({
          id: 'v',
          type: 'Video',
          title: 'Video başlık',
          body: null,
          mediaUrl: '/api/signage/contents/v/file'
        }),
        assert: async () => {
          const video = (await screen.findByLabelText('Video başlık')) as HTMLVideoElement;
          expect(video.tagName).toBe('VIDEO');
          expect(video).toHaveAttribute('src', '/api/signage/contents/v/file');
          expect(video.muted).toBe(true);
          expect(video).toHaveAttribute('autoplay');
          expect(video).toHaveAttribute('playsinline');
        }
      },
      {
        item: content({
          id: 's',
          type: 'Slide',
          title: 'Slayt başlığı',
          body: 'Slayt gövdesi',
          mediaUrl: '/api/signage/contents/s/file'
        }),
        assert: async () => {
          expect(await screen.findByRole('heading', { name: 'Slayt başlığı' })).toBeInTheDocument();
          expect(screen.getByText('Slayt gövdesi')).toBeInTheDocument();
          expect(screen.getByRole('img', { name: 'Slayt başlığı' })).toHaveAttribute(
            'src',
            '/api/signage/contents/s/file'
          );
        }
      },
      {
        item: content({
          id: 'p',
          type: 'Pdf',
          title: 'PDF başlık',
          body: null,
          mediaUrl: '/api/signage/contents/p/file'
        }),
        assert: async () => {
          const frame = await screen.findByTitle('PDF başlık');
          expect(frame.tagName).toBe('IFRAME');
          expect(frame).toHaveAttribute('src', '/api/signage/contents/p/file');
          expect(frame).not.toHaveAttribute('sandbox');
        }
      },
      {
        item: content({
          id: 'w',
          type: 'WebPage',
          title: 'Web başlık',
          body: null,
          url: 'https://example.com/isg',
          mediaUrl: null
        }),
        assert: async () => {
          const frame = await screen.findByTitle('Web başlık');
          expect(frame.tagName).toBe('IFRAME');
          expect(frame).toHaveAttribute('src', 'https://example.com/isg');
          expect(frame).toHaveAttribute('sandbox', '');
          expect(frame).toHaveAttribute('referrerpolicy', 'no-referrer');
        }
      }
    ];

    for (const testCase of cases) {
      vi.stubGlobal('fetch', stubScreenFetch(screenPayload({ contents: [testCase.item] })));
      const view = render(<SignageScreenPage />);
      await testCase.assert();
      view.unmount();
    }
  });

  it('renders web content in a sandboxed iframe', async () => {
    vi.stubGlobal(
      'fetch',
      stubScreenFetch(
        screenPayload({
          contents: [
            content({
              id: 'w1',
              type: 'WebPage',
              title: 'İSG portalı',
              body: null,
              url: 'https://example.com/isg',
              durationSeconds: 10,
              mediaUrl: null
            })
          ]
        })
      )
    );

    render(<SignageScreenPage />);

    const frame = await screen.findByTitle('İSG portalı');
    expect(frame).toHaveAttribute('sandbox', '');
    expect(frame).toHaveAttribute('referrerpolicy', 'no-referrer');
    expect(frame).toHaveAttribute('src', 'https://example.com/isg');
  });

  it('skips image and video content that fails to load', async () => {
    vi.stubGlobal(
      'fetch',
      stubScreenFetch(
        screenPayload({
          contents: [
            content({
              id: 'img',
              type: 'Image',
              title: 'Bozuk görsel',
              body: null,
              mediaUrl: '/api/signage/contents/img/file'
            }),
            content({
              id: 'vid',
              type: 'Video',
              title: 'Bozuk video',
              body: null,
              mediaUrl: '/api/signage/contents/vid/file'
            }),
            content({ id: 'txt', type: 'Text', title: 'Metin', body: 'Sağlam içerik' })
          ]
        })
      )
    );

    render(<SignageScreenPage />);

    const image = await screen.findByRole('img', { name: 'Bozuk görsel' });
    fireEvent.error(image);

    // Görsel atlanır, sıradaki içerik (video) gösterilir.
    const video = (await screen.findByLabelText('Bozuk video')) as HTMLVideoElement;
    expect(screen.queryByRole('img', { name: 'Bozuk görsel' })).not.toBeInTheDocument();

    fireEvent.error(video);

    expect(await screen.findByText('Sağlam içerik')).toBeInTheDocument();
    expect(screen.queryByLabelText('Bozuk video')).not.toBeInTheDocument();
  });

  it('falls back to info text when there is no active content', async () => {
    vi.stubGlobal(
      'fetch',
      stubScreenFetch(screenPayload({ infoText: 'Aktif içerik yok', contents: [] }))
    );

    render(<SignageScreenPage />);

    expect(await screen.findByText('Aktif içerik yok')).toBeInTheDocument();
    expect(screen.queryByRole('img')).not.toBeInTheDocument();
    expect(document.querySelector('iframe')).toBeNull();
  });

  it('tolerates payload without contents', async () => {
    const legacyPayload = screenPayload({ infoText: 'Eski payload bilgi metni' });
    delete legacyPayload.contents;
    vi.stubGlobal('fetch', stubScreenFetch(legacyPayload));

    render(<SignageScreenPage />);

    expect(await screen.findByText('Eski payload bilgi metni')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('clears deleted content on the next poll', async () => {
    let contents = [
      content({ id: 'a', title: 'Kalacak', body: 'Kalacak gövde', durationSeconds: 10 }),
      content({ id: 'b', title: 'Silinecek', body: 'Silinecek gövde', durationSeconds: 10 })
    ];
    vi.stubGlobal(
      'fetch',
      vi.fn(async () => jsonResponse(screenPayload({ contents })))
    );

    render(<SignageScreenPage />);
    expect(await screen.findByText('Kalacak gövde')).toBeInTheDocument();

    await act(async () => {
      await vi.advanceTimersByTimeAsync(10_000);
    });
    expect(await screen.findByText('Silinecek gövde')).toBeInTheDocument();

    // Sunucu silinen içeriği artık dönmez; 60 sn'lik poll döngüden çıkarır.
    contents = contents.filter((item) => item.id === 'a');
    await act(async () => {
      await vi.advanceTimersByTimeAsync(50_000);
    });

    expect(await screen.findByText('Kalacak gövde')).toBeInTheDocument();
    expect(screen.queryByText('Silinecek gövde')).not.toBeInTheDocument();
  });

  it('falls back to info text when every content fails to load and retries on next poll', async () => {
    const fetchMock = stubScreenFetch(
      screenPayload({
        infoText: 'Yedek bilgi metni',
        contents: [
          content({
            id: 'img',
            type: 'Image',
            title: 'Bozuk görsel',
            body: null,
            mediaUrl: '/api/signage/contents/img/file'
          }),
          content({
            id: 'vid',
            type: 'Video',
            title: 'Bozuk video',
            body: null,
            mediaUrl: '/api/signage/contents/vid/file'
          })
        ]
      })
    );
    vi.stubGlobal('fetch', fetchMock);

    render(<SignageScreenPage />);

    fireEvent.error(await screen.findByRole('img', { name: 'Bozuk görsel' }));
    fireEvent.error(await screen.findByLabelText('Bozuk video'));

    expect(await screen.findByText('Yedek bilgi metni')).toBeInTheDocument();
    expect(screen.queryByRole('img', { name: 'Bozuk görsel' })).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Bozuk video')).not.toBeInTheDocument();

    // Sonraki poll başarısız kümeyi sıfırlar ve içerikleri yeniden dener.
    await act(async () => {
      await vi.advanceTimersByTimeAsync(60_000);
    });

    expect(await screen.findByLabelText('Bozuk video')).toBeInTheDocument();
    expect(screen.queryByText('Yedek bilgi metni')).not.toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledTimes(2);
  });
});
