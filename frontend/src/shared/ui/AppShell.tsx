import { useEffect, useRef, useState, type MouseEvent, type ReactNode } from 'react';
import { Link, useLocation } from 'react-router-dom';
import type { Role } from '../api/client';
import { texts } from '../texts';
import { Button } from './Button';

export interface NavItem {
  to: string;
  label: string;
  adminOnly?: boolean;
  /** Rota ağacının alt sayfalarını (ör. rapor detayı) bu bağlantı altında etkin sayar. */
  prefix?: boolean;
}

export interface NavGroup {
  title?: string;
  items: NavItem[];
}

export function isShellRole(role: Role): boolean {
  return role === 'Admin' || role === 'SafetySpecialist';
}

export function staffNavigation(role: Role): NavGroup[] {
  const groups: NavGroup[] = [
    {
      items: [{ to: '/', label: texts.homeLink }]
    },
    {
      title: texts.navGroupSignage,
      items: [
        { to: '/signage/content', label: texts.signageContentLink },
        { to: '/signage/alert', label: texts.alertLink },
        { to: '/signage/weather', label: texts.weatherSettingsLink }
      ]
    },
    {
      title: texts.navGroupSafety,
      items: [
        { to: '/safety-counter', label: texts.safetyCounterLink },
        { to: '/consent', label: texts.consentLink }
      ]
    },
    {
      title: texts.navGroupEducation,
      items: [
        { to: '/training', label: texts.trainingLink },
        { to: '/training/reports', label: texts.trainingReportsLink, prefix: true },
        { to: '/quiz/questions', label: texts.quizLink },
        { to: '/quiz/live', label: texts.quizLiveLink },
        { to: '/quiz/reports', label: texts.quizReportsLink, prefix: true }
      ]
    },
    {
      title: texts.navGroupAdmin,
      items: [
        { to: '/admin/users', label: texts.usersTitle, adminOnly: true },
        { to: '/admin/audit', label: texts.auditLogsLink, adminOnly: true },
        { to: '/admin/consent', label: texts.consentRecordsLink, adminOnly: true }
      ]
    }
  ];

  return groups
    .map((group) => ({
      ...group,
      items: group.items.filter((item) => !item.adminOnly || role === 'Admin')
    }))
    .filter((group) => group.items.length > 0);
}

function isActive(pathname: string, item: NavItem): boolean {
  if (item.prefix) {
    return pathname === item.to || pathname.startsWith(`${item.to}/`);
  }

  return pathname === item.to;
}

function useIsDesktop(): boolean {
  const query = '(min-width: 1024px)';
  const [desktop, setDesktop] = useState(() =>
    typeof window !== 'undefined' && typeof window.matchMedia === 'function'
      ? window.matchMedia(query).matches
      : true
  );

  useEffect(() => {
    if (typeof window === 'undefined' || typeof window.matchMedia !== 'function') {
      return;
    }

    const media = window.matchMedia(query);
    const handleChange = () => setDesktop(media.matches);
    handleChange();
    media.addEventListener?.('change', handleChange);
    return () => media.removeEventListener?.('change', handleChange);
  }, []);

  return desktop;
}

interface ShellFrameProps {
  role: Role;
  displayName: string;
  roleLabel: string;
  onLogout: () => void | Promise<void>;
  children: ReactNode;
}

function ShellFrame({ role, displayName, roleLabel, onLogout, children }: ShellFrameProps) {
  const location = useLocation();
  const isDesktop = useIsDesktop();
  const [menuOpen, setMenuOpen] = useState(false);
  const menuButtonRef = useRef<HTMLButtonElement>(null);

  function closeMenu(returnFocus: boolean) {
    setMenuOpen(false);
    if (returnFocus) {
      menuButtonRef.current?.focus();
    }
  }

  useEffect(() => {
    setMenuOpen(false);
  }, [location.pathname]);

  useEffect(() => {
    if (!menuOpen) {
      return;
    }

    const handleKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        closeMenu(true);
      }
    };

    document.addEventListener('keydown', handleKeyDown);
    return () => document.removeEventListener('keydown', handleKeyDown);
  }, [menuOpen]);

  const showNav = isDesktop || menuOpen;
  const groups = staffNavigation(role);

  function handleSkip(event: MouseEvent<HTMLAnchorElement>) {
    event.preventDefault();
    document.getElementById('main-content')?.focus();
  }

  return (
    <div className="ks-shell">
      <a className="ks-skip-link" href="#main-content" onClick={handleSkip}>
        {texts.skipToContent}
      </a>
      <header className="ks-shell__header">
        <Link className="ks-shell__brand" to="/">
          {texts.appTitle}
        </Link>
        {!isDesktop && (
          <button
            ref={menuButtonRef}
            type="button"
            className="ks-shell__menu-button"
            aria-expanded={menuOpen}
            aria-controls="app-navigation"
            onClick={() => setMenuOpen((open) => !open)}
          >
            {menuOpen ? texts.menuButtonCloseLabel : texts.menuButtonLabel}
          </button>
        )}
        <div className="ks-shell__user">
          <span className="ks-shell__user-name">{displayName}</span>
          <span className="ks-shell__user-role">{roleLabel}</span>
          <Button variant="secondary" onClick={() => void onLogout()}>
            {texts.logoutButton}
          </Button>
        </div>
      </header>
      <div className="ks-shell__body">
        <nav
          id="app-navigation"
          className="ks-shell__nav"
          aria-label={texts.mainMenuLabel}
          hidden={!showNav}
        >
            {groups.map((group) => (
              <div className="ks-shell__nav-group" key={group.title ?? 'home'}>
                {group.title && <p className="ks-shell__nav-group-title">{group.title}</p>}
                <ul className="ks-shell__nav-list">
                  {group.items.map((item) => (
                    <li key={item.to}>
                      <Link
                        className="ks-shell__nav-link"
                        to={item.to}
                        aria-current={isActive(location.pathname, item) ? 'page' : undefined}
                        onClick={() => closeMenu(true)}
                      >
                        {item.label}
                      </Link>
                    </li>
                  ))}
                </ul>
              </div>
            ))}
        </nav>
        <div className="ks-shell__content" id="main-content" tabIndex={-1}>
          {children}
        </div>
      </div>
    </div>
  );
}

export function AppShell(props: ShellFrameProps) {
  if (!isShellRole(props.role)) {
    return <>{props.children}</>;
  }

  return <ShellFrame {...props} />;
}
