import { useCallback, useEffect, useRef, useState } from 'react';
import { api, type Customer, type CustomerPage } from '../api/client';

export interface CustomerListQuery {
  /** Sunucuya giden arama metni ('' = arama yok). */
  search: string;
  page: number;
  /** Değişince liste yeniden yüklenir (ör. kart kaydedildikten sonra). */
  reloadKey: number;
}

export type CustomerListState =
  | { status: 'loading' }
  | { status: 'error' }
  | { status: 'ready'; search: string; data: CustomerPage };

/**
 * GET /api/customers — sıralama, arama ve sayfalama sunucuda (önyüz iş hesabı yapmaz).
 * İlk yüklemede ve "Yeniden dene"de iskelet; arama/sayfa değişirken önceki sonuç ekranda kalır.
 */
export function useCustomers({ search, page, reloadKey }: CustomerListQuery) {
  const [attempt, setAttempt] = useState(0);
  const [state, setState] = useState<CustomerListState>({ status: 'loading' });
  // Başlıktaki "N müşteri": aramasız son yanıtın toplamı (aramada sonuç yokken de kurumun sayısı).
  const [allTotal, setAllTotal] = useState<number | undefined>(undefined);

  useEffect(() => {
    let active = true;
    const query = search === '' ? { page } : { search, page };
    api
      .GET('/api/customers', { params: { query } })
      .then(({ data }) => {
        if (!active) return;
        if (data === undefined) {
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
  }, [search, page, reloadKey, attempt]);

  // Kayıttan sonra arama açıkken liste aramalı yenilenir; başlık toplamı ayrıca aramasız istenir.
  const searchRef = useRef(search);
  useEffect(() => {
    searchRef.current = search;
  }, [search]);
  useEffect(() => {
    if (reloadKey === 0 || searchRef.current === '') return;
    let active = true;
    api
      .GET('/api/customers', { params: { query: { page: 1 } } })
      .then(({ data }) => {
        if (active && data !== undefined) setAllTotal(data.total);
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

export type CustomerCardState =
  | { status: 'loading' }
  | { status: 'error' }
  | { status: 'not-found' }
  | { status: 'ready'; customer: Customer };

/** GET /api/customers/{id}. 404 = kart yok ya da başka kurumun (sunucu ikisini ayırmaz). */
export function useCustomer(id: string) {
  const [attempt, setAttempt] = useState(0);
  const [state, setState] = useState<CustomerCardState>({ status: 'loading' });

  useEffect(() => {
    let active = true;
    api
      .GET('/api/customers/{id}', { params: { path: { id } } })
      .then(({ data, response }) => {
        if (!active) return;
        if (data !== undefined) setState({ status: 'ready', customer: data });
        else setState({ status: response.status === 404 ? 'not-found' : 'error' });
      })
      .catch(() => {
        if (active) setState({ status: 'error' });
      });
    return () => {
      active = false;
    };
  }, [id, attempt]);

  /** Kartı sunucudan yeniden yükler (çakışmada "Kartı yeniden aç", hatada "Yeniden dene"). */
  const reload = useCallback(() => {
    setState({ status: 'loading' });
    setAttempt((n) => n + 1);
  }, []);

  /** Kaydedilen kartı (sunucu yanıtı) gösterir; yeni istek atmaz. */
  const replace = useCallback((customer: Customer) => {
    setState({ status: 'ready', customer });
  }, []);

  return { state, reload, replace };
}
