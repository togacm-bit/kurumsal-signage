import { fireEvent, render, screen, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { Role } from '../api/client';
import { AppShell } from './AppShell';

function stubMatchMedia(matches: boolean) {
  const listeners = new Set<() => void>();
  const media = {
    matches,
    media: '(min-width: 1024px)',
    onchange: null,
    addEventListener: (_event: string, callback: () => void) => listeners.add(callback),
    removeEventListener: (_event: string, callback: () => void) => listeners.delete(callback),
    addListener: (callback: () => void) => listeners.add(callback),
    removeListener: (callback: () => void) => listeners.delete(callback),
    dispatchEvent: () => false
  };
  vi.stubGlobal(
    'matchMedia',
    vi.fn(() => media)
  );
  return media;
}

function renderShell(
  role: Role = 'Admin',
  path = '/',
  onLogout: () => void = vi.fn()
) {
  return render(
    <MemoryRouter initialEntries={[path]}>
      <AppShell
        role={role}
        displayName="Sistem Yöneticisi"
        roleLabel={role === 'Admin' ? 'Yönetici' : 'İSG Sorumlusu'}
        onLogout={onLogout}
      >
        <main>
          <h1>Sayfa içeriği</h1>
        </main>
      </AppShell>
    </MemoryRouter>
  );
}

describe('AppShell', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('renders grouped navigation with role-filtered admin links and active route', () => {
    renderShell('Admin', '/signage/content');

    const nav = screen.getByRole('navigation', { name: 'Ana menü' });
    for (const heading of ['Signage', 'İSG', 'Eğitim ve Sınav', 'Yönetim']) {
      expect(within(nav).getByText(heading)).toBeInTheDocument();
    }
    for (const name of [
      'Ana sayfa',
      'Signage içerikleri',
      'Anlık uyarı',
      'Hava durumu ayarları',
      'Kazasız gün sayacı',
      'Açık Rıza',
      'Canlı Eğitim',
      'Eğitim Raporları',
      'Soru Bankası',
      'Canlı Sınav',
      'Sınav Raporları',
      'Kullanıcı yönetimi',
      'Denetim Kayıtları',
      'Rıza Kayıtları'
    ]) {
      expect(within(nav).getByRole('link', { name })).toBeInTheDocument();
    }
    expect(within(nav).getByRole('link', { name: 'Kazasız gün sayacı' })).toHaveAttribute(
      'href',
      '/safety-counter'
    );
    expect(within(nav).getByRole('link', { name: 'Signage içerikleri' })).toHaveAttribute(
      'aria-current',
      'page'
    );
    expect(within(nav).getByRole('link', { name: 'Ana sayfa' })).not.toHaveAttribute(
      'aria-current'
    );
  });

  it('marks the parent report link active on detail routes and home only on /', () => {
    const view = renderShell('Admin', '/training/reports/session-1');
    const nav = screen.getByRole('navigation', { name: 'Ana menü' });
    expect(within(nav).getByRole('link', { name: 'Eğitim Raporları' })).toHaveAttribute(
      'aria-current',
      'page'
    );
    expect(within(nav).getByRole('link', { name: 'Canlı Eğitim' })).not.toHaveAttribute(
      'aria-current'
    );
    view.unmount();

    renderShell('Admin', '/');
    const homeNav = screen.getByRole('navigation', { name: 'Ana menü' });
    expect(within(homeNav).getByRole('link', { name: 'Ana sayfa' })).toHaveAttribute(
      'aria-current',
      'page'
    );
    expect(within(homeNav).getByRole('link', { name: 'Signage içerikleri' })).not.toHaveAttribute(
      'aria-current'
    );
  });

  it('hides admin-only navigation from SafetySpecialist', () => {
    renderShell('SafetySpecialist', '/signage/content');
    const nav = screen.getByRole('navigation', { name: 'Ana menü' });

    expect(within(nav).queryByText('Yönetim')).not.toBeInTheDocument();
    expect(within(nav).queryByRole('link', { name: 'Kullanıcı yönetimi' })).not.toBeInTheDocument();
    expect(within(nav).queryByRole('link', { name: 'Denetim Kayıtları' })).not.toBeInTheDocument();
    expect(within(nav).queryByRole('link', { name: 'Rıza Kayıtları' })).not.toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Signage içerikleri' })).toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Açık Rıza' })).toBeInTheDocument();
  });

  it('shows user name, role label and invokes logout', () => {
    const onLogout = vi.fn();
    renderShell('Admin', '/', onLogout);

    expect(screen.getByText('Sistem Yöneticisi')).toBeInTheDocument();
    expect(screen.getByText('Yönetici')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Çıkış yap' }));
    expect(onLogout).toHaveBeenCalledTimes(1);
  });

  it('has a skip link that focuses main content and keeps a single main landmark', () => {
    const view = renderShell('Admin', '/');
    const shell = view.container.querySelector('.ks-shell')!;
    const firstFocusable = shell.querySelector('a, button')!;
    expect(firstFocusable).toHaveTextContent('İçeriğe geç');
    expect(firstFocusable).toHaveAttribute('href', '#main-content');

    fireEvent.click(firstFocusable);
    expect(document.activeElement).toBe(document.getElementById('main-content'));
    expect(screen.getAllByRole('main')).toHaveLength(1);
    expect(screen.getByRole('navigation', { name: 'Ana menü' })).toBeInTheDocument();
  });

  it('collapses navigation into an accessible mobile menu below 1024 px', () => {
    const media = stubMatchMedia(false);
    renderShell('Admin', '/');

    const menuButton = screen.getByRole('button', { name: 'Menü' });
    const navElement = document.getElementById('app-navigation');
    expect(menuButton).toHaveAttribute('aria-expanded', 'false');
    expect(menuButton).toHaveAttribute('aria-controls', 'app-navigation');
    expect(navElement).toHaveAttribute('hidden');
    expect(screen.queryByRole('navigation', { name: 'Ana menü' })).not.toBeInTheDocument();

    fireEvent.click(menuButton);
    expect(menuButton).toHaveAttribute('aria-expanded', 'true');
    const nav = screen.getByRole('navigation', { name: 'Ana menü' });
    expect(nav).toHaveAttribute('id', 'app-navigation');
    expect(nav).not.toHaveAttribute('hidden');

    fireEvent.keyDown(document, { key: 'Escape' });
    expect(menuButton).toHaveAttribute('aria-expanded', 'false');
    expect(menuButton).toHaveFocus();
    expect(document.getElementById('app-navigation')).toHaveAttribute('hidden');
    expect(screen.queryByRole('navigation', { name: 'Ana menü' })).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Menü' }));
    fireEvent.click(screen.getByRole('link', { name: 'Signage içerikleri' }));
    expect(menuButton).toHaveAttribute('aria-expanded', 'false');
    expect(menuButton).toHaveFocus();
    expect(document.getElementById('app-navigation')).toHaveAttribute('hidden');
    expect(screen.queryByRole('navigation', { name: 'Ana menü' })).not.toBeInTheDocument();

    media.matches = true;
    media.dispatchEvent();
  });

  it('keeps navigation persistent on desktop without a menu button', () => {
    stubMatchMedia(true);
    renderShell('Admin', '/signage/content');

    expect(screen.queryByRole('button', { name: 'Menü' })).not.toBeInTheDocument();
    expect(screen.getByRole('navigation', { name: 'Ana menü' })).toBeInTheDocument();
  });

  it('does not render the shell for Participant', () => {
    renderShell('Participant', '/');

    expect(screen.queryByRole('navigation')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Çıkış yap' })).not.toBeInTheDocument();
    expect(screen.getByRole('main')).toHaveTextContent('Sayfa içeriği');
  });
});
