// Gelir planı ve tahsilat API kancaları — spec 0012. Süzme, arama, sıralama, sayfalama, GECİKTİ ve
// gün sayısı, kart toplamları ve kalan tutar sunucuda hesaplanır; önyüz yalnız gösterir
// (docs/architecture.md, yasak 7).
import { useCallback, useEffect, useState } from 'react';
import {
  api,
  type CollectionSummary,
  type CollectPreview,
  type CollectRequest,
  type ProblemDetails,
  type RevenueLineDetail,
  type RevenueLinePage,
  type RevenueStatusFilter,
} from '../api/client';

export interface RevenueLineQuery {
  /** Sunucuya giden arama metni ('' = arama yok). */
  search: string;
  /** Durum süzgeci (Req 3); varsayılan 'open'. */
  status: RevenueStatusFilter;
  page: number;
  /** Değişince liste yeniden yüklenir (ör. tahsilattan sonra). */
  reloadKey: number;
}

export type RevenueLineListState =
  | { status: 'loading' }
  | { status: 'error' }
  | { status: 'ready'; search: string; filter: RevenueStatusFilter; data: RevenueLinePage };

function isLinePage(data: RevenueLinePage | undefined): data is RevenueLinePage {
  // Sözleşme dışı gövde (ör. vekil sunucunun sayfası) hata sayılır; liste çökmez.
  return (
    data !== undefined &&
    Array.isArray(data.items) &&
    typeof data.total === 'number' &&
    typeof data.organizationTotal === 'number'
  );
}

/**
 * GET /api/revenue-lines — süzgeç, arama, sıra ve sayfalama sunucuda (Req 3). İlk yüklemede ve
 * "Yeniden dene"de iskelet; süzgeç/arama/sayfa değişirken ve yenilemede önceki sonuç ekranda kalır.
 */
export function useRevenueLines({ search, status, page, reloadKey }: RevenueLineQuery) {
  const [attempt, setAttempt] = useState(0);
  const [state, setState] = useState<RevenueLineListState>({ status: 'loading' });

  useEffect(() => {
    let active = true;
    const query = { page, status, ...(search === '' ? {} : { search }) };
    api
      .GET('/api/revenue-lines', { params: { query } })
      .then(({ data }) => {
        if (!active) return;
        setState(
          isLinePage(data)
            ? { status: 'ready', search, filter: status, data }
            : { status: 'error' },
        );
      })
      .catch(() => {
        if (active) setState({ status: 'error' });
      });
    return () => {
      active = false;
    };
  }, [search, status, page, reloadKey, attempt]);

  const retry = useCallback(() => {
    setState({ status: 'loading' });
    setAttempt((n) => n + 1);
  }, []);

  return { state, retry };
}

export type CollectionSummaryState =
  { status: 'loading' } | { status: 'error' } | { status: 'ready'; summary: CollectionSummary };

function isSummary(data: CollectionSummary | undefined): data is CollectionSummary {
  return (
    data !== undefined &&
    typeof data.month === 'string' &&
    typeof data.collectedWhole === 'string' &&
    typeof data.overdueWhole === 'string' &&
    typeof data.pendingWhole === 'string'
  );
}

/**
 * GET /api/revenue-lines/summary — özet kartlar (Req 4). Süzgeç ve aramadan bağımsız, tüm kurum;
 * yenilemede (tahsilattan sonra) önceki değerler ekranda kalır.
 */
export function useCollectionSummary(reloadKey: number) {
  const [attempt, setAttempt] = useState(0);
  const [state, setState] = useState<CollectionSummaryState>({ status: 'loading' });

  useEffect(() => {
    let active = true;
    api
      .GET('/api/revenue-lines/summary')
      .then(({ data }) => {
        if (!active) return;
        setState(isSummary(data) ? { status: 'ready', summary: data } : { status: 'error' });
      })
      .catch(() => {
        if (active) setState({ status: 'error' });
      });
    return () => {
      active = false;
    };
  }, [reloadKey, attempt]);

  const retry = useCallback(() => {
    setState({ status: 'loading' });
    setAttempt((n) => n + 1);
  }, []);

  return { state, retry };
}

export type RevenueLineState =
  | { status: 'loading' }
  | { status: 'error' }
  | { status: 'not-found' }
  | { status: 'ready'; line: RevenueLineDetail };

function isDetail(data: RevenueLineDetail | undefined): data is RevenueLineDetail {
  return data !== undefined && typeof data.jobNumber === 'string' && Array.isArray(data.events);
}

/** GET /api/revenue-lines/{id}. 404 = satır yok ya da başka kurumun (sunucu ikisini ayırmaz). */
export function useRevenueLine(id: string) {
  const [attempt, setAttempt] = useState(0);
  const [state, setState] = useState<RevenueLineState>({ status: 'loading' });

  useEffect(() => {
    let active = true;
    api
      .GET('/api/revenue-lines/{id}', { params: { path: { id } } })
      .then(({ data, response }) => {
        if (!active) return;
        if (isDetail(data)) setState({ status: 'ready', line: data });
        else setState({ status: response.status === 404 ? 'not-found' : 'error' });
      })
      .catch(() => {
        if (active) setState({ status: 'error' });
      });
    return () => {
      active = false;
    };
  }, [id, attempt]);

  /** Satırı sunucudan yeniden yükler (çakışmada "Satırı yeniden aç", hatada "Yeniden dene"). */
  const reload = useCallback(() => {
    setState({ status: 'loading' });
    setAttempt((n) => n + 1);
  }, []);

  /** Kaydedilen satırı (sunucu yanıtı) gösterir; yeni istek atmaz. */
  const replace = useCallback((line: RevenueLineDetail) => {
    setState({ status: 'ready', line });
  }, []);

  return { state, reload, replace };
}

/** Tahsilat diyaloğunun alanları (sunucunun 400 `errors` anahtarları bunlara eşlenir). */
export type CollectField = 'amount' | 'date' | 'note';
export type CollectFieldErrors = Partial<Record<CollectField, string[]>>;
const COLLECT_FIELDS: readonly CollectField[] = ['amount', 'date', 'note'];
/** 403: rol tahsilata yetkili değil (Satış, Görüntüleyici; Req 16) — bağlantı hatası değildir. */
export const FORBIDDEN_MESSAGE = 'Bu işlem için yetkiniz yok.';

export type CollectOutcome<T> =
  | { kind: 'ok'; data: T }
  | { kind: 'invalid'; fields: CollectFieldErrors; other: string[] }
  | { kind: 'conflict' }
  | { kind: 'error' };

/** Sunucunun alan anahtarı ("Amount", "$.date", "note") → diyalog alanı. */
function collectFieldOf(key: string): CollectField | undefined {
  const base = key.replace(/^\$\./, '');
  const name = base.charAt(0).toLowerCase() + base.slice(1);
  return (COLLECT_FIELDS as readonly string[]).includes(name) ? (name as CollectField) : undefined;
}

async function collectOutcome<T>(
  request: Promise<{ data?: T; error?: ProblemDetails; response: Response }>,
  valid: (data: T) => boolean,
): Promise<CollectOutcome<T>> {
  try {
    const { data, error, response } = await request;
    if (data !== undefined) return valid(data) ? { kind: 'ok', data } : { kind: 'error' };
    if (response.status === 400 && error?.errors !== undefined) {
      const fields: CollectFieldErrors = {};
      const other: string[] = [];
      for (const [key, messages] of Object.entries(error.errors)) {
        const field = collectFieldOf(key);
        if (field === undefined) other.push(...messages);
        else fields[field] = [...new Set([...(fields[field] ?? []), ...messages])];
      }
      return { kind: 'invalid', fields, other };
    }
    if (response.status === 403) {
      return { kind: 'invalid', fields: {}, other: [FORBIDDEN_MESSAGE] };
    }
    // Satır bu arada değişti, tahsil edildi ya da yok (404): güncel hali yeniden açılarak görülür
    // (Req 13, 0007 deseni).
    if (
      response.status === 404 ||
      (response.status === 409 &&
        (error?.code === 'revenue_line.concurrency_conflict' ||
          error?.code === 'revenue_line.already_collected' ||
          // Spec 0031 Req 9, 13: satırın işi bu arada kapandı — satır yeniden açılınca görülür.
          error?.code === 'revenue_line.job_closed'))
    ) {
      return { kind: 'conflict' };
    }
    return { kind: 'error' };
  } catch {
    // Ağ hatası, okunamayan yanıt.
    return { kind: 'error' };
  }
}

function isPreview(data: CollectPreview): boolean {
  return (
    typeof data.remaining === 'string' &&
    typeof data.actualMonth === 'string' &&
    typeof data.partial === 'boolean' &&
    typeof data.pastMonth === 'boolean'
  );
}

/** Önizlemenin girdileri: tutar kullanıcının yazdığı tr-TR metin (`250.000,00`), tarih ISO gün. */
export interface CollectParams {
  amount: string;
  date: string;
}

/**
 * GET /api/revenue-lines/{id}/collect-preview — kalan tutar, gerçekleşme ayı, kısmi ve geçmiş ay
 * bilgisi sunucuda hesaplanır (plan 0012 R1, R7); doğrulama mesajları da oradan gelir.
 */
export function previewCollection(
  id: string,
  params: CollectParams,
): Promise<CollectOutcome<CollectPreview>> {
  return collectOutcome(
    api.GET('/api/revenue-lines/{id}/collect-preview', {
      params: { path: { id }, query: params },
    }),
    isPreview,
  );
}

/** POST /api/revenue-lines/{id}/collect — tahsilat, bölme ve olaylar tek işlemde (Req 11). */
export function collectRevenueLine(
  id: string,
  body: CollectRequest,
): Promise<CollectOutcome<RevenueLineDetail>> {
  return collectOutcome(
    api.POST('/api/revenue-lines/{id}/collect', { params: { path: { id } }, body }),
    (data) => isDetail(data),
  );
}

/** Geri alma diyaloğunun tek alanı: gerekçe (sunucunun 400 `errors` anahtarı `reason`). */
export type ReverseOutcome =
  | { kind: 'ok'; data: RevenueLineDetail }
  | { kind: 'invalid'; reason: string[]; other: string[] }
  | { kind: 'conflict' }
  | { kind: 'error' };

/**
 * POST /api/revenue-lines/{id}/reverse-collection — satır, geri alma kaydı ve olay tek işlemde
 * (spec 0013 Req 9). Gerekçe kuralları sunucuda (Req 2); 409 (satır değişti ya da tahsil
 * edilmemiş) ve 404 çakışmadır (Req 10), 403 yetki mesajıdır (Req 12).
 */
export async function reverseCollection(
  id: string,
  body: { reason: string; version: number },
): Promise<ReverseOutcome> {
  try {
    const result = await api.POST('/api/revenue-lines/{id}/reverse-collection', {
      params: { path: { id } },
      body,
    });
    const { data, response } = result;
    // Gövde okunamazsa (vekil sayfası, boş yanıt) hata nesnesi olmayabilir.
    const error = result.error as ProblemDetails | undefined;
    if (data !== undefined) return isDetail(data) ? { kind: 'ok', data } : { kind: 'error' };
    if (response.status === 400 && error?.errors !== undefined) {
      const reason: string[] = [];
      const other: string[] = [];
      for (const [key, messages] of Object.entries(error.errors)) {
        if (key.replace(/^\$\./, '').toLowerCase() === 'reason') reason.push(...messages);
        else other.push(...messages);
      }
      return { kind: 'invalid', reason: [...new Set(reason)], other };
    }
    if (response.status === 403) return { kind: 'invalid', reason: [], other: [FORBIDDEN_MESSAGE] };
    if (
      response.status === 404 ||
      (response.status === 409 &&
        (error?.code === 'revenue_line.concurrency_conflict' ||
          error?.code === 'revenue_line.not_collected' ||
          // Spec 0031 Req 9, 13: satırın işi bu arada kapandı — satır yeniden açılınca görülür.
          error?.code === 'revenue_line.job_closed'))
    ) {
      return { kind: 'conflict' };
    }
    return { kind: 'error' };
  } catch {
    // Ağ hatası, okunamayan yanıt.
    return { kind: 'error' };
  }
}
