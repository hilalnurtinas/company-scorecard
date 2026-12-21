import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import {
  FakeBroadcastChannel,
  installTabEnvironment,
  openTab,
  type FakeLockManager,
} from '../test/tabs';
import type { RefreshResult, Session, SessionTransport } from './session';

const NOW = Date.parse('2026-12-06T06:00:00Z');
const MINUTE = 60_000;
const OLD: Session = { accessToken: 'jwt-eski', expiresAt: NOW + 30_000 };
const NEW: Session = { accessToken: 'jwt-yeni', expiresAt: NOW + 15 * MINUTE };

/** Elle çözülen yenileme/çıkış ağı. */
function fakeTransport() {
  const refreshes: ((result: RefreshResult) => void)[] = [];
  const transport = {
    refresh: vi.fn(
      () =>
        new Promise<RefreshResult>((resolve) => {
          refreshes.push(resolve);
        }),
    ),
    logout: vi.fn(() => Promise.resolve()),
  } satisfies SessionTransport;
  return {
    transport,
    resolveRefresh: (index: number, result: RefreshResult) => {
      refreshes[index]?.(result);
    },
  };
}

/** Kanal iletileri ve kilit sırası ayrı görevlerde akar. */
async function flush(): Promise<void> {
  for (let turn = 0; turn < 5; turn += 1) {
    await new Promise((resolve) => setTimeout(resolve, 0));
  }
}

describe('session', () => {
  let locks: FakeLockManager;

  beforeEach(() => {
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(NOW);
    locks = installTabEnvironment();
  });

  afterEach(() => {
    FakeBroadcastChannel.reset();
  });

  it('giriş, yenileme ve çıkış sırasında iken localStorage ve sessionStorage hiç kullanılmaz', async () => {
    const storage = (['getItem', 'setItem', 'removeItem', 'clear', 'key'] as const).map((name) =>
      vi.spyOn(Storage.prototype, name),
    );
    const tab = await openTab();
    const net = fakeTransport();
    tab.session.useTransport(net.transport);

    tab.session.set(OLD);
    const refreshing = tab.session.refresh();
    await flush();
    net.resolveRefresh(0, { ok: true, session: NEW });
    await refreshing;
    await tab.session.logout();

    for (const spy of storage) expect(spy).not.toHaveBeenCalled();
    expect(localStorage.length).toBe(0);
    expect(sessionStorage.length).toBe(0);
  });

  it('aynı sekmede eşzamanlı yenilemeler olduğunda iken tek istek atılır, hepsi aynı oturumu alır', async () => {
    const tab = await openTab();
    const net = fakeTransport();
    tab.session.useTransport(net.transport);
    tab.session.set(OLD);

    const results = [tab.session.refresh(), tab.session.refresh(), tab.session.refresh()];
    await flush();
    net.resolveRefresh(0, { ok: true, session: NEW });

    for (const result of await Promise.all(results)) {
      expect(result).toEqual({ ok: true, session: NEW });
    }
    expect(net.transport.refresh).toHaveBeenCalledTimes(1);
    expect(tab.session.get()).toEqual(NEW);
  });

  it('401 alan istek eski token taşıyorsa ve oturum zaten yenilendiyse iken yeni istek atılmaz', async () => {
    const tab = await openTab();
    const net = fakeTransport();
    tab.session.useTransport(net.transport);
    tab.session.set(NEW);

    expect(await tab.session.refresh(OLD.accessToken)).toEqual({ ok: true, session: NEW });
    expect(net.transport.refresh).not.toHaveBeenCalled();
  });

  it('iki sekme aynı anda yenilediğinde iken kilit yenilemeleri sıraya koyar: ikinci istek birincisi bitince gider', async () => {
    const tabA = await openTab();
    const tabB = await openTab();
    const netA = fakeTransport();
    const netB = fakeTransport();
    tabA.session.useTransport(netA.transport);
    tabB.session.useTransport(netB.transport);
    tabA.session.set(OLD);
    tabB.session.set(OLD);

    const a = tabA.session.refresh();
    const b = tabB.session.refresh();
    await flush();

    expect(locks.requested).toEqual([tabA.SESSION_LOCK_NAME, tabA.SESSION_LOCK_NAME]);
    expect(netA.transport.refresh).toHaveBeenCalledTimes(1);
    // A kilidi tutarken B'nin isteği gitmez (eski cookie'yle ikinci döndürme olmaz).
    expect(netB.transport.refresh).not.toHaveBeenCalled();

    netA.resolveRefresh(0, { ok: true, session: NEW });
    await a;
    await flush();
    // B ya A'nın duyurduğu oturumu kullanır ya da A'nın yeni cookie'siyle sırayla yeniler; asla aynı anda değil.
    if (netB.transport.refresh.mock.calls.length > 0) {
      netB.resolveRefresh(0, { ok: true, session: NEW });
    }
    expect(await b).toEqual({ ok: true, session: NEW });
  });

  it('kilit beklenirken başka sekme yenileyip duyurduğunda iken istek atılmaz, duyurulan oturum kullanılır', async () => {
    const tabB = await openTab();
    const netB = fakeTransport();
    tabB.session.useTransport(netB.transport);
    tabB.session.set(OLD);

    // Başka bir sekme kilidi tutuyor; B sırasını beklerken o sekme yenilenen oturumu duyurur.
    let release: () => void = () => undefined;
    const held = locks.request(
      tabB.SESSION_LOCK_NAME,
      () =>
        new Promise<void>((resolve) => {
          release = resolve;
        }),
    );
    const b = tabB.session.refresh();
    new FakeBroadcastChannel(tabB.SESSION_CHANNEL_NAME).postMessage({
      type: 'session',
      session: NEW,
    });
    await flush();
    release();
    await held;

    expect(await b).toEqual({ ok: true, session: NEW });
    expect(netB.transport.refresh).not.toHaveBeenCalled();
    expect(tabB.session.get()).toEqual(NEW);
  });

  it('bir sekme yenilediğinde iken yeni oturum diğer sekmede de geçerli olur', async () => {
    const tabA = await openTab();
    const tabB = await openTab();
    const netA = fakeTransport();
    tabA.session.useTransport(netA.transport);
    tabA.session.set(OLD);
    tabB.session.set(OLD);

    const a = tabA.session.refresh();
    await flush();
    netA.resolveRefresh(0, { ok: true, session: NEW });
    await a;
    await flush();

    expect(tabB.session.get()).toEqual(NEW);
    expect(FakeBroadcastChannel.sent).toEqual([{ type: 'session', session: NEW }]);
  });

  it('bir sekmede çıkış yapıldığında iken sunucuya çıkış gider, iki sekmede de oturum düşer ve neden "çıkış" olur', async () => {
    const tabA = await openTab();
    const tabB = await openTab();
    const netA = fakeTransport();
    tabA.session.useTransport(netA.transport);
    tabA.session.set(NEW);
    tabB.session.set(NEW);

    await tabA.session.logout();
    await flush();

    expect(netA.transport.logout).toHaveBeenCalledTimes(1);
    expect(tabA.session.get()).toBeNull();
    expect(tabA.session.endReason()).toBe('loggedOut');
    expect(tabB.session.get()).toBeNull();
    expect(tabB.session.endReason()).toBe('loggedOut');
    expect(FakeBroadcastChannel.sent).toEqual([{ type: 'logout' }]);
  });

  it('çıkışta sunucuya ulaşılamadığında iken bellek yine temizlenir ve diğer sekmelere duyurulur', async () => {
    const tab = await openTab();
    tab.session.useTransport({
      refresh: () => Promise.resolve({ ok: false, reason: 'unavailable' }),
      logout: () => Promise.reject(new TypeError('Failed to fetch')),
    });
    tab.session.set(NEW);

    await tab.session.logout();

    expect(tab.session.get()).toBeNull();
    expect(tab.session.endReason()).toBe('loggedOut');
    expect(FakeBroadcastChannel.sent).toEqual([{ type: 'logout' }]);
  });

  it('yenileme sürerken çıkış yapıldığında iken gelen yenileme sonucu oturumu geri açmaz', async () => {
    const tab = await openTab();
    const net = fakeTransport();
    tab.session.useTransport(net.transport);
    tab.session.set(OLD);

    const refreshing = tab.session.refresh();
    await flush();
    await tab.session.logout();
    net.resolveRefresh(0, { ok: true, session: NEW });

    expect(await refreshing).toEqual({ ok: false, reason: 'ended' });
    expect(tab.session.get()).toBeNull();
  });

  it('tarayıcıda navigator.locks yokken iken yenileme kilitsiz çalışır', async () => {
    vi.stubGlobal('navigator', Object.create(navigator) as Navigator);
    Object.defineProperty(navigator, 'locks', { value: undefined });
    const tab = await openTab();
    const net = fakeTransport();
    tab.session.useTransport(net.transport);

    const refreshing = tab.session.refresh();
    await flush();
    net.resolveRefresh(0, { ok: true, session: NEW });

    expect(await refreshing).toEqual({ ok: true, session: NEW });
    expect(locks.requested).toEqual([]);
  });

  it('açılışta yenileme reddedildiğinde iken oturum açılmaz, açılış biter ve iletisiz kalır', async () => {
    const tab = await openTab();
    const net = fakeTransport();
    tab.session.useTransport(net.transport);

    expect(tab.session.bootState()).toBe('pending');
    const booting = tab.session.bootstrap();
    expect(tab.session.bootState()).toBe('refreshing');
    await flush();
    net.resolveRefresh(0, { ok: false, reason: 'invalid' });
    await booting;

    expect(tab.session.bootState()).toBe('done');
    expect(tab.session.get()).toBeNull();
    expect(tab.session.endReason()).toBeNull();
    // Açılış yenilemesi sayfa ömründe bir kez denenir.
    await tab.session.bootstrap();
    expect(net.transport.refresh).toHaveBeenCalledTimes(1);
  });
});
