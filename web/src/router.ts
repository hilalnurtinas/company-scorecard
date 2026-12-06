// Küçük uygulama içi yönlendirici: history.pushState + popstate.
// Rotalar: `/login`, `/` (Karne), `/teklif-hatti/musteriler` (+ `/yeni`, `/<müşteri kimliği>`).
import { useSyncExternalStore } from 'react';

const NAVIGATE_EVENT = 'app:navigate';

export const CUSTOMERS_PATH = '/teklif-hatti/musteriler';
export const NEW_CUSTOMER_PATH = `${CUSTOMERS_PATH}/yeni`;

export function customerPath(id: string): string {
  return `${CUSTOMERS_PATH}/${id}`;
}

/** Müşteriler sayfasında sağ panelde ne açık: yok, yeni kart, mevcut kart. */
export type CustomerPanelRoute = { kind: 'none' } | { kind: 'new' } | { kind: 'card'; id: string };

export type Route =
  | { name: 'login' }
  | { name: 'scorecard' }
  | { name: 'customers'; panel: CustomerPanelRoute }
  | { name: 'unknown' };

const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

export function matchRoute(pathname: string): Route {
  if (pathname === '/login') return { name: 'login' };
  if (pathname === '/') return { name: 'scorecard' };
  if (pathname === CUSTOMERS_PATH) return { name: 'customers', panel: { kind: 'none' } };
  if (pathname === NEW_CUSTOMER_PATH) return { name: 'customers', panel: { kind: 'new' } };
  if (pathname.startsWith(`${CUSTOMERS_PATH}/`)) {
    const id = pathname.slice(CUSTOMERS_PATH.length + 1);
    if (UUID.test(id)) return { name: 'customers', panel: { kind: 'card', id } };
  }
  return { name: 'unknown' };
}

export function navigate(to: string, options: { replace?: boolean } = {}): void {
  if (window.location.pathname === to) return;
  if (options.replace === true) window.history.replaceState(null, '', to);
  else window.history.pushState(null, '', to);
  window.dispatchEvent(new Event(NAVIGATE_EVENT));
}

function subscribe(onChange: () => void): () => void {
  window.addEventListener('popstate', onChange);
  window.addEventListener(NAVIGATE_EVENT, onChange);
  return () => {
    window.removeEventListener('popstate', onChange);
    window.removeEventListener(NAVIGATE_EVENT, onChange);
  };
}

export function usePathname(): string {
  return useSyncExternalStore(subscribe, () => window.location.pathname);
}
