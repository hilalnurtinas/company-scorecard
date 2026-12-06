// Oturum yalnız bellekte tutulur: docs/security.md — localStorage'a token yazılmaz.
// Sayfa yenilenince oturum düşer ve kullanıcı giriş ekranına döner (yenileme token'ı kapsam dışı).
import { useSyncExternalStore } from 'react';

export interface Session {
  accessToken: string;
  /** Unix ms — sunucunun döndürdüğü `expiresAt`. */
  expiresAt: number;
}

let current: Session | null = null;
const listeners = new Set<() => void>();

function emit(): void {
  for (const listener of listeners) listener();
}

export const session = {
  get: (): Session | null => current,
  set: (next: Session): void => {
    current = next;
    emit();
  },
  clear: (): void => {
    if (current === null) return;
    current = null;
    emit();
  },
  subscribe: (listener: () => void): (() => void) => {
    listeners.add(listener);
    return () => {
      listeners.delete(listener);
    };
  },
};

/** Süresi dolmamış oturum mu? Saat `Date.now()`'dan okunur (testlerde sahte saat). */
export function isActive(s: Session | null): s is Session {
  return s !== null && Date.now() < s.expiresAt;
}

export function useSession(): Session | null {
  return useSyncExternalStore(session.subscribe, session.get);
}
