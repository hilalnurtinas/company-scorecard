import { useCallback, useEffect, useRef, useState } from 'react';
import {
  api,
  type AllocationPreview,
  type Assignee,
  type Job,
  type JobEndPreview,
  type ProblemDetails,
  type Quote,
  type QuoteEvent,
  type QuotePage,
  type QuoteRevision,
  type QuoteStatusFilter,
  type QuoteSummary,
  type WinQuoteRequest,
} from '../api/client';

export interface QuoteListQuery {
  /** Sunucuya giden arama metni ('' = arama yok). */
  search: string;
  /** Müşteri süzgeci (müşteri kartındaki "Bu müşterinin teklifleri"); yoksa tüm teklifler. */
  customerId: string | undefined;
  /** Durum süzgeci (spec 0007 Req 10); 'all' = süzgeç yok. Adreste tutulmaz. */
  status: QuoteStatusFilter;
  page: number;
  /** Değişince liste yeniden yüklenir (ör. teklif kaydedildikten sonra). */
  reloadKey: number;
}

export type QuoteListState =
  | { status: 'loading' }
  | { status: 'error' }
  | { status: 'ready'; search: string; filter: QuoteStatusFilter; data: QuotePage };

function isQuotePage(data: QuotePage | undefined): data is QuotePage {
  // Sözleşme dışı gövde (ör. vekil sunucunun sayfası) hata sayılır; liste çökmez.
  return data !== undefined && Array.isArray(data.items) && typeof data.total === 'number';
}

/**
 * GET /api/quotes — sıralama, arama, süzgeç ve sayfalama sunucuda (önyüz iş hesabı yapmaz).
 * İlk yüklemede ve "Yeniden dene"de iskelet; arama/sayfa değişirken önceki sonuç ekranda kalır.
 */
export function useQuotes({ search, customerId, status, page, reloadKey }: QuoteListQuery) {
  const [attempt, setAttempt] = useState(0);
  const [state, setState] = useState<QuoteListState>({ status: 'loading' });
  // Başlıktaki "N teklif": aramasız ve durum süzgeçsiz son yanıtın toplamı (müşteri süzgeci
  // içinde; aramada ya da durum süzgecinde sonuç yokken de).
  const [allTotal, setAllTotal] = useState<number | undefined>(undefined);

  useEffect(() => {
    let active = true;
    const query = {
      page,
      ...(search === '' ? {} : { search }),
      ...(customerId === undefined ? {} : { customerId }),
      ...(status === 'all' ? {} : { status }),
    };
    api
      .GET('/api/quotes', { params: { query } })
      .then(({ data }) => {
        if (!active) return;
        if (!isQuotePage(data)) {
          setState({ status: 'error' });
          return;
        }
        setState({ status: 'ready', search, filter: status, data });
        if (search === '' && status === 'all') setAllTotal(data.total);
      })
      .catch(() => {
        if (active) setState({ status: 'error' });
      });
    return () => {
      active = false;
    };
  }, [search, customerId, status, page, reloadKey, attempt]);

  // Kayıttan sonra arama ya da durum süzgeci açıkken liste süzülmüş yenilenir; başlık toplamı
  // ayrıca aramasız ve durum süzgeçsiz istenir.
  const searchRef = useRef(search);
  const statusRef = useRef(status);
  const customerRef = useRef(customerId);
  useEffect(() => {
    searchRef.current = search;
    statusRef.current = status;
    customerRef.current = customerId;
  }, [search, status, customerId]);
  useEffect(() => {
    if (reloadKey === 0 || (searchRef.current === '' && statusRef.current === 'all')) return;
    let active = true;
    const filter = customerRef.current;
    api
      .GET('/api/quotes', {
        params: { query: { page: 1, ...(filter === undefined ? {} : { customerId: filter }) } },
      })
      .then(({ data }) => {
        if (active && isQuotePage(data)) setAllTotal(data.total);
      })
      .catch(() => undefined);
    return () => {
      active = false;
    };
  }, [reloadKey]);

  const retry = useCallback(() => {
    setState({ status: 'loading' });
    setAttempt((n) => n + 1);
  }, []);

  return { state, allTotal, retry };
}

export type QuoteSummaryState =
  { status: 'loading' } | { status: 'error' } | { status: 'ready'; summary: QuoteSummary };

function isQuoteSummary(data: QuoteSummary | undefined): data is QuoteSummary {
  return (
    data !== undefined &&
    typeof data.openTotalWhole === 'string' &&
    typeof data.openCount === 'number'
  );
}

/**
 * GET /api/quotes/summary — açık hat özeti (spec 0007 Req 9). Hesap sunucuda; yalnız müşteri
 * süzgecine uyar (arama ve durum süzgeci gönderilmez). İlk yüklemede ve "Yeniden dene"de iskelet;
 * yenilemede (geçişten sonra) önceki değerler ekranda kalır.
 */
export function useQuoteSummary(customerId: string | undefined, reloadKey: number) {
  const [attempt, setAttempt] = useState(0);
  const [state, setState] = useState<QuoteSummaryState>({ status: 'loading' });

  useEffect(() => {
    let active = true;
    api
      .GET('/api/quotes/summary', {
        params: { query: customerId === undefined ? {} : { customerId } },
      })
      .then(({ data }) => {
        if (!active) return;
        setState(isQuoteSummary(data) ? { status: 'ready', summary: data } : { status: 'error' });
      })
      .catch(() => {
        if (active) setState({ status: 'error' });
      });
    return () => {
      active = false;
    };
  }, [customerId, reloadKey, attempt]);

  const retry = useCallback(() => {
    setState({ status: 'loading' });
    setAttempt((n) => n + 1);
  }, []);

  return { state, retry };
}

export type QuoteState =
  | { status: 'loading' }
  | { status: 'error' }
  | { status: 'not-found' }
  | { status: 'ready'; quote: Quote };

/** GET /api/quotes/{id}. 404 = teklif yok ya da başka kurumun (sunucu ikisini ayırmaz). */
export function useQuote(id: string) {
  const [attempt, setAttempt] = useState(0);
  const [state, setState] = useState<QuoteState>({ status: 'loading' });

  useEffect(() => {
    let active = true;
    api
      .GET('/api/quotes/{id}', { params: { path: { id } } })
      .then(({ data, response }) => {
        if (!active) return;
        if (data !== undefined) setState({ status: 'ready', quote: data });
        else setState({ status: response.status === 404 ? 'not-found' : 'error' });
      })
      .catch(() => {
        if (active) setState({ status: 'error' });
      });
    return () => {
      active = false;
    };
  }, [id, attempt]);

  /** Teklifi sunucudan yeniden yükler (çakışmada "Teklifi yeniden aç", hatada "Yeniden dene"). */
  const reload = useCallback(() => {
    setState({ status: 'loading' });
    setAttempt((n) => n + 1);
  }, []);

  /** Kaydedilen teklifi (sunucu yanıtı) gösterir; yeni istek atmaz. */
  const replace = useCallback((quote: Quote) => {
    setState({ status: 'ready', quote });
  }, []);

  return { state, reload, replace };
}

export type AssigneesState =
  { status: 'loading' } | { status: 'error' } | { status: 'ready'; items: Assignee[] };

/** GET /api/organizations/current/assignees — teklif sorumlusu olabilecek Sahip/Satış kullanıcıları. */
export function useAssignees() {
  const [state, setState] = useState<AssigneesState>({ status: 'loading' });

  useEffect(() => {
    let active = true;
    api
      .GET('/api/organizations/current/assignees')
      .then(({ data }) => {
        if (!active) return;
        setState(Array.isArray(data) ? { status: 'ready', items: data } : { status: 'error' });
      })
      .catch(() => {
        if (active) setState({ status: 'error' });
      });
    return () => {
      active = false;
    };
  }, []);

  return state;
}

export type CustomerCountState =
  { status: 'loading' } | { status: 'error' } | { status: 'ready'; total: number };

/**
 * Kurumda müşteri kartı var mı (yeni teklif paneli, "müşteri yok" durumu)? GET /api/customers
 * ilk sayfasının toplamı; sayım sunucuda.
 */
export function useCustomerCount() {
  const [state, setState] = useState<CustomerCountState>({ status: 'loading' });

  useEffect(() => {
    let active = true;
    api
      .GET('/api/customers', { params: { query: { page: 1 } } })
      .then(({ data }) => {
        if (!active) return;
        setState(data !== undefined ? { status: 'ready', total: data.total } : { status: 'error' });
      })
      .catch(() => {
        if (active) setState({ status: 'error' });
      });
    return () => {
      active = false;
    };
  }, []);

  return state;
}

export type QuoteHistoryState =
  { status: 'loading' } | { status: 'error' } | { status: 'ready'; events: QuoteEvent[] };

/**
 * GET /api/quotes/{id}/history — olay kaydı, sunucunun sırasıyla (eskiden yeniye). `version`
 * değişince (geçişten sonra) ya da `reloadKey` değişince (iş geçişinden sonra; teklifin sürümü
 * değişmez — spec 0031 Req 11) yeniden yüklenir; yenilemede önceki satırlar ekranda kalır.
 */
export function useQuoteHistory(id: string, version: number, reloadKey = 0) {
  const [attempt, setAttempt] = useState(0);
  const [state, setState] = useState<QuoteHistoryState>({ status: 'loading' });

  useEffect(() => {
    let active = true;
    api
      .GET('/api/quotes/{id}/history', { params: { path: { id } } })
      .then(({ data }) => {
        if (!active) return;
        setState(Array.isArray(data) ? { status: 'ready', events: data } : { status: 'error' });
      })
      .catch(() => {
        if (active) setState({ status: 'error' });
      });
    return () => {
      active = false;
    };
  }, [id, version, reloadKey, attempt]);

  const retry = useCallback(() => {
    setState({ status: 'loading' });
    setAttempt((n) => n + 1);
  }, []);

  return { state, retry };
}

export type QuoteRevisionsState =
  { status: 'loading' } | { status: 'error' } | { status: 'ready'; revisions: QuoteRevision[] };

/**
 * GET /api/quotes/{id}/revisions — sürümler R0'dan başlayarak (spec 0008 Req 11). `version`
 * değişince (kayıt ya da geçişten sonra) yeniden yüklenir; yenilemede önceki sürümler ekranda kalır.
 */
export function useQuoteRevisions(id: string, version: number) {
  const [attempt, setAttempt] = useState(0);
  const [state, setState] = useState<QuoteRevisionsState>({ status: 'loading' });

  useEffect(() => {
    let active = true;
    api
      .GET('/api/quotes/{id}/revisions', { params: { path: { id } } })
      .then(({ data }) => {
        if (!active) return;
        setState(Array.isArray(data) ? { status: 'ready', revisions: data } : { status: 'error' });
      })
      .catch(() => {
        if (active) setState({ status: 'error' });
      });
    return () => {
      active = false;
    };
  }, [id, version, attempt]);

  const retry = useCallback(() => {
    setState({ status: 'loading' });
    setAttempt((n) => n + 1);
  }, []);

  return { state, retry };
}

/** Elle şablonun bir satır alanı: istek dizisindeki 0 tabanlı sıra ve alan (spec 0032 plan R8). */
export type WinLineField = `lines[${number}].${'period' | 'amount'}`;
/**
 * Kazanma sihirbazının alanları (sunucunun 400 `errors` ve elle önizlemenin `errors` anahtarları
 * bunlara eşlenir). `lines`: satır sayısı ve toplam hataları; satır alanları `lines[i].period|amount`.
 */
export type WinField =
  'date' | 'template' | 'installments' | 'startPeriod' | 'lines' | WinLineField;
export type WinFieldErrors = Partial<Record<WinField, string[]>>;
const WIN_FIELDS = ['date', 'template', 'installments', 'startPeriod', 'lines'] as const;

/**
 * Dağıtım şablonu (spec 0011 Req 4, spec 0032 Req 1). `recurring_open_ended`: süresiz aylık tekrarlı
 * (spec 0033 Req 1); sihirbazda "Aylık tekrarlı" + Süre: Süresiz seçimidir, `installments` taşımaz.
 */
export type WinTemplate =
  'one_time' | 'equal_installments' | 'recurring' | 'recurring_open_ended' | 'manual';

/** Elle şablonun satırı: dönem (`YYYY-AA`, boşsa '') ve yazıldığı gibi tr-TR tutar. */
export interface WinLine {
  period: string;
  amount: string;
}

/**
 * Önizleme ve kazanma isteğinin ortak girdileri; yalnız seçili şablonun alanları gönderilir:
 * `installments` eşit taksitte taksit, aylık tekrarlıda ay sayısı (süresizde yok); `lines` yalnız elle şablonda;
 * `startPeriod` elle şablonda gönderilmez (spec 0032 Req 8).
 */
export interface WinParams {
  date: string;
  template: WinTemplate;
  installments?: number;
  startPeriod?: string;
  lines?: WinLine[];
}

export type WinOutcome<T> =
  | { kind: 'ok'; data: T }
  | { kind: 'invalid'; fields: WinFieldErrors; other: string[] }
  | { kind: 'conflict' }
  | { kind: 'error' };

const LINE_KEY = /^lines\[(\d+)\]\.(period|amount)$/i;

/**
 * Sunucunun alan anahtarı ("StartPeriod", "$.installments", "date", "Lines[0].Amount") → sihirbaz
 * alanı; büyük/küçük harf duyarsız.
 */
function winFieldOf(key: string): WinField | undefined {
  const base = key.replace(/^\$\./, '');
  const line = LINE_KEY.exec(base);
  if (line !== null) {
    return `lines[${Number(line[1])}].${(line[2] ?? '').toLowerCase() as 'period' | 'amount'}`;
  }
  const lower = base.toLowerCase();
  return WIN_FIELDS.find((field) => field.toLowerCase() === lower);
}

/** Sunucunun `errors` haritası → sihirbaz alanları ve alana bağlanmayan mesajlar (sırasıyla). */
export function winErrors(errors: Record<string, string[]>): {
  fields: WinFieldErrors;
  other: string[];
} {
  const fields: WinFieldErrors = {};
  const other: string[] = [];
  for (const [key, messages] of Object.entries(errors)) {
    const field = winFieldOf(key);
    if (field === undefined) other.push(...messages);
    else fields[field] = [...new Set([...(fields[field] ?? []), ...messages])];
  }
  return { fields, other };
}

async function winOutcome<T>(
  request: Promise<{ data?: T; error?: ProblemDetails; response: Response }>,
  valid: (data: T) => boolean,
): Promise<WinOutcome<T>> {
  try {
    const { data, error, response } = await request;
    if (data !== undefined) return valid(data) ? { kind: 'ok', data } : { kind: 'error' };
    if (response.status === 400 && error?.errors !== undefined) {
      return { kind: 'invalid', ...winErrors(error.errors) };
    }
    // Teklif bu arada değişti, artık kazanılamaz ya da yok (404): güncel hali yeniden açılarak
    // görülür (0007 deseni).
    if (
      response.status === 404 ||
      (response.status === 409 &&
        (error?.code === 'quote.concurrency_conflict' ||
          error?.code === 'quote.invalid_transition' ||
          error?.code === 'quote.not_editable'))
    ) {
      return { kind: 'conflict' };
    }
    return { kind: 'error' };
  } catch {
    // Ağ hatası, okunamayan yanıt.
    return { kind: 'error' };
  }
}

function isPreview(data: AllocationPreview): boolean {
  return (
    Array.isArray(data.lines) &&
    typeof data.total === 'string' &&
    typeof data.contractAmount === 'string'
  );
}

/**
 * POST /api/quotes/{id}/win-preview — oluşacak gelir planı (spec 0011 Req 6; gövdeyle, spec 0032 plan R2). Satır tutarları ve
 * toplam sunucuda hesaplanır; önyüz yalnız biçimlendirir (docs/architecture.md, yasak 7).
 */
export function previewWin(id: string, params: WinParams): Promise<WinOutcome<AllocationPreview>> {
  return winOutcome(
    api.POST('/api/quotes/{id}/win-preview', { params: { path: { id } }, body: params }),
    isPreview,
  );
}

/** POST /api/quotes/{id}/win — teklif kazanılır, iş ve gelir planı tek işlemde yazılır (Req 7). */
export function winQuote(id: string, body: WinQuoteRequest): Promise<WinOutcome<Quote>> {
  return winOutcome(
    api.POST('/api/quotes/{id}/win', { params: { path: { id } }, body }),
    () => true,
  );
}

export type QuoteJobState =
  { status: 'loading' } | { status: 'error' } | { status: 'ready'; job: Job };

function isJob(data: Job | undefined): data is Job {
  return data !== undefined && typeof data.number === 'string' && Array.isArray(data.lines);
}

/**
 * GET /api/quotes/{id}/job — kazanılmış teklifin işi ve gelir planı (spec 0011 Req 13; tüm roller).
 * `replace` geçişten sonra sunucunun döndürdüğü işi gösterir (spec 0031); `retry` yeniden yükler
 * ("İşi yeniden aç", "Yeniden dene").
 */
export function useQuoteJob(id: string, version: number) {
  const [attempt, setAttempt] = useState(0);
  const [state, setState] = useState<QuoteJobState>({ status: 'loading' });

  useEffect(() => {
    let active = true;
    api
      .GET('/api/quotes/{id}/job', { params: { path: { id } } })
      .then(({ data }) => {
        if (!active) return;
        setState(isJob(data) ? { status: 'ready', job: data } : { status: 'error' });
      })
      .catch(() => {
        if (active) setState({ status: 'error' });
      });
    return () => {
      active = false;
    };
  }, [id, version, attempt]);

  const retry = useCallback(() => {
    setState({ status: 'loading' });
    setAttempt((n) => n + 1);
  }, []);

  /** Geçişten sonraki iş (sunucu yanıtı) gösterilir; yeni istek atmaz. */
  const replace = useCallback((job: Job) => {
    setState({ status: 'ready', job });
  }, []);

  return { state, retry, replace };
}

/** 403: rol işi kapatamaz (Satış, Görüntüleyici; spec 0031 Req 2) — bağlantı hatası değildir. */
export const JOB_FORBIDDEN_MESSAGE = 'Bu işlem için yetkiniz yok.';

export type JobTransitionOutcome =
  | { kind: 'ok'; job: Job }
  | { kind: 'invalid'; field: string[]; other: string[] }
  | { kind: 'conflict' }
  | { kind: 'error' };

/** İş isteğinin genel sonucu: `field` isteğin tek alanının (gerekçe, son ay) sunucu mesajları. */
type JobRequestOutcome<T> =
  | { kind: 'ok'; data: T }
  | { kind: 'invalid'; field: string[]; other: string[] }
  | { kind: 'conflict' }
  | { kind: 'error' };

/**
 * İş isteğinin yanıtı → diyalog sonucu. 400 alan hatası (`field`: `reason`, `endPeriod`) alanın
 * yanında, diğerleri uyarıda; 404 ve 409 (`job.concurrency_conflict`, `job.closed`,
 * `job.has_open_lines`, `job.open_ended` — spec 0033 A-3, `job.cannot_end` — spec 0034) çakışmadır
 * (spec 0031 Req 13): iş yeniden açılarak güncel hali görülür.
 */
async function jobRequestOutcome<T>(
  request: Promise<{ data?: T; error?: unknown; response: Response }>,
  valid: (data: T) => boolean,
  field: string,
): Promise<JobRequestOutcome<T>> {
  try {
    const result = await request;
    const { data, response } = result;
    // Gövde okunamazsa (vekil sayfası, boş yanıt) hata nesnesi olmayabilir.
    const error = result.error as ProblemDetails | undefined;
    if (data !== undefined) return valid(data) ? { kind: 'ok', data } : { kind: 'error' };
    if (response.status === 400 && error?.errors !== undefined) {
      const fieldMessages: string[] = [];
      const other: string[] = [];
      for (const [key, messages] of Object.entries(error.errors)) {
        if (key.replace(/^\$\./, '').toLowerCase() === field.toLowerCase()) {
          fieldMessages.push(...messages);
        } else other.push(...messages);
      }
      return { kind: 'invalid', field: [...new Set(fieldMessages)], other };
    }
    if (response.status === 403) {
      return { kind: 'invalid', field: [], other: [JOB_FORBIDDEN_MESSAGE] };
    }
    if (
      response.status === 404 ||
      (response.status === 409 &&
        (error?.code === 'job.concurrency_conflict' ||
          error?.code === 'job.closed' ||
          error?.code === 'job.has_open_lines' ||
          error?.code === 'job.open_ended' ||
          error?.code === 'job.cannot_end'))
    ) {
      return { kind: 'conflict' };
    }
    return { kind: 'error' };
  } catch {
    // Ağ hatası, okunamayan yanıt.
    return { kind: 'error' };
  }
}

/** Geçiş yanıtı → diyalog sonucu (sunucunun döndürdüğü iş). */
async function jobTransitionOutcome(
  request: Promise<{ data?: Job; error?: unknown; response: Response }>,
  field = 'reason',
): Promise<JobTransitionOutcome> {
  const outcome = await jobRequestOutcome(request, isJob, field);
  return outcome.kind === 'ok' ? { kind: 'ok', job: outcome.data } : outcome;
}

/** POST /api/jobs/{id}/complete — iş TAMAMLANDI olur; iş ve olay tek işlemde (spec 0031 Req 3, 12). */
export function completeJob(id: string, version: number): Promise<JobTransitionOutcome> {
  return jobTransitionOutcome(
    api.POST('/api/jobs/{id}/complete', { params: { path: { id } }, body: { version } }),
  );
}

/**
 * POST /api/jobs/{id}/cancel — iş gerekçeyle İPTAL olur (spec 0031 Req 5, 12). Gerekçe kurallarının
 * son sözü sunucuda (400 `errors.reason`).
 */
export function cancelJob(
  id: string,
  reason: string,
  version: number,
): Promise<JobTransitionOutcome> {
  return jobTransitionOutcome(
    api.POST('/api/jobs/{id}/cancel', { params: { path: { id } }, body: { reason, version } }),
  );
}

export type JobEndPreviewOutcome = JobRequestOutcome<JobEndPreview>;

function isJobEndPreview(data: JobEndPreview): boolean {
  return (
    typeof data.endPeriod === 'string' &&
    typeof data.earliestPeriod === 'string' &&
    typeof data.latestPeriod === 'string' &&
    typeof data.removedCount === 'number' &&
    typeof data.removedAmount === 'string' &&
    typeof data.remainingCount === 'number' &&
    typeof data.newContractAmount === 'string' &&
    typeof data.collectedCount === 'number' &&
    typeof data.collectedAmount === 'string'
  );
}

/**
 * GET /api/jobs/{id}/end-preview — sonlandırma önizlemesi (spec 0034 Req 3; hiçbir şey yazılmaz).
 * Sayılar, tutarlar ve son ay sınırları sunucudan; önyüz yalnız biçimlendirir (yasak 7). Son ay
 * kurallarının son sözü sunucuda: 400 `errors.endPeriod`.
 */
export function previewJobEnd(id: string, endPeriod: string): Promise<JobEndPreviewOutcome> {
  return jobRequestOutcome(
    api.GET('/api/jobs/{id}/end-preview', { params: { path: { id }, query: { endPeriod } } }),
    isJobEndPreview,
    'endPeriod',
  );
}

/**
 * POST /api/jobs/{id}/end — süresiz iş son ayla sonlandırılır; satır silme, sözleşme düşüşü, işaret
 * ve olay tek işlemde (spec 0034 Req 4).
 */
export function endJob(
  id: string,
  endPeriod: string,
  version: number,
): Promise<JobTransitionOutcome> {
  return jobTransitionOutcome(
    api.POST('/api/jobs/{id}/end', { params: { path: { id } }, body: { endPeriod, version } }),
    'endPeriod',
  );
}
