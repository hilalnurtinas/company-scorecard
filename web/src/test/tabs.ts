// Aynı tarayıcının sekmeleri (spec 0039): sahte `BroadcastChannel` ve `navigator.locks`. Her sekme oturum
// modülünün ayrı bir örneğidir (`vi.resetModules()` + dinamik import).
import { vi } from 'vitest';
import type * as SessionModule from '../session/session';

type Listener = (event: MessageEvent) => void;

/** Aynı adlı kanalların hepsine (gönderen hariç) yapılandırılmış kopya ile, ayrı görevde iletir. */
export class FakeBroadcastChannel {
  static readonly open = new Set<FakeBroadcastChannel>();
  static readonly sent: unknown[] = [];
  private readonly listeners = new Set<Listener>();

  constructor(readonly name: string) {
    FakeBroadcastChannel.open.add(this);
  }

  addEventListener(type: string, listener: Listener): void {
    if (type === 'message') this.listeners.add(listener);
  }

  removeEventListener(type: string, listener: Listener): void {
    if (type === 'message') this.listeners.delete(listener);
  }

  postMessage(data: unknown): void {
    FakeBroadcastChannel.sent.push(data);
    for (const other of FakeBroadcastChannel.open) {
      if (other === this || other.name !== this.name) continue;
      const copy: unknown = structuredClone(data);
      setTimeout(() => {
        for (const listener of other.listeners) {
          listener(new MessageEvent('message', { data: copy }));
        }
      }, 0);
    }
  }

  close(): void {
    FakeBroadcastChannel.open.delete(this);
  }

  static reset(): void {
    FakeBroadcastChannel.open.clear();
    FakeBroadcastChannel.sent.length = 0;
  }
}

/** Ada göre sıraya koyan özel kilit (Web Locks `request(name, callback)` alt kümesi). */
export class FakeLockManager {
  readonly requested: string[] = [];
  private readonly tails = new Map<string, Promise<unknown>>();

  request<T>(name: string, callback: () => Promise<T>): Promise<T> {
    this.requested.push(name);
    const previous = this.tails.get(name) ?? Promise.resolve();
    const run = previous.then(callback, callback);
    this.tails.set(
      name,
      run.catch(() => undefined),
    );
    return run;
  }
}

/** Sahte kanal ve kilitle yeni bir sekme (oturum modülünün yeni örneği) açar. */
export async function openTab(): Promise<typeof SessionModule> {
  vi.resetModules();
  return import('../session/session');
}

/** Sekmeler arası sahte ortamı kurar; dönen kilit yöneticisi istenen kilitleri kaydeder. */
export function installTabEnvironment(): FakeLockManager {
  FakeBroadcastChannel.reset();
  const locks = new FakeLockManager();
  vi.stubGlobal('BroadcastChannel', FakeBroadcastChannel);
  vi.stubGlobal('navigator', Object.assign(Object.create(navigator) as Navigator, { locks }));
  return locks;
}
