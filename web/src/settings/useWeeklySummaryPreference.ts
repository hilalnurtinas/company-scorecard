// Haftalık özet tercihi — spec 0038 Req 10. Yalnız oturumdaki kullanıcının kendi tercihi; kurum ve kullanıcı kimliği
// sunucuda oturumdan alınır. Varsayılan (Sahip açık, diğerleri kapalı) sunucuda çözülür; önyüz yalnız gösterir.
import { useCallback, useEffect, useRef, useState } from 'react';
import { api } from '../api/client';

export type WeeklySummaryState =
  | { status: 'loading' }
  | { status: 'error' }
  | {
      status: 'ready';
      enabled: boolean;
      email: string;
      /** Kayıt sürerken anahtar kapalıdır; kayıt sonucu duyurulur. */
      save: 'idle' | 'saving' | 'saved' | 'failed';
    };

export function useWeeklySummaryPreference(): {
  state: WeeklySummaryState;
  retry: () => void;
  toggle: () => void;
} {
  const [attempt, setAttempt] = useState(0);
  const [state, setState] = useState<WeeklySummaryState>({ status: 'loading' });
  const saving = useRef(false);

  useEffect(() => {
    let active = true;
    api
      .GET('/api/me/weekly-summary')
      .then(({ data }) => {
        if (!active) return;
        setState(
          data !== undefined
            ? { status: 'ready', enabled: data.enabled, email: data.email, save: 'idle' }
            : { status: 'error' },
        );
      })
      .catch(() => {
        if (active) setState({ status: 'error' });
      });
    return () => {
      active = false;
    };
  }, [attempt]);

  const retry = useCallback(() => {
    setState({ status: 'loading' });
    setAttempt((n) => n + 1);
  }, []);

  const toggle = useCallback(() => {
    if (state.status !== 'ready' || saving.current) return;
    const previous = state.enabled;
    const next = !previous;
    saving.current = true;
    // Anahtar yeni konumda, kapalı (mockup #ayarlar-kaydediliyor); hata olursa eski konumuna döner.
    setState({ ...state, enabled: next, save: 'saving' });
    api
      .PUT('/api/me/weekly-summary', { body: { enabled: next } })
      .then(({ data }) => {
        setState((current) =>
          current.status !== 'ready'
            ? current
            : data !== undefined
              ? { status: 'ready', enabled: data.enabled, email: data.email, save: 'saved' }
              : { ...current, enabled: previous, save: 'failed' },
        );
      })
      .catch(() => {
        setState((current) =>
          current.status === 'ready' ? { ...current, enabled: previous, save: 'failed' } : current,
        );
      })
      .finally(() => {
        saving.current = false;
      });
  }, [state]);

  return { state, retry, toggle };
}
