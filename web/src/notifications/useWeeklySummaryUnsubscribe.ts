// E-postadan haftalık özeti kapatma — spec 0038 Req 11. Oturumsuz; bağlantı adresin fragment'ındadır
// (`/ozet-kapat#<token>`: sunucuya adresle gitmez) ve yalnız istek gövdesiyle gönderilir. Önizleme tercihi değiştirmez;
// yalnız "Özeti kapat" (POST) kapatır. Kurum ve kullanıcı yalnız bağlantıdan çözülür (sunucuda).
import { useCallback, useEffect, useRef, useState } from 'react';
import { api } from '../api/client';

export type UnsubscribeState =
  | { kind: 'loading' }
  | { kind: 'invalid' }
  | { kind: 'error' }
  | { kind: 'preview'; organizationName: string; maskedEmail: string; submitting: boolean }
  | { kind: 'done' };

// Bağlantı base64url'dir; bozuk bir yüzde kodlaması sayfayı düşürmesin (davet sayfasıyla aynı, review 0024 L-3).
function readToken(): string {
  const raw = window.location.hash.replace(/^#/, '');
  try {
    return decodeURIComponent(raw);
  } catch {
    return '';
  }
}

export function useWeeklySummaryUnsubscribe(): {
  state: UnsubscribeState;
  confirm: () => void;
  retry: () => void;
} {
  const [token] = useState(readToken);
  const [state, setState] = useState<UnsubscribeState>(() =>
    token === '' ? { kind: 'invalid' } : { kind: 'loading' },
  );
  const [attempt, setAttempt] = useState(0);
  const submitting = useRef(false);

  useEffect(() => {
    if (token === '') return;
    let active = true;
    api
      .POST('/api/weekly-summary/unsubscribe/preview', { body: { token } })
      .then(({ data, response }) => {
        if (!active) return;
        if (data !== undefined) {
          setState({
            kind: 'preview',
            organizationName: data.organizationName,
            maskedEmail: data.maskedEmail,
            submitting: false,
          });
        } else setState({ kind: response.status === 404 ? 'invalid' : 'error' });
      })
      .catch(() => {
        if (active) setState({ kind: 'error' });
      });
    return () => {
      active = false;
    };
  }, [token, attempt]);

  const retry = useCallback(() => {
    setState({ kind: 'loading' });
    setAttempt((n) => n + 1);
  }, []);

  const confirm = useCallback(() => {
    if (state.kind !== 'preview' || submitting.current) return;
    submitting.current = true;
    setState({ ...state, submitting: true });
    api
      .POST('/api/weekly-summary/unsubscribe', { body: { token } })
      .then(({ response }) => {
        if (response.status === 204) setState({ kind: 'done' });
        else if (response.status === 404) setState({ kind: 'invalid' });
        else setState({ kind: 'error' });
      })
      .catch(() => {
        setState({ kind: 'error' });
      })
      .finally(() => {
        submitting.current = false;
      });
  }, [state, token]);

  return { state, confirm, retry };
}
