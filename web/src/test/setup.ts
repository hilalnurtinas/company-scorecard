import '@testing-library/jest-dom/vitest';
import { cleanup } from '@testing-library/react';
import { afterEach, beforeEach, vi } from 'vitest';
import { forgetReturnPath } from '../router';
import { session } from '../session/session';

// Determinizm (docs/testing.md): hareket kapalı — hem tarayıcı tercihi hem uygulamanın anahtarı.
beforeEach(() => {
  document.documentElement.dataset.motion = 'reduce';
  // jsdom'da matchMedia yok; kullanıcı "hareketi azalt" tercih etmiş gibi davranır.
  vi.stubGlobal('matchMedia', (query: string) =>
    Object.assign(new EventTarget(), {
      matches: query.includes('prefers-reduced-motion: reduce'),
      media: query,
      onchange: null,
    }),
  );
});

afterEach(() => {
  cleanup();
  // Oturum modülü testler arasında temiz başlar: açılış yenilemesi denenmemiş, dönüş adresi yok (spec 0039).
  session.reset();
  forgetReturnPath();
  window.history.replaceState(null, '', '/');
  vi.useRealTimers();
});
