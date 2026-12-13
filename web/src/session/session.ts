// Oturum yalnız bellekte tutulur: docs/security.md — localStorage'a token yazılmaz.
// Sayfa yenilenince oturum düşer ve kullanıcı giriş ekranına döner (yenileme token'ı kapsam dışı).
import { useSyncExternalStore } from 'react';

export interface Session {
  accessToken: string;
  /** Unix ms — sunucunun döndürdüğü `expiresAt`. */
  expiresAt: number;
}

let current: Session | null = null;
/** Oturum sunucu tarafından sona erdirildi mi (spec 0024 Req 8: rol değişti ya da erişim kapandı). */
let endedByServer = false;
const listeners = new Set<() => void>();

function emit(): void {
  for (const listener of listeners) listener();
}

export const session = {
  get: (): Session | null => current,
  set: (next: Session): void => {
    endedByServer = false;
    current = next;
    emit();
  },
  clear: (): void => {
    if (current === null) return;
    current = null;
    emit();
  },
  /** Sunucu oturumu sona erdirdi (401 `auth.session_expired`): giriş ekranı bir kez ileti gösterir. */
  expire: (): void => {
    endedByServer = true;
    session.clear();
  },
  /** Bitiş nedenini okur ve sıfırlar (ileti bir kez görünür). */
  takeExpired: (): boolean => {
    const value = endedByServer;
    endedByServer = false;
    return value;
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
