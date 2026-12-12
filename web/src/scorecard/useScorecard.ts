import { useCallback, useEffect, useState } from 'react';
import { api } from '../api/client';
import type { components } from '../api/schema';

/** Karne yanıtı (GET /api/scorecard, spec 0016) — üretilen sözleşme tipi. */
export type Scorecard = components['schemas']['Scorecard'];
export type ScorecardMonth = components['schemas']['ScorecardMonth'];
export type ScorecardProjectionMonth = components['schemas']['ScorecardProjectionMonth'];
export type ScorecardExpenseShare = components['schemas']['ScorecardExpenseShare'];

export type ScorecardState =
  { status: 'loading' } | { status: 'error' } | { status: 'ready'; scorecard: Scorecard };

/**
 * Karnenin tek sunucu verisi. Değerler, oranlar ve farklar sunucunun hesabıdır (yasak 7);
 * karne açılışta ve "Yeniden dene"de yüklenir (otomatik yenileme yok). 401'i istemci ara katmanı
 * işler.
 */
export function useScorecard(): ScorecardState & { retry: () => void } {
  const [attempt, setAttempt] = useState(0);
  const [state, setState] = useState<ScorecardState>({ status: 'loading' });

  useEffect(() => {
    let active = true;
    api
      .GET('/api/scorecard')
      .then(({ data }) => {
        if (!active) return;
        setState(data !== undefined ? { status: 'ready', scorecard: data } : { status: 'error' });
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

  return { ...state, retry };
}
