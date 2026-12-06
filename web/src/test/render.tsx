import { render } from '@testing-library/react';
import { vi } from 'vitest';
import { App } from '../App';
import { session } from '../session/session';

/** Sabit saat: 2026-12-06 09:00 İstanbul. Yalnız Date sahte; zamanlayıcılar gerçek. */
export const NOW = new Date('2026-12-06T09:00:00+03:00');

export function freezeClock(): void {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(NOW);
}

export const FIFTEEN_MINUTES = 15 * 60 * 1000;

export function signIn(expiresInMs = FIFTEEN_MINUTES): void {
  session.set({ accessToken: 'test-token', expiresAt: Date.now() + expiresInMs });
}

export function renderAt(path: string) {
  window.history.replaceState(null, '', path);
  return render(<App />);
}
