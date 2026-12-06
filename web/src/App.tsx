import { useEffect } from 'react';
import { LoginPage } from './auth/LoginPage';
import { SessionGuard } from './auth/SessionGuard';
import { navigate, usePathname } from './router';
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

export function App() {
  const pathname = usePathname();
  const known = pathname === '/' || pathname === '/login';

  useEffect(() => {
    if (!known) navigate('/', { replace: true });
  }, [known]);

  if (pathname === '/login') return <LoginPage />;
  if (!known) return null;
  return (
    <SessionGuard>
      <ScorecardRoute />
    </SessionGuard>
  );
}
