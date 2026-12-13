import type { ReactNode } from 'react';
import type { CurrentOrganization, Role } from '../api/client';
import {
  EXPENSES_PATH,
  navigate,
  PIPELINE_PATH,
  QUOTES_PATH,
  REVENUE_PATH,
  SETTINGS_PATH,
  TARGETS_PATH,
  USERS_PATH,
  usePathname,
} from '../router';

export const ROLE_LABELS: Record<Role, string> = {
  owner: 'Sahip',
  sales: 'Satış',
  finance: 'Finans',
  viewer: 'Görüntüleyici',
};

// Karne, Teklif Hattı (teklifler spec 0006, müşteriler spec 0005), İş ve Gelir Planı (spec 0012) ve
// Hedefler (spec 0015) ve Giderler (spec 0019) çalışır; Ayarlar yalnız Sahip'te etkin (spec 0024 Req 1), diğer
// rollerde görünür ama pasif.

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
  return (
    <div className="sk-shell">
      <nav className="sk-nav" aria-label="Ana menü">
        <div className="sk-nav-brand">
          ŞİRKET <b>KARNESİ</b>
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
          Hedefler
        </a>
        {organization?.role === 'owner' ? (
          <a
            href={USERS_PATH}
            aria-current={settingsActive ? 'page' : undefined}
            onClick={(event) => {
              event.preventDefault();
              navigate(USERS_PATH);
            }}
          >
            Ayarlar
          </a>
        ) : (
          <a aria-disabled="true">Ayarlar</a>
        )}
      </nav>
      <div className="app-main">
        <header className="sk-topbar" aria-busy={loading}>
          {organization !== undefined ? (
            <>
              <span>{organization.organizationName}</span>
              <span className="sk-user">
                {organization.userName} ({ROLE_LABELS[organization.role]}){' '}
                <span className="sk-avatar" aria-hidden="true">
                  {initials(organization.userName)}
                </span>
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
