import { render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';

vi.mock('./features/audit', () => ({
  AuditLogPage: () => <h1>Denetim Kayıtları</h1>
}));

vi.mock('./features/consent', () => ({
  ConsentPage: () => <h1>Açık Rıza</h1>,
  ConsentRecordsPage: () => <h1>Rıza Kayıtları</h1>
}));

vi.mock('./features/home/RoleHomePage', () => ({
  RoleHomePage: () => <h1>Rol Ana Sayfası</h1>
}));

vi.mock('./features/quiz', () => ({
  QuizLiveAdminPage: () => <h1>Canlı Sınav</h1>,
  QuizLiveParticipantPage: () => <h1>Canlı Sınav Katılımı</h1>,
  QuizQuestionBankPage: () => <h1>Soru Bankası</h1>,
  QuizReportDetailPage: () => <h1>Sınav Raporu</h1>,
  QuizReportsPage: () => <h1>Sınav Raporları</h1>
}));

vi.mock('./features/signage', () => ({
  SafetyCounterAdminPage: () => <h1>Kazasız Gün Sayacı Yönetimi</h1>,
  SignageAlertAdminPage: () => <h1>Anlık uyarı</h1>,
  SignageContentAdminPage: () => <h1>Signage içerikleri</h1>,
  SignageScreenPage: () => <h1>Signage Ekranı</h1>,
  WeatherSettingsPage: () => <h1>Hava durumu ayarları</h1>
}));

vi.mock('./features/training', () => ({
  TrainingAdminPage: () => <h1>Canlı Eğitim</h1>,
  TrainingParticipantPage: () => <h1>Canlı Eğitim Katılımı</h1>,
  TrainingReportDetailPage: () => <h1>Eğitim Raporu</h1>,
  TrainingReportsPage: () => <h1>Eğitim Raporları</h1>
}));

vi.mock('./features/users/UserManagementPage', () => ({
  UserManagementPage: () => <h1>Kullanıcı yönetimi</h1>
}));

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

const users = {
  Admin: {
    id: '1',
    username: 'admin',
    displayName: 'Sistem Yöneticisi',
    role: 'Admin',
    mustChangePassword: false
  },
  SafetySpecialist: {
    id: '2',
    username: 'isg',
    displayName: 'İSG Sorumlusu',
    role: 'SafetySpecialist',
    mustChangePassword: false
  },
  Participant: {
    id: '3',
    username: 'katilimci',
    displayName: 'Katılımcı',
    role: 'Participant',
    mustChangePassword: false
  },
  Viewer: {
    id: '4',
    username: 'ekran',
    displayName: 'Ekran',
    role: 'Viewer',
    mustChangePassword: false
  }
} as const;

type RoleName = keyof typeof users;

function stubAuthenticated(role: RoleName) {
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL) => {
      if (String(input).endsWith('/api/auth/me')) return jsonResponse(users[role]);
      return jsonResponse({});
    })
  );
}

async function renderAt(path: string) {
  window.history.replaceState({}, '', path);
  return render(<App />);
}

describe('App route guard wiring', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
    window.history.replaceState({}, '', '/');
    window.localStorage.removeItem('ks.hadSession');
  });

  it('enforces the staff/admin/participant role matrix on the real App route tree', async () => {
    const routes: Array<{
      path: string;
      title: string;
      allowed: RoleName[];
      denied: RoleName[];
    }> = [
      {
        path: '/safety-counter',
        title: 'Kazasız Gün Sayacı Yönetimi',
        allowed: ['Admin', 'SafetySpecialist'],
        denied: ['Participant', 'Viewer']
      },
      {
        path: '/signage/content',
        title: 'Signage içerikleri',
        allowed: ['Admin', 'SafetySpecialist'],
        denied: ['Participant', 'Viewer']
      },
      {
        path: '/signage/alert',
        title: 'Anlık uyarı',
        allowed: ['Admin', 'SafetySpecialist'],
        denied: ['Participant', 'Viewer']
      },
      {
        path: '/signage/weather',
        title: 'Hava durumu ayarları',
        allowed: ['Admin', 'SafetySpecialist'],
        denied: ['Participant', 'Viewer']
      },
      {
        path: '/training',
        title: 'Canlı Eğitim',
        allowed: ['Admin', 'SafetySpecialist'],
        denied: ['Participant', 'Viewer']
      },
      {
        path: '/training/reports',
        title: 'Eğitim Raporları',
        allowed: ['Admin', 'SafetySpecialist'],
        denied: ['Participant', 'Viewer']
      },
      {
        path: '/training/reports/session-1',
        title: 'Eğitim Raporu',
        allowed: ['Admin', 'SafetySpecialist'],
        denied: ['Participant', 'Viewer']
      },
      {
        path: '/quiz/questions',
        title: 'Soru Bankası',
        allowed: ['Admin', 'SafetySpecialist'],
        denied: ['Participant', 'Viewer']
      },
      {
        path: '/quiz/live',
        title: 'Canlı Sınav',
        allowed: ['Admin', 'SafetySpecialist'],
        denied: ['Participant', 'Viewer']
      },
      {
        path: '/quiz/reports',
        title: 'Sınav Raporları',
        allowed: ['Admin', 'SafetySpecialist'],
        denied: ['Participant', 'Viewer']
      },
      {
        path: '/quiz/reports/session-1',
        title: 'Sınav Raporu',
        allowed: ['Admin', 'SafetySpecialist'],
        denied: ['Participant', 'Viewer']
      },
      {
        path: '/admin/users',
        title: 'Kullanıcı yönetimi',
        allowed: ['Admin'],
        denied: ['SafetySpecialist', 'Participant', 'Viewer']
      },
      {
        path: '/admin/audit',
        title: 'Denetim Kayıtları',
        allowed: ['Admin'],
        denied: ['SafetySpecialist', 'Participant', 'Viewer']
      },
      {
        path: '/admin/consent',
        title: 'Rıza Kayıtları',
        allowed: ['Admin'],
        denied: ['SafetySpecialist', 'Participant', 'Viewer']
      },
      {
        path: '/consent',
        title: 'Açık Rıza',
        allowed: ['Admin', 'SafetySpecialist', 'Participant'],
        denied: ['Viewer']
      },
      {
        path: '/training/join',
        title: 'Canlı Eğitim Katılımı',
        allowed: ['Participant'],
        denied: ['Admin', 'SafetySpecialist', 'Viewer']
      },
      {
        path: '/quiz/live/join',
        title: 'Canlı Sınav Katılımı',
        allowed: ['Participant'],
        denied: ['Admin', 'SafetySpecialist', 'Viewer']
      },
      {
        path: '/screen',
        title: 'Signage Ekranı',
        allowed: ['Admin', 'SafetySpecialist', 'Participant', 'Viewer'],
        denied: []
      },
      {
        path: '/',
        title: 'Rol Ana Sayfası',
        allowed: ['Admin', 'SafetySpecialist', 'Participant', 'Viewer'],
        denied: []
      },
      {
        path: '/yok-boyle-rota',
        title: 'Rol Ana Sayfası',
        allowed: ['Admin', 'SafetySpecialist', 'Participant', 'Viewer'],
        denied: []
      }
    ];

    for (const route of routes) {
      for (const role of route.allowed) {
        stubAuthenticated(role);
        const view = await renderAt(route.path);
        expect(await screen.findByRole('heading', { name: route.title })).toBeInTheDocument();
        expect(
          screen.queryByRole('heading', { name: 'Yetkiniz yok' })
        ).not.toBeInTheDocument();
        view.unmount();
      }

      for (const role of route.denied) {
        stubAuthenticated(role);
        const view = await renderAt(route.path);
        expect(await screen.findByRole('heading', { name: 'Yetkiniz yok' })).toBeInTheDocument();
        expect(screen.queryByRole('heading', { name: route.title })).not.toBeInTheDocument();
        view.unmount();
      }
    }
  });

  it('keeps guarded routes closed for anonymous users on the real App', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => jsonResponse({}, 401)));

    for (const path of ['/admin/audit', '/change-password', '/screen', '/']) {
      const view = await renderAt(path);
      expect(await screen.findByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument();
      expect(screen.queryByRole('heading', { name: 'Denetim Kayıtları' })).not.toBeInTheDocument();
      expect(screen.queryByRole('heading', { name: 'Signage Ekranı' })).not.toBeInTheDocument();
      expect(screen.queryByRole('heading', { name: 'Rol Ana Sayfası' })).not.toBeInTheDocument();
      view.unmount();
    }
  });

  it('shows the Turkish session-expired page on the real App root route', async () => {
    window.localStorage.setItem('ks.hadSession', '1');
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).endsWith('/api/auth/me')) return jsonResponse({ title: '' }, 401);
        return jsonResponse({});
      })
    );

    const view = await renderAt('/');

    expect(
      await screen.findByRole('heading', { name: 'Oturumunuz sona erdi' })
    ).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Rol Ana Sayfası' })).not.toBeInTheDocument();
    view.unmount();
  });
});
