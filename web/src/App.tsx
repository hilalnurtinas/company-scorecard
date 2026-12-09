import { useEffect } from 'react';
import { LoginPage } from './auth/LoginPage';
import { SessionGuard } from './auth/SessionGuard';
import { CustomersPage } from './customers/CustomersPage';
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

export function App() {
  const route = matchRoute(usePathname());
  const known = route.name !== 'unknown';

  useEffect(() => {
    if (!known) navigate('/', { replace: true });
  }, [known]);

  if (route.name === 'login') return <LoginPage />;
  if (route.name === 'unknown') return null;
  return (
    <SessionGuard>
      {route.name === 'scorecard' ? <ScorecardRoute /> : <CustomersRoute panel={route.panel} />}
    </SessionGuard>
  );
}
