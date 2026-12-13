import { useState } from 'react';

export type Theme = 'light' | 'dark';

const STORAGE_KEY = 'sk-theme';

function storedTheme(): Theme | null {
  try {
    const value = window.localStorage.getItem(STORAGE_KEY);
    return value === 'light' || value === 'dark' ? value : null;
  } catch {
    return null;
  }
}

function systemTheme(): Theme {
  return typeof window.matchMedia === 'function' &&
    window.matchMedia('(prefers-color-scheme: dark)').matches
    ? 'dark'
    : 'light';
}

/** Kayıtlı seçimi sayfa açılırken uygular; seçim yoksa sistem ayarı geçerli kalır (tokens.css). */
export function applyStoredTheme(): void {
  const theme = storedTheme();
  if (theme !== null) {
    document.documentElement.dataset.theme = theme;
  }
}

export function useTheme(): [Theme, () => void] {
  const [theme, setTheme] = useState<Theme>(() => storedTheme() ?? systemTheme());
  const toggle = () => {
    const next: Theme = theme === 'dark' ? 'light' : 'dark';
    document.documentElement.dataset.theme = next;
    try {
      window.localStorage.setItem(STORAGE_KEY, next);
    } catch {
      // Depolama kapalıysa seçim yalnız bu oturumda geçerli.
    }
    setTheme(next);
  };
  return [theme, toggle];
}
