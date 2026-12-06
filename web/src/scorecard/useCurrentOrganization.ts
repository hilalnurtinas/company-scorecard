import { useCallback, useEffect, useState } from 'react';
import { api, type CurrentOrganization } from '../api/client';

export type CurrentOrganizationState =
  | { status: 'loading' }
  | { status: 'error' }
  | { status: 'ready'; organization: CurrentOrganization };

/** Dilimin tek sunucu verisi: GET /api/organizations/current. 401'i istemci ara katmanı işler. */
export function useCurrentOrganization(): CurrentOrganizationState & { retry: () => void } {
  const [attempt, setAttempt] = useState(0);
  const [state, setState] = useState<CurrentOrganizationState>({ status: 'loading' });

  useEffect(() => {
    let active = true;
    api
      .GET('/api/organizations/current')
      .then(({ data }) => {
        if (!active) return;
        setState(
          data !== undefined ? { status: 'ready', organization: data } : { status: 'error' },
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

  return { ...state, retry };
}
