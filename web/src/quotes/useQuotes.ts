import { useCallback, useEffect, useRef, useState } from 'react';
import {
  api,
  type Assignee,
  type Quote,
  type QuoteEvent,
  type QuotePage,
  type QuoteRevision,
  type QuoteStatusFilter,
  type QuoteSummary,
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
 * değişince (geçişten sonra) yeniden yüklenir; yenilemede önceki satırlar ekranda kalır.
 */
export function useQuoteHistory(id: string, version: number) {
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
  }, [id, version, attempt]);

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
