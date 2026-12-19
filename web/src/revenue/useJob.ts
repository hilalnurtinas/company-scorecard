// İş paneli API kancası — spec 0037 Req 3, 7, 9, 11. İşin özeti, satırları, satır özeti
// (`lineSummary`) ve olayları sunucudan gelir; önyüz hesaplamaz (docs/architecture.md, yasak 7).
import { useCallback, useEffect, useState } from 'react';
import { api } from '../api/client';
import type { components } from '../api/schema';

export type JobDetail = components['schemas']['JobDetail'];
export type JobEvent = components['schemas']['JobEvent'];

export type JobState =
  | { status: 'loading' }
  | { status: 'error' }
  /** Yok ya da başka kurumun (404): varlığı söylenmez (Req 9). */
  | { status: 'not-found' }
  | { status: 'ready'; job: JobDetail };

function isJobDetail(data: JobDetail | undefined): data is JobDetail {
  // Sözleşme dışı gövde (ör. vekil sunucunun sayfası) hata sayılır; panel çökmez.
  return (
    data !== undefined &&
    typeof data.number === 'string' &&
    Array.isArray(data.lines) &&
    Array.isArray(data.events) &&
    typeof data.lineSummary === 'object'
  );
}

/** GET /api/jobs/{id} — iş paneli. */
export function useJob(id: string) {
  const [attempt, setAttempt] = useState(0);
  const [state, setState] = useState<JobState>({ status: 'loading' });

  useEffect(() => {
    let active = true;
    api
      .GET('/api/jobs/{id}', { params: { path: { id } } })
      .then(({ data, response }) => {
        if (!active) return;
        if (isJobDetail(data)) setState({ status: 'ready', job: data });
        else setState({ status: response.status === 404 ? 'not-found' : 'error' });
      })
      .catch(() => {
        if (active) setState({ status: 'error' });
      });
    return () => {
      active = false;
    };
  }, [id, attempt]);

  /**
   * İşi sunucudan yeniden yükler: "Yeniden dene", çakışmada "İşi yeniden aç" ve geçişten sonra
   * (plan 0037 R5: geçiş yanıtında olaylar yoktur; tek kaynak GET'tir).
   */
  const reload = useCallback(() => {
    setState({ status: 'loading' });
    setAttempt((n) => n + 1);
  }, []);

  return { state, reload };
}
