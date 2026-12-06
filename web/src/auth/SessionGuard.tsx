import { useEffect, type ReactNode } from 'react';
import { navigate } from '../router';
import { isActive, session, useSession } from '../session/session';

// setTimeout üst sınırı (~24,8 gün); token ömrü (15 dk) bunun çok altında.
const MAX_TIMEOUT_MS = 2_147_483_647;

/** Oturumu yoksa ya da süresi dolmuşsa giriş ekranına yönlendirir; süre dolunca oturumu düşürür. */
export function SessionGuard({ children }: { children: ReactNode }) {
  const current = useSession();
  const active = isActive(current);

  useEffect(() => {
    if (current === null || !isActive(current)) {
      session.clear();
      navigate('/login', { replace: true });
      return;
    }
    const timer = setTimeout(
      () => {
        if (!isActive(session.get())) session.clear();
      },
      Math.min(current.expiresAt - Date.now(), MAX_TIMEOUT_MS),
    );
    return () => {
      clearTimeout(timer);
    };
  }, [current]);

  return active ? children : null;
}
