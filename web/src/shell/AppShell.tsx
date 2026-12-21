import { useState, type ReactNode } from 'react';
import type { CurrentOrganization, Role } from '../api/client';
import {
  EXPENSES_PATH,
  navigate,
  PIPELINE_PATH,
  QUOTES_PATH,
  REVENUE_PATH,
  SETTINGS_PATH,
  settingsPathFor,
  TARGETS_PATH,
  usePathname,
} from '../router';
import { session } from '../session/session';
import { useTheme } from './theme';

function ThemeToggle() {
  const [theme, toggle] = useTheme();
  const label = theme === 'dark' ? 'Gündüz temasına geç' : 'Gece temasına geç';
  return (
    <button
      type="button"
      className="theme-toggle"
      onClick={toggle}
      aria-label={label}
      title={label}
    >
      {theme === 'dark' ? (
        <svg viewBox="0 0 24 24" width="16" height="16" aria-hidden="true">
          <circle cx="12" cy="12" r="4.5" fill="none" stroke="currentColor" strokeWidth="2" />
          <path
            d="M12 2v2.5M12 19.5V22M2 12h2.5M19.5 12H22M4.9 4.9l1.8 1.8M17.3 17.3l1.8 1.8M4.9 19.1l1.8-1.8M17.3 6.7l1.8-1.8"
            stroke="currentColor"
            strokeWidth="2"
            strokeLinecap="round"
          />
        </svg>
      ) : (
        <svg viewBox="0 0 24 24" width="16" height="16" aria-hidden="true">
          <path
            d="M20 14.5A8 8 0 0 1 9.5 4a8 8 0 1 0 10.5 10.5z"
            fill="none"
            stroke="currentColor"
            strokeWidth="2"
            strokeLinejoin="round"
          />
        </svg>
      )}
    </button>
  );
}

export const ROLE_LABELS: Record<Role, string> = {
  owner: 'Sahip',
  sales: 'Satış',
  finance: 'Finans',
  viewer: 'Görüntüleyici',
};

// Karne, Teklif Hattı (teklifler spec 0006, müşteriler spec 0005), İş ve Gelir Planı (spec 0012) ve
// Hedefler (spec 0015) ve Giderler (spec 0019) çalışır; Ayarlar dört rolde etkin (spec 0038 Req 10, spec 0024 Req 1'in
// yerine geçer): Sahip Kullanıcılar'a, diğer roller E-posta özeti'ne gider.

/** Ad soyaddan baş harfler (gösterim metni — Türkçe büyük harf). */
export function initials(name: string): string {
  const words = name.trim().split(/\s+/).filter(Boolean);
  const first = words[0];
  const last = words.length > 1 ? words[words.length - 1] : undefined;
  return [first, last]
    .map((word) => (word === undefined ? '' : (Array.from(word)[0] ?? '')))
    .join('')
    .toLocaleUpperCase('tr-TR');
}

// Spec 0026: menü ikonları (dekoratif, aria-hidden; bağlantının erişilebilir adı metindir). 24×24, çizgi.
const ICON_PATHS = {
  scorecard: 'M4 19V9m6 10V5m6 14v-7m4 7H3',
  pipeline: 'M4 5h16l-6 7v6l-4 2v-8L4 5z',
  revenue: 'M3 17l5-5 4 4 8-8m0 0h-5m5 0v5',
  expenses: 'M4 7h16v12H4zM4 7l2-3h12l2 3M9 12h6',
  targets:
    'M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18zm0-5a4 4 0 1 0 0-8 4 4 0 0 0 0 8zm0-3.5a.5.5 0 1 0 0-1 .5.5 0 0 0 0 1z',
  settings:
    'M12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6zm7.4-3a7.4 7.4 0 0 0-.1-1.3l2-1.6-2-3.4-2.4 1a7.6 7.6 0 0 0-2.2-1.3L14.4 3h-4l-.4 2.4a7.6 7.6 0 0 0-2.2 1.3l-2.4-1-2 3.4 2 1.6a7.4 7.4 0 0 0 0 2.6l-2 1.6 2 3.4 2.4-1a7.6 7.6 0 0 0 2.2 1.3l.4 2.4h4l.4-2.4a7.6 7.6 0 0 0 2.2-1.3l2.4 1 2-3.4-2-1.6c.1-.4.1-.9.1-1.3z',
} as const;

function NavIcon({ name }: { name: keyof typeof ICON_PATHS }) {
  return (
    <svg
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth="1.8"
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden="true"
      focusable="false"
    >
      <path d={ICON_PATHS[name]} />
    </svg>
  );
}

/** Marka işareti (spec 0026): yükselen çubuklar — karne. Dekoratif. */
export function BrandMark() {
  return (
    <span className="sk-nav-mark" aria-hidden="true">
      <svg
        viewBox="0 0 24 24"
        fill="none"
        stroke="currentColor"
        strokeWidth="2.4"
        strokeLinecap="round"
      >
        <path d="M6 18v-5M12 18V8M18 18V5" />
      </svg>
    </span>
  );
}

interface AppShellProps {
  /** Kurum ve kullanıcı; yüklenirken ya da hata varken yok. */
  organization: CurrentOrganization | undefined;
  loading: boolean;
  children: ReactNode;
}

export function AppShell({ organization, loading, children }: AppShellProps) {
  const pathname = usePathname();
  const pipelineActive = pathname === PIPELINE_PATH || pathname.startsWith(`${PIPELINE_PATH}/`);
  const revenueActive = pathname === REVENUE_PATH || pathname.startsWith(`${REVENUE_PATH}/`);
  const targetsActive = pathname === TARGETS_PATH || pathname.startsWith(`${TARGETS_PATH}/`);
  const expensesActive = pathname === EXPENSES_PATH || pathname.startsWith(`${EXPENSES_PATH}/`);
  const settingsActive = pathname === SETTINGS_PATH || pathname.startsWith(`${SETTINGS_PATH}/`);
  const settingsHref =
    organization !== undefined ? settingsPathFor(organization.role) : SETTINGS_PATH;
  const [leaving, setLeaving] = useState(false);
  return (
    <div className="sk-shell">
      <nav className="sk-nav" aria-label="Ana menü">
        <div className="sk-nav-brand">
          <BrandMark />
          <span>
            ŞİRKET <b>KARNESİ</b>
          </span>
        </div>
        <a
          href="/"
          aria-current={pathname === '/' ? 'page' : undefined}
          onClick={(event) => {
            // Tam sayfa yüklemesi bellekteki oturumu düşürür; yönlendirici içinde kal.
            event.preventDefault();
            navigate('/');
          }}
        >
          <NavIcon name="scorecard" />
          Karne
        </a>
        <a
          href={QUOTES_PATH}
          aria-current={pipelineActive ? 'page' : undefined}
          onClick={(event) => {
            event.preventDefault();
            navigate(QUOTES_PATH);
          }}
        >
          <NavIcon name="pipeline" />
          Teklif Hattı
        </a>
        <a
          href={REVENUE_PATH}
          aria-current={revenueActive ? 'page' : undefined}
          onClick={(event) => {
            event.preventDefault();
            navigate(REVENUE_PATH);
          }}
        >
          <NavIcon name="revenue" />
          İş ve Gelir Planı
        </a>
        {/* Spec 0019 Req 1: "Giderler" artık pasif değildir; tüm rollere açıktır. */}
        <a
          href={EXPENSES_PATH}
          aria-current={expensesActive ? 'page' : undefined}
          onClick={(event) => {
            event.preventDefault();
            navigate(EXPENSES_PATH);
          }}
        >
          <NavIcon name="expenses" />
          Giderler
        </a>
        {/* Spec 0015 Req 1: "Hedefler" artık "yakında" değildir; tüm rollere açıktır. */}
        <a
          href={TARGETS_PATH}
          aria-current={targetsActive ? 'page' : undefined}
          onClick={(event) => {
            event.preventDefault();
            navigate(TARGETS_PATH);
          }}
        >
          <NavIcon name="targets" />
          Hedefler
        </a>
        {/* Spec 0038 Req 10: "Ayarlar" dört role açıktır; rol bilinmeden `/ayarlar` role göre yönlendirir. */}
        <a
          href={settingsHref}
          aria-current={settingsActive ? 'page' : undefined}
          onClick={(event) => {
            event.preventDefault();
            navigate(settingsHref);
          }}
        >
          <NavIcon name="settings" />
          Ayarlar
        </a>
      </nav>
      <div className="app-main">
        <header className="sk-topbar" aria-busy={loading}>
          {organization !== undefined ? (
            <>
              <span>{organization.organizationName}</span>
              <span className="sk-user">
                <ThemeToggle />
                {organization.userName} ({ROLE_LABELS[organization.role]}){' '}
                <span className="sk-avatar" aria-hidden="true">
                  {initials(organization.userName)}
                </span>
                <button
                  type="button"
                  className="logout-button"
                  disabled={leaving}
                  onClick={() => {
                    // Spec 0039 Req 7: sunucuda zinciri iptal eder; ulaşılamasa da bellek temizlenir.
                    setLeaving(true);
                    void session.logout();
                  }}
                >
                  Çıkış
                </button>
              </span>
            </>
          ) : (
            <>
              <span className={loading ? 'sk-skeleton topbar-skeleton-org' : undefined} />
              <span className={loading ? 'sk-skeleton topbar-skeleton-user' : undefined} />
            </>
          )}
        </header>
        {children}
      </div>
    </div>
  );
}
