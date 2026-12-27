import { waitFor, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { HealthStatusPage } from './HealthStatusPage';

describe('HealthStatusPage', () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('renders loading state initially', () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(
      () => new Promise<Response>(() => {})
    );

    render(<HealthStatusPage />);

    expect(screen.getByRole('status')).toHaveTextContent(/yükleniyor/i);
  });

  it('renders Sistem Hazir when backend is healthy', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      new Response(
        JSON.stringify({ status: 'healthy', timestampUtc: '2026-12-14T08:30:00Z' }),
        { status: 200, headers: { 'Content-Type': 'application/json' } }
      )
    );

    render(<HealthStatusPage />);

    expect(await screen.findByText('Sistem Hazır', { selector: 'strong' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent(
      'Kurumsal Dijital Signage ve İSG Eğitim Uygulaması'
    );
  });

  it('renders the last check time in Europe/Istanbul local time', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      new Response(
        JSON.stringify({ status: 'healthy', timestampUtc: '2026-12-14T08:30:00Z' }),
        { status: 200, headers: { 'Content-Type': 'application/json' } }
      )
    );

    render(<HealthStatusPage />);

    expect(await screen.findByText('Son kontrol: 14.12.2026 11:30')).toBeInTheDocument();
    expect(screen.queryByText(/UTC/)).not.toBeInTheDocument();
    expect(screen.queryByText(/2026-12-14T08:30:00Z/)).not.toBeInTheDocument();
  });

  it('hides the last check line for a missing, empty, invalid or null timestamp', async () => {
    const fetchSpy = vi.spyOn(globalThis, 'fetch');
    const payloads: Record<string, unknown>[] = [
      { status: 'healthy' },
      { status: 'healthy', timestampUtc: '' },
      { status: 'healthy', timestampUtc: '   ' },
      { status: 'healthy', timestampUtc: 'not-a-date' },
      { status: 'healthy', timestampUtc: null }
    ];

    for (const payload of payloads) {
      fetchSpy.mockResolvedValue(
        new Response(JSON.stringify(payload), {
          status: 200,
          headers: { 'Content-Type': 'application/json' }
        })
      );

      const { unmount } = render(<HealthStatusPage />);

      expect(await screen.findByText('Sistem Hazır', { selector: 'strong' })).toBeInTheDocument();
      expect(screen.queryByText(/Son kontrol/)).not.toBeInTheDocument();
      unmount();
    }
  });

  it('renders Turkish error message when backend returns 503', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      new Response(
        JSON.stringify({ title: 'Sistem geçici olarak kullanılamıyor', status: 503 }),
        { status: 503, headers: { 'Content-Type': 'application/problem+json' } }
      )
    );

    render(<HealthStatusPage />);

    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent(
      'Sistem geçici olarak kullanılamıyor'
    ));
  });

  it('renders Turkish error message on network failure', async () => {
    vi.spyOn(globalThis, 'fetch').mockRejectedValue(new TypeError('Failed to fetch'));

    render(<HealthStatusPage />);

    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent(
      'Sunucuya bağlanılamıyor'
    ));
  });
});
