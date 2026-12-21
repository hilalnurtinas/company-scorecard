import { useEffect, useState, type ReactNode } from 'react';
import {
  currentLocation,
  forgetReturnPath,
  LOGIN_PATH,
  navigate,
  rememberReturnPath,
} from '../router';
import { isActive, REFRESH_MARGIN_MS, session, useBootState, useSession } from '../session/session';
import { SessionBootstrap } from './SessionBootstrap';

// setTimeout üst sınırı (~24,8 gün); token ömrü (15 dk) bunun çok altında.
const MAX_TIMEOUT_MS = 2_147_483_647;
/** Sunucuya ulaşılamayan yenileme, token dolana dek bu aralıkla yeniden denenir. */
export const REFRESH_RETRY_MS = 15_000;

function clampDelay(ms: number): number {
  return Math.min(Math.max(ms, 0), MAX_TIMEOUT_MS);
}

/**
 * Korunan ekranlar (spec 0039 Req 4, 7, 8): bellekte oturum yoksa açılışta bir kez sessizce yeniler ("Oturum
 * açılıyor…"); oturum varken süresi dolmadan en geç 1 dk önce yeniler; yenilenemezse ya da oturum biterse giriş
 * ekranına gider. Çıkış dışında giderken adres (yol + sorgu + fragment) girişten sonra dönmek için tutulur.
 */
export function SessionGuard({ children }: { children: ReactNode }) {
  const current = useSession();
  const boot = useBootState();
  const active = isActive(current);
  const opening = current === null && boot !== 'done';
  /** Ulaşılamayan yenilemeden sonra bir sonraki denemenin en erken zamanı (Unix ms). */
  const [retryAfter, setRetryAfter] = useState(0);

  useEffect(() => {
    if (opening) return;
    if (current !== null && !isActive(current)) {
      // Bellekteki token dolmuş (zamanlayıcı geç çalıştı): oturum sona erer, sonraki çizim girişe gider.
      session.expire();
      return;
    }
    if (current === null) {
      if (session.endReason() === 'loggedOut') forgetReturnPath();
      else rememberReturnPath(currentLocation());
      navigate(LOGIN_PATH, { replace: true });
      return;
    }
    let cancelled = false;
    const now = Date.now();
    const refreshTimer = setTimeout(
      () => {
        void session.refresh().then((result) => {
          if (cancelled || result.ok || result.reason === 'ended') return;
          if (result.reason === 'invalid') session.expire();
          else setRetryAfter(Date.now() + REFRESH_RETRY_MS);
        });
      },
      clampDelay(Math.max(current.expiresAt - REFRESH_MARGIN_MS, retryAfter) - now),
    );
    // Yenilenemeyen token dolduğunda oturum sona erer.
    const expiryTimer = setTimeout(
      () => {
        if (session.get() === current) session.expire();
      },
      clampDelay(current.expiresAt - now),
    );
    return () => {
      cancelled = true;
      clearTimeout(refreshTimer);
      clearTimeout(expiryTimer);
    };
  }, [current, opening, retryAfter]);

  if (opening) return <SessionBootstrap />;
  return active ? children : null;
}
