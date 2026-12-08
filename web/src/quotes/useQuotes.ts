import { useCallback, useEffect, useRef, useState } from 'react';
import { api, type Assignee, type Quote, type QuotePage } from '../api/client';

export interface QuoteListQuery {
  /** Sunucuya giden arama metni ('' = arama yok). */
  search: string;
  /** Müşteri süzgeci (müşteri kartındaki "Bu müşterinin teklifleri"); yoksa tüm teklifler. */
  customerId: string | undefined;
  page: number;
  /** Değişince liste yeniden yüklenir (ör. teklif kaydedildikten sonra). */
  reloadKey: number;
}

export type QuoteListState =
  | { status: 'loading' }
  | { status: 'error' }
  | { status: 'ready'; search: string; data: QuotePage };

function isQuotePage(data: QuotePage | undefined): data is QuotePage {
  // Sözleşme dışı gövde (ör. vekil sunucunun sayfası) hata sayılır; liste çökmez.
  return data !== undefined && Array.isArray(data.items) && typeof data.total === 'number';
}

/**
 * GET /api/quotes — sıralama, arama, süzgeç ve sayfalama sunucuda (önyüz iş hesabı yapmaz).
 * İlk yüklemede ve "Yeniden dene"de iskelet; arama/sayfa değişirken önceki sonuç ekranda kalır.
 */
export function useQuotes({ search, customerId, page, reloadKey }: QuoteListQuery) {
  const [attempt, setAttempt] = useState(0);
  const [state, setState] = useState<QuoteListState>({ status: 'loading' });
  // Başlıktaki "N teklif": aramasız son yanıtın toplamı (süzgeç içinde; aramada sonuç yokken de).
  const [allTotal, setAllTotal] = useState<number | undefined>(undefined);

  useEffect(() => {
    let active = true;
    const query = {
      page,
      ...(search === '' ? {} : { search }),
      ...(customerId === undefined ? {} : { customerId }),
    };
    api
      .GET('/api/quotes', { params: { query } })
      .then(({ data }) => {
        if (!active) return;
        if (!isQuotePage(data)) {
          setState({ status: 'error' });
          return;
        }
        setState({ status: 'ready', search, data });
        if (search === '') setAllTotal(data.total);
      })
      .catch(() => {
        if (active) setState({ status: 'error' });
      });
    return () => {
      active = false;
    };
  }, [search, customerId, page, reloadKey, attempt]);

  // Kayıttan sonra arama açıkken liste aramalı yenilenir; başlık toplamı ayrıca aramasız istenir.
  const searchRef = useRef(search);
  const customerRef = useRef(customerId);
  useEffect(() => {
    searchRef.current = search;
    customerRef.current = customerId;
  }, [search, customerId]);
  useEffect(() => {
    if (reloadKey === 0 || searchRef.current === '') return;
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
