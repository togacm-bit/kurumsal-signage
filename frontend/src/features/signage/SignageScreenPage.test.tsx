import { act, render, screen } from '@testing-library/react';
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
});
