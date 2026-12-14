import { render, screen } from '@testing-library/react';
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

    expect(await screen.findByText('Sistem Hazır')).toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent(
      'Kurumsal Dijital Signage ve İSG Eğitim Uygulaması'
    );
  });

  it('renders Turkish error message when backend returns 503', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      new Response(
        JSON.stringify({ title: 'Sistem geçici olarak kullanılamıyor', status: 503 }),
        { status: 503, headers: { 'Content-Type': 'application/problem+json' } }
      )
    );

    render(<HealthStatusPage />);

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Sistem geçici olarak kullanılamıyor'
    );
  });

  it('renders Turkish error message on network failure', async () => {
    vi.spyOn(globalThis, 'fetch').mockRejectedValue(new TypeError('Failed to fetch'));

    render(<HealthStatusPage />);

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Sunucuya bağlanılamıyor'
    );
  });
});
