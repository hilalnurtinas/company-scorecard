// Oturum (spec 0039, ADR-0014): erişim token'ı yalnız bellekte tutulur — localStorage/sessionStorage'a hiçbir şey
// yazılmaz (docs/security.md). Yenileme token'ı HttpOnly cookie'dedir; JS onu görmez, yalnız `refresh()` ile
// sunucudan yeni erişim token'ı ister. Aynı sekmede eşzamanlı yenilemeler tek istekte birleşir (tek uçuş);
// sekmeler yenilemeyi `navigator.locks` ile sıraya koyar ve yenilenen oturumu ya da çıkışı `BroadcastChannel`
// ile birbirine duyurur (Req 5, Req 7 / G5).
import { useSyncExternalStore } from 'react';

export interface Session {
  accessToken: string;
  /** Unix ms — sunucunun döndürdüğü `expiresAt`. */
  expiresAt: number;
}

/** Oturumun neden bittiği: giriş ekranı bir kez ileti gösterir. */
export type EndReason = 'expired' | 'loggedOut';

export type RefreshResult =
  | { ok: true; session: Session }
  /**
   * `invalid`: sunucu yenilemeyi reddetti (401) · `unavailable`: ağ/sunucu hatası, okunamayan yanıt ·
   * `ended`: yenileme sürerken bu sekmede çıkış yapıldı (sonuç yok sayıldı).
   */
  | { ok: false; reason: 'invalid' | 'unavailable' | 'ended' };

/** Ağ katmanı (`api/client.ts` kaydeder): oturum modülü API'ye kendisi istek atmaz (yasak bağımlılık 8). */
export interface SessionTransport {
  refresh: () => Promise<RefreshResult>;
  logout: () => Promise<void>;
}

/** Açılışta sessiz yenileme: `pending` (denenmedi) → `refreshing` → `done`. */
export type BootState = 'pending' | 'refreshing' | 'done';

/** Yenileme, erişim token'ının süresi dolmadan en geç bu kadar önce yapılır (Req 4b). */
export const REFRESH_MARGIN_MS = 60_000;

export const SESSION_LOCK_NAME = 'sirket-karnesi.session.refresh';
export const SESSION_CHANNEL_NAME = 'sirket-karnesi.session';

type Message = { type: 'session'; session: Session } | { type: 'logout' };

let current: Session | null = null;
let endReason: EndReason | null = null;
let boot: BootState = 'pending';
let inflight: Promise<RefreshResult> | null = null;
let loggingOut = false;
/** Çıkışta ve sıfırlamada artar: önceki kuşaktan dönen yenileme sonucu uygulanmaz. */
let generation = 0;
let transport: SessionTransport | null = null;
const listeners = new Set<() => void>();

function emit(): void {
  for (const listener of listeners) listener();
}

/** Süresi dolmamış oturum mu? Saat `Date.now()`'dan okunur (testlerde sahte saat). */
export function isActive(s: Session | null): s is Session {
  return s !== null && Date.now() < s.expiresAt;
}

function isSession(value: unknown): value is Session {
  return (
    typeof value === 'object' &&
    value !== null &&
    'accessToken' in value &&
    typeof value.accessToken === 'string' &&
    'expiresAt' in value &&
    typeof value.expiresAt === 'number'
  );
}

function isMessage(value: unknown): value is Message {
  if (typeof value !== 'object' || value === null || !('type' in value)) return false;
  if (value.type === 'logout') return true;
  return value.type === 'session' && 'session' in value && isSession(value.session);
}

function apply(next: Session): void {
  current = next;
  endReason = null;
  boot = 'done';
  emit();
}

function endLocally(reason: EndReason): void {
  generation += 1;
  inflight = null;
  current = null;
  endReason = reason;
  boot = 'done';
  emit();
}

function onMessage(event: MessageEvent): void {
  const data: unknown = event.data;
  if (!isMessage(data)) return;
  if (data.type === 'logout') {
    // Başka sekmede çıkış yapıldı (G5): bu sekme de giriş ekranına düşer.
    if (current !== null || boot !== 'done' || endReason !== 'loggedOut') endLocally('loggedOut');
    return;
  }
  // Başka sekmenin yenilediği oturum (Req 5); bu sekme çıkış yaparken gelen oturum uygulanmaz.
  if (loggingOut || !isActive(data.session)) return;
  if (current?.accessToken === data.session.accessToken) return;
  apply(data.session);
}

const channel: BroadcastChannel | null = (() => {
  if (typeof BroadcastChannel === 'undefined') return null;
  const created = new BroadcastChannel(SESSION_CHANNEL_NAME);
  created.addEventListener('message', onMessage);
  // Node (testler) kanalı süreç döngüsüne bağlar; tarayıcıda `unref` yoktur.
  (created as BroadcastChannel & { unref?: () => void }).unref?.();
  return created;
})();

function broadcast(message: Message): void {
  try {
    channel?.postMessage(message);
  } catch {
    // Kanal kapanmış olabilir; diğer sekmeler kendi zamanlayıcısıyla yeniler.
  }
}

/** Sekmeler arası kilit; `navigator.locks` yoksa doğrudan çalışır (sunucunun 30 sn toleransı emniyettir). */
function withLock<T>(task: () => Promise<T>): Promise<T> {
  // jsdom ve eski tarayıcılarda `navigator.locks` yok.
  const locks = (globalThis as { navigator?: { locks?: LockManager } }).navigator?.locks;
  if (locks === undefined) return task();
  return locks.request(SESSION_LOCK_NAME, task) as Promise<T>;
}

/** Bu sekmenin bildiğinden daha yeni ve dolmasına yeterince zaman olan oturum (kilit beklenirken duyuruldu). */
function newerThan(token: string | null): Session | null {
  if (current === null || current.accessToken === token) return null;
  return current.expiresAt - Date.now() > REFRESH_MARGIN_MS ? current : null;
}

export const session = {
  get: (): Session | null => current,
  /** Giriş (ya da davet kabulü) yeni oturum açar. */
  set: (next: Session): void => {
    apply(next);
  },
  /** Oturumu iletisiz düşürür. */
  clear: (): void => {
    if (current === null) return;
    current = null;
    emit();
  },
  /** Oturum sona erdi (401 sonrası yenileme yok, `auth.session_expired`, süre doldu): giriş ekranı söyler. */
  expire: (): void => {
    current = null;
    endReason = 'expired';
    boot = 'done';
    emit();
  },
  /** Bitiş nedeni (okur, sıfırlamaz). */
  endReason: (): EndReason | null => endReason,
  /** Bitiş nedenini sıfırlar (ileti bir kez görünür). */
  clearEndReason: (): void => {
    endReason = null;
  },
  bootState: (): BootState => boot,
  useTransport: (next: SessionTransport): void => {
    transport = next;
  },

  /**
   * Yeni erişim token'ı ister. Sekme içinde tek uçuş; sekmeler arası kilitli: kilit beklenirken başka bir sekme
   * yenileyip duyurduysa istek atılmaz, duyurulan oturum kullanılır. Başarısızlıkta oturuma dokunmaz — kararı
   * çağıran verir (401 → sona erdi; açılış → giriş). `staleToken`: 401 alan isteğin taşıdığı token — oturum o
   * token'dan beri zaten yenilendiyse yeni istek atılmaz.
   */
  refresh: (staleToken?: string): Promise<RefreshResult> => {
    if (inflight !== null) return inflight;
    const knownToken = staleToken ?? current?.accessToken ?? null;
    const already = newerThan(knownToken);
    if (already !== null) return Promise.resolve({ ok: true, session: already });
    const started = generation;
    const run = withLock(async (): Promise<RefreshResult> => {
      if (started !== generation) return { ok: false, reason: 'ended' };
      const shared = newerThan(knownToken);
      if (shared !== null) return { ok: true, session: shared };
      if (transport === null) return { ok: false, reason: 'unavailable' };
      return transport.refresh();
    })
      .catch((): RefreshResult => ({ ok: false, reason: 'unavailable' }))
      .then((result): RefreshResult => {
        if (started !== generation || loggingOut) return { ok: false, reason: 'ended' };
        if (result.ok && current !== result.session) {
          apply(result.session);
          broadcast({ type: 'session', session: result.session });
        }
        return result;
      });
    const tracked: Promise<RefreshResult> = run.finally(() => {
      if (inflight === tracked) inflight = null;
    });
    inflight = tracked;
    return tracked;
  },

  /** Açılışta bellekte oturum yoksa bir kez sessiz yenileme dener (Req 4a). */
  bootstrap: (): Promise<void> => {
    if (boot !== 'pending') return Promise.resolve();
    boot = 'refreshing';
    emit();
    return session.refresh().then(() => {
      if (boot === 'refreshing') {
        boot = 'done';
        emit();
      }
    });
  },

  /**
   * Çıkış (Req 7): sunucuda zinciri iptal eder; sunucuya ulaşılamasa da belleği temizler ve diğer sekmeleri
   * giriş ekranına düşürür (G5).
   */
  logout: async (): Promise<void> => {
    loggingOut = true;
    generation += 1;
    try {
      await transport?.logout();
    } catch {
      // Sunucuya ulaşılamadı: istemci yine de çıkar.
    } finally {
      loggingOut = false;
      endLocally('loggedOut');
      broadcast({ type: 'logout' });
    }
  },

  subscribe: (listener: () => void): (() => void) => {
    listeners.add(listener);
    return () => {
      listeners.delete(listener);
    };
  },

  /** Testler arası temiz durum (`test/setup.ts`). */
  reset: (): void => {
    generation += 1;
    inflight = null;
    loggingOut = false;
    current = null;
    endReason = null;
    boot = 'pending';
    emit();
  },
};

export function useSession(): Session | null {
  return useSyncExternalStore(session.subscribe, session.get);
}

export function useBootState(): BootState {
  return useSyncExternalStore(session.subscribe, session.bootState);
}
