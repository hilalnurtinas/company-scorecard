import { useEffect } from 'react';
import { LoginPage } from './auth/LoginPage';
import { SessionGuard } from './auth/SessionGuard';
import { CustomersPage } from './customers/CustomersPage';
import { PipelineTabs } from './pipeline/PipelineTabs';
import { matchRoute, navigate, usePathname, type CustomerPanelRoute } from './router';
import { ScorecardPage } from './scorecard/ScorecardPage';
import { useCurrentOrganization } from './scorecard/useCurrentOrganization';
import { AppShell } from './shell/AppShell';

function ScorecardRoute() {
  const current = useCurrentOrganization();
  return (
    <AppShell
      organization={current.status === 'ready' ? current.organization : undefined}
      loading={current.status === 'loading'}
    >
      <ScorecardPage status={current.status} onRetry={current.retry} />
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

function QuotesRoute() {
  const current = useCurrentOrganization();
  return (
    <AppShell
      organization={current.status === 'ready' ? current.organization : undefined}
      loading={current.status === 'loading'}
    >
      <main className="ct">
        <PipelineTabs active="quotes" />
      </main>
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
  if (route.name === 'unknown' || route.name === 'redirect') return null;
  return (
    <SessionGuard>
      {route.name === 'scorecard' && <ScorecardRoute />}
      {route.name === 'quotes' && <QuotesRoute />}
      {route.name === 'customers' && <CustomersRoute panel={route.panel} />}
    </SessionGuard>
  );
}
