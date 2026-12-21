import { useEffect } from 'react';
import { LoginPage } from './auth/LoginPage';
import { SessionGuard } from './auth/SessionGuard';
import { CustomersPage } from './customers/CustomersPage';
import { ExpensesPage } from './expenses/ExpensesPage';
import { InvitationPage } from './invitations/InvitationPage';
import { UnsubscribePage } from './notifications/UnsubscribePage';
import { SharedQuotePage } from './shared-quote/SharedQuotePage';
import { QuotesPage } from './quotes/QuotesPage';
import { RevenuePlanPage } from './revenue/RevenuePlanPage';
import {
  matchRoute,
  navigate,
  settingsPathFor,
  usePathname,
  WEEKLY_SUMMARY_PATH,
  type CustomerPanelRoute,
  type ExpensePanelRoute,
  type QuotePanelRoute,
  type TargetPanelRoute,
} from './router';
import { ScorecardPage } from './scorecard/ScorecardPage';
import { UsersPage } from './settings/UsersPage';
import { WeeklySummarySettings } from './settings/WeeklySummarySettings';
import { useCurrentOrganization } from './scorecard/useCurrentOrganization';
import { useScorecard, type ScorecardState } from './scorecard/useScorecard';
import { AppShell } from './shell/AppShell';
import { TargetsPage } from './targets/TargetsPage';

function ScorecardRoute() {
  // Üst çubuk kurum bilgisinden, karne içeriği karne yanıtından; karne kısmi gösterilmez
  // (spec 0016 Req 12): biri yüklenirken iskelet, biri yüklenemezse hata.
  const current = useCurrentOrganization();
  const scorecard = useScorecard();
  const state: ScorecardState =
    current.status === 'error' || scorecard.status === 'error'
      ? { status: 'error' }
      : current.status === 'loading' || scorecard.status === 'loading'
        ? { status: 'loading' }
        : scorecard;
  const { retry: retryOrganization } = current;
  const { retry: retryScorecard } = scorecard;
  const retry = () => {
    if (current.status === 'error') retryOrganization();
    if (scorecard.status === 'error') retryScorecard();
  };
  return (
    <AppShell
      organization={current.status === 'ready' ? current.organization : undefined}
      loading={current.status === 'loading'}
    >
      <ScorecardPage state={state} onRetry={retry} />
    </AppShell>
  );
}

function CustomersRoute({ panel }: { panel: CustomerPanelRoute }) {
  const current = useCurrentOrganization();
  return (
    <AppShell
      organization={current.status === 'ready' ? current.organization : undefined}
      loading={current.status === 'loading'}
    >
      <CustomersPage
        role={current.status === 'ready' ? current.organization.role : undefined}
        panel={panel}
      />
    </AppShell>
  );
}

function QuotesRoute({
  panel,
  customerId,
}: {
  panel: QuotePanelRoute;
  customerId: string | undefined;
}) {
  const current = useCurrentOrganization();
  return (
    <AppShell
      organization={current.status === 'ready' ? current.organization : undefined}
      loading={current.status === 'loading'}
    >
      {/* Süzgeç değişince arama ve sayfa sıfırlanır (başlık toplamı süzgece aittir). */}
      <QuotesPage
        key={customerId ?? 'all'}
        role={current.status === 'ready' ? current.organization.role : undefined}
        userName={current.status === 'ready' ? current.organization.userName : undefined}
        panel={panel}
        customerId={customerId}
      />
    </AppShell>
  );
}

function RevenueRoute({ lineId }: { lineId: string | undefined }) {
  const current = useCurrentOrganization();
  return (
    <AppShell
      organization={current.status === 'ready' ? current.organization : undefined}
      loading={current.status === 'loading'}
    >
      {/* Panel açılıp kapanınca sayfa yeniden kurulmaz: süzgeç, arama ve sayfa korunur. */}
      <RevenuePlanPage
        role={current.status === 'ready' ? current.organization.role : undefined}
        lineId={lineId}
      />
    </AppShell>
  );
}

function TargetsRoute({ year, panel }: { year: number | undefined; panel: TargetPanelRoute }) {
  const current = useCurrentOrganization();
  return (
    <AppShell
      organization={current.status === 'ready' ? current.organization : undefined}
      loading={current.status === 'loading'}
    >
      {/* Yıl ya da panel değişince sayfa yeniden kurulmaz: tablo ve satır odağı korunur. */}
      <TargetsPage
        role={current.status === 'ready' ? current.organization.role : undefined}
        year={year}
        panel={panel}
      />
    </AppShell>
  );
}

function ExpensesRoute({
  period,
  panel,
}: {
  period: string | undefined;
  panel: ExpensePanelRoute;
}) {
  const current = useCurrentOrganization();
  return (
    <AppShell
      organization={current.status === 'ready' ? current.organization : undefined}
      loading={current.status === 'loading'}
    >
      {/* Ay ya da panel değişince sayfa yeniden kurulmaz: liste ve satır odağı korunur. */}
      <ExpensesPage
        role={current.status === 'ready' ? current.organization.role : undefined}
        period={period}
        panel={panel}
      />
    </AppShell>
  );
}

function UsersRoute() {
  const current = useCurrentOrganization();
  return (
    <AppShell
      organization={current.status === 'ready' ? current.organization : undefined}
      loading={current.status === 'loading'}
    >
      <UsersPage role={current.status === 'ready' ? current.organization.role : undefined} />
    </AppShell>
  );
}

function WeeklySummaryRoute() {
  const current = useCurrentOrganization();
  return (
    <AppShell
      organization={current.status === 'ready' ? current.organization : undefined}
      loading={current.status === 'loading'}
    >
      <WeeklySummarySettings
        role={current.status === 'ready' ? current.organization.role : undefined}
      />
    </AppShell>
  );
}

/**
 * `/ayarlar` (spec 0038 Req 10): Sahip Kullanıcılar'a, diğer roller E-posta özeti'ne (geçmişe yazılmaz). Kurum
 * okunamazsa dört role açık olan E-posta özeti açılır; Kullanıcılar'ın yetkisi yine sunucudadır.
 */
function SettingsRedirectRoute() {
  const current = useCurrentOrganization();
  const target =
    current.status === 'ready'
      ? settingsPathFor(current.organization.role)
      : current.status === 'error'
        ? WEEKLY_SUMMARY_PATH
        : undefined;
  useEffect(() => {
    if (target !== undefined) navigate(target, { replace: true });
  }, [target]);
  return (
    <AppShell organization={undefined} loading={current.status === 'loading'}>
      {null}
    </AppShell>
  );
}

export function App() {
  const route = matchRoute(usePathname());
  // Bilinmeyen adres Karne'ye, `/teklif-hatti` Teklifler sekmesine gider (geçmişe yazılmaz).
  const redirectTo =
    route.name === 'unknown' ? '/' : route.name === 'redirect' ? route.to : undefined;

  useEffect(() => {
    if (redirectTo !== undefined) navigate(redirectTo, { replace: true });
  }, [redirectTo]);

  if (route.name === 'login') return <LoginPage />;
  if (route.name === 'invitation') return <InvitationPage />;
  if (route.name === 'sharedQuote') return <SharedQuotePage />;
  if (route.name === 'unsubscribe') return <UnsubscribePage />;
  if (route.name === 'unknown' || route.name === 'redirect') return null;
  return (
    <SessionGuard>
      {route.name === 'scorecard' && <ScorecardRoute />}
      {route.name === 'quotes' && <QuotesRoute panel={route.panel} customerId={route.customerId} />}
      {route.name === 'customers' && <CustomersRoute panel={route.panel} />}
      {route.name === 'revenue' && <RevenueRoute lineId={route.lineId} />}
      {route.name === 'targets' && <TargetsRoute year={route.year} panel={route.panel} />}
      {route.name === 'expenses' && <ExpensesRoute period={route.period} panel={route.panel} />}
      {route.name === 'settings' && <SettingsRedirectRoute />}
      {route.name === 'users' && <UsersRoute />}
      {route.name === 'weeklySummary' && <WeeklySummaryRoute />}
    </SessionGuard>
  );
}
