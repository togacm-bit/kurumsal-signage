import { fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AuthProvider } from '../auth';
import { RoleHomePage } from './RoleHomePage';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

describe('RoleHomePage', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('shows the signed-in role, health indicator and the admin link', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url.endsWith('/api/auth/me')) {
          return jsonResponse({
            id: '1',
            username: 'admin',
            displayName: 'Sistem Yöneticisi',
            role: 'Admin',
            mustChangePassword: false
          });
        }
        return jsonResponse({ status: 'healthy', timestampUtc: '2026-12-14T10:00:00Z' });
      })
    );

    render(
      <MemoryRouter>
        <AuthProvider>
          <RoleHomePage />
        </AuthProvider>
      </MemoryRouter>
    );

    expect(await screen.findByText(/Hoş geldiniz/)).toBeInTheDocument();
    expect(screen.getByText(/\(Yönetici\)/, { selector: 'p' })).toBeInTheDocument();
    expect(await screen.findByText('Sistem Hazır', { selector: 'strong' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Kullanıcı yönetimi' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Signage içerikleri' })).toHaveAttribute(
      'href',
      '/signage/content'
    );
    expect(screen.getByRole('link', { name: 'Anlık uyarı' })).toHaveAttribute(
      'href',
      '/signage/alert'
    );
    expect(screen.getByRole('link', { name: 'Canlı Eğitim' })).toHaveAttribute('href', '/training');
    expect(screen.getByRole('link', { name: 'Soru Bankası' })).toHaveAttribute(
      'href',
      '/quiz/questions'
    );
    expect(screen.getByRole('link', { name: 'Canlı Sınav' })).toHaveAttribute('href', '/quiz/live');
    expect(screen.getByRole('link', { name: 'Sınav Raporları' })).toHaveAttribute(
      'href',
      '/quiz/reports'
    );
    expect(screen.getByRole('link', { name: 'Eğitim Raporları' })).toHaveAttribute(
      'href',
      '/training/reports'
    );
    expect(screen.getByRole('link', { name: 'Kazasız gün sayacı' })).toHaveAttribute(
      'href',
      '/safety-counter'
    );
    expect(screen.getByRole('heading', { level: 2, name: 'Signage' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Çıkış yap' })).not.toBeInTheDocument();
  });

  it('shows the signage content link to the safety specialist without the user management link', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url.endsWith('/api/auth/me')) {
          return jsonResponse({
            id: '3',
            username: 'isg',
            displayName: 'İSG Sorumlusu',
            role: 'SafetySpecialist',
            mustChangePassword: false
          });
        }
        return jsonResponse({ status: 'healthy', timestampUtc: '2026-12-14T10:00:00Z' });
      })
    );

    render(
      <MemoryRouter>
        <AuthProvider>
          <RoleHomePage />
        </AuthProvider>
      </MemoryRouter>
    );

    expect(await screen.findByText(/Hoş geldiniz/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Signage içerikleri' })).toHaveAttribute(
      'href',
      '/signage/content'
    );
    expect(screen.getByRole('link', { name: 'Anlık uyarı' })).toHaveAttribute(
      'href',
      '/signage/alert'
    );
    expect(screen.getByRole('link', { name: 'Canlı Eğitim' })).toHaveAttribute('href', '/training');
    expect(screen.getByRole('link', { name: 'Soru Bankası' })).toHaveAttribute(
      'href',
      '/quiz/questions'
    );
    expect(screen.getByRole('link', { name: 'Canlı Sınav' })).toHaveAttribute('href', '/quiz/live');
    expect(screen.getByRole('link', { name: 'Sınav Raporları' })).toHaveAttribute(
      'href',
      '/quiz/reports'
    );
    expect(screen.getByRole('link', { name: 'Eğitim Raporları' })).toHaveAttribute(
      'href',
      '/training/reports'
    );
    expect(screen.queryByRole('link', { name: 'Kullanıcı yönetimi' })).not.toBeInTheDocument();
  });

  it('shows the live training join link to the participant only', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url.endsWith('/api/auth/me')) {
          return jsonResponse({
            id: '4',
            username: 'katilimci',
            displayName: 'Katılımcı Kullanıcı',
            role: 'Participant',
            mustChangePassword: false
          });
        }
        return jsonResponse({ status: 'healthy', timestampUtc: '2026-12-14T10:00:00Z' });
      })
    );

    render(
      <MemoryRouter>
        <AuthProvider>
          <RoleHomePage />
        </AuthProvider>
      </MemoryRouter>
    );

    expect(await screen.findByText(/Hoş geldiniz/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Canlı Eğitim' })).toHaveAttribute(
      'href',
      '/training/join'
    );
    expect(screen.getByRole('link', { name: 'Canlı Sınava Katıl' })).toHaveAttribute(
      'href',
      '/quiz/live/join'
    );
    expect(screen.queryByRole('link', { name: 'Kullanıcı yönetimi' })).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Signage içerikleri' })).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Soru Bankası' })).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Canlı Sınav' })).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Sınav Raporları' })).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Eğitim Raporları' })).not.toBeInTheDocument();
  });

  it('shows weather settings link to managers only', async () => {
    const roles = [
      { role: 'Admin', username: 'admin', displayName: 'Sistem Yöneticisi', visible: true },
      { role: 'SafetySpecialist', username: 'isg', displayName: 'İSG Sorumlusu', visible: true },
      { role: 'Viewer', username: 'viewer', displayName: 'Ekran', visible: false },
      { role: 'Participant', username: 'katilimci', displayName: 'Katılımcı', visible: false }
    ];

    for (const entry of roles) {
      vi.stubGlobal(
        'fetch',
        vi.fn(async (input: RequestInfo | URL) => {
          if (String(input).endsWith('/api/auth/me')) {
            return jsonResponse({
              id: '1',
              username: entry.username,
              displayName: entry.displayName,
              role: entry.role,
              mustChangePassword: false
            });
          }
          return jsonResponse({ status: 'healthy', timestampUtc: '2026-12-14T10:00:00Z' });
        })
      );

      const view = render(
        <MemoryRouter>
          <AuthProvider>
            <RoleHomePage />
          </AuthProvider>
        </MemoryRouter>
      );

      expect(await screen.findByText(/Hoş geldiniz/)).toBeInTheDocument();
      if (entry.visible) {
        expect(screen.getByRole('link', { name: 'Hava durumu ayarları' })).toHaveAttribute(
          'href',
          '/signage/weather'
        );
      } else {
        expect(
          screen.queryByRole('link', { name: 'Hava durumu ayarları' })
        ).not.toBeInTheDocument();
      }
      view.unmount();
    }
  });

  it('shows audit log link to admin only', async () => {
    const roles = [
      { role: 'Admin', username: 'admin', displayName: 'Sistem Yöneticisi', visible: true },
      { role: 'SafetySpecialist', username: 'isg', displayName: 'İSG Sorumlusu', visible: false },
      { role: 'Viewer', username: 'viewer', displayName: 'Ekran', visible: false },
      { role: 'Participant', username: 'katilimci', displayName: 'Katılımcı', visible: false }
    ];

    for (const entry of roles) {
      vi.stubGlobal(
        'fetch',
        vi.fn(async (input: RequestInfo | URL) => {
          if (String(input).endsWith('/api/auth/me')) {
            return jsonResponse({
              id: '1',
              username: entry.username,
              displayName: entry.displayName,
              role: entry.role,
              mustChangePassword: false
            });
          }
          return jsonResponse({ status: 'healthy', timestampUtc: '2026-12-14T10:00:00Z' });
        })
      );

      const view = render(
        <MemoryRouter>
          <AuthProvider>
            <RoleHomePage />
          </AuthProvider>
        </MemoryRouter>
      );

      expect(await screen.findByText(/Hoş geldiniz/)).toBeInTheDocument();
      if (entry.visible) {
        expect(screen.getByRole('link', { name: 'Denetim Kayıtları' })).toHaveAttribute(
          'href',
          '/admin/audit'
        );
      } else {
        expect(screen.queryByRole('link', { name: 'Denetim Kayıtları' })).not.toBeInTheDocument();
      }
      view.unmount();
    }
  });

  it('shows consent links to personnel and records link to admin only', async () => {
    const roles = [
      {
        role: 'Admin',
        username: 'admin',
        displayName: 'Sistem Yöneticisi',
        consentVisible: true,
        recordsVisible: true
      },
      {
        role: 'SafetySpecialist',
        username: 'isg',
        displayName: 'İSG Sorumlusu',
        consentVisible: true,
        recordsVisible: false
      },
      {
        role: 'Participant',
        username: 'katilimci',
        displayName: 'Katılımcı',
        consentVisible: true,
        recordsVisible: false
      },
      {
        role: 'Viewer',
        username: 'viewer',
        displayName: 'Ekran',
        consentVisible: false,
        recordsVisible: false
      }
    ];

    for (const entry of roles) {
      vi.stubGlobal(
        'fetch',
        vi.fn(async (input: RequestInfo | URL) => {
          if (String(input).endsWith('/api/auth/me')) {
            return jsonResponse({
              id: '1',
              username: entry.username,
              displayName: entry.displayName,
              role: entry.role,
              mustChangePassword: false
            });
          }
          return jsonResponse({ status: 'healthy', timestampUtc: '2026-12-14T10:00:00Z' });
        })
      );

      const view = render(
        <MemoryRouter>
          <AuthProvider>
            <RoleHomePage />
          </AuthProvider>
        </MemoryRouter>
      );

      expect(await screen.findByText(/Hoş geldiniz/)).toBeInTheDocument();
      if (entry.consentVisible) {
        expect(screen.getByRole('link', { name: 'Açık Rıza' })).toHaveAttribute('href', '/consent');
      } else {
        expect(screen.queryByRole('link', { name: 'Açık Rıza' })).not.toBeInTheDocument();
      }
      if (entry.recordsVisible) {
        expect(screen.getByRole('link', { name: 'Rıza Kayıtları' })).toHaveAttribute(
          'href',
          '/admin/consent'
        );
      } else {
        expect(screen.queryByRole('link', { name: 'Rıza Kayıtları' })).not.toBeInTheDocument();
      }
      view.unmount();
    }
  });

  it('keeps logout on the home page for roles outside the shell (Participant and Viewer)', async () => {
    for (const role of ['Participant', 'Viewer'] as const) {
      vi.stubGlobal(
        'fetch',
        vi.fn(async (input: RequestInfo | URL) => {
          const url = String(input);
          if (url.endsWith('/api/auth/me')) {
            return jsonResponse({
              id: role === 'Participant' ? '4' : '2',
              username: role === 'Participant' ? 'katilimci' : 'viewer',
              displayName: role === 'Participant' ? 'Katılımcı Kullanıcı' : 'Ekran',
              role,
              mustChangePassword: false
            });
          }
          if (url.endsWith('/api/auth/antiforgery')) {
            return jsonResponse({ token: 'token' });
          }
          return jsonResponse({});
        })
      );

      const view = render(
        <MemoryRouter initialEntries={['/']}>
          <AuthProvider>
            <Routes>
              <Route path="/" element={<RoleHomePage />} />
              <Route path="/login" element={<div>Giriş sayfası</div>} />
            </Routes>
          </AuthProvider>
        </MemoryRouter>
      );

      expect(await screen.findByText(/Hoş geldiniz/)).toBeInTheDocument();
      if (role === 'Viewer') {
        expect(screen.queryByRole('heading', { name: 'Ana sayfa' })).not.toBeInTheDocument();
      } else {
        expect(screen.getByRole('heading', { name: 'Ana sayfa' })).toBeInTheDocument();
      }
      fireEvent.click(screen.getByRole('button', { name: 'Çıkış yap' }));
      expect(await screen.findByText('Giriş sayfası')).toBeInTheDocument();
      view.unmount();
    }
  });
});
