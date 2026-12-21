// Küçük uygulama içi yönlendirici: history.pushState + popstate.
// Rotalar: `/login`, `/` (Karne), `/teklif-hatti` (→ Teklifler),
// `/teklif-hatti/teklifler` (+ `/yeni`, `/<teklif kimliği>`, `/musteri/<müşteri kimliği>`;
// süzülmüşken panel de süzgeçle: `/musteri/<müşteri kimliği>/yeni`, `/musteri/<…>/<teklif kimliği>`),
// `/teklif-hatti/musteriler` (+ `/yeni`, `/<müşteri kimliği>`),
// `/is-ve-gelir-plani` (+ `/<gelir planı satırı kimliği>`: satır paneli açık; spec 0012;
// `/isler/<iş kimliği>`: iş paneli açık; spec 0037),
// `/hedefler` (+ `/<yıl>`, `/<yıl>/ay/<1–12>`, `/<yıl>/ceyrek/<1–4>`: dönem paneli açık; spec 0015),
// `/ayarlar` (rol yönlendirmesi; spec 0038), `/ayarlar/kullanicilar` (spec 0024), `/ayarlar/eposta-ozeti` (spec 0038),
// `/davet` ve `/ozet-kapat` (oturumsuz; bağlantı fragment'ta).
import { useSyncExternalStore } from 'react';
import type { Role } from './api/client';

const NAVIGATE_EVENT = 'app:navigate';

export const PIPELINE_PATH = '/teklif-hatti';
export const QUOTES_PATH = `${PIPELINE_PATH}/teklifler`;
export const NEW_QUOTE_PATH = `${QUOTES_PATH}/yeni`;
const CUSTOMER_QUOTES_PATH = `${QUOTES_PATH}/musteri`;

/** Teklifler sekmesi, bir müşteriye göre süzülmüş (spec 0006 Req 7–8). */
export function customerQuotesPath(customerId: string): string {
  return `${CUSTOMER_QUOTES_PATH}/${customerId}`;
}

/** Teklif listesi: süzgeç verilmişse o müşterinin süzülmüş listesi. */
export function quotesPath(customerId?: string): string {
  return customerId === undefined ? QUOTES_PATH : customerQuotesPath(customerId);
}

/** Yeni teklif paneli; süzülmüş listede süzgeç korunur. */
export function newQuotePath(customerId?: string): string {
  return `${quotesPath(customerId)}/yeni`;
}

/** Teklif paneli; süzülmüş listede süzgeç korunur. */
export function quotePath(id: string, customerId?: string): string {
  return `${quotesPath(customerId)}/${id}`;
}

export const CUSTOMERS_PATH = `${PIPELINE_PATH}/musteriler`;
export const NEW_CUSTOMER_PATH = `${CUSTOMERS_PATH}/yeni`;

export function customerPath(id: string): string {
  return `${CUSTOMERS_PATH}/${id}`;
}

/** İş ve Gelir Planı ekranı (spec 0012 Req 1). */
export const REVENUE_PATH = '/is-ve-gelir-plani';

/** Gelir planı satırının paneli açık ekran (spec 0012 Req 5). */
export function revenueLinePath(id: string): string {
  return `${REVENUE_PATH}/${id}`;
}

const REVENUE_JOBS_PATH = `${REVENUE_PATH}/isler`;

/** İş paneli açık ekran (spec 0037 Req 2): adres paylaşılır, yenilemede aynı panel açılır. */
export function revenueJobPath(id: string): string {
  return `${REVENUE_JOBS_PATH}/${id}`;
}

/** Hedefler ekranı (spec 0015 Req 1); yılsız adres sunucunun "bu yıl"ını açar. */
export const TARGETS_PATH = '/hedefler';

/** Seçili yılın hedef tablosu (Req 1). */
export function targetsYearPath(year: number): string {
  return `${TARGETS_PATH}/${String(year)}`;
}

/** Ay (1–12) hedef paneli açık (Req 6). */
export function targetMonthPath(year: number, month: number): string {
  return `${targetsYearPath(year)}/ay/${String(month)}`;
}

/** Çeyrek (1–4) hedef paneli açık (Req 6). */
export function targetQuarterPath(year: number, quarter: number): string {
  return `${targetsYearPath(year)}/ceyrek/${String(quarter)}`;
}

/**
 * Ayarlar (spec 0038 Req 10; spec 0024 Req 1'in yerine geçer): `/ayarlar` role göre yönlenir — Sahip
 * Kullanıcılar'a, diğer roller E-posta özeti'ne.
 */
export const SETTINGS_PATH = '/ayarlar';
/** Ayarlar → Kullanıcılar (spec 0024; yalnız Sahip). */
export const USERS_PATH = `${SETTINGS_PATH}/kullanicilar`;
/** Ayarlar → E-posta özeti (spec 0038 Req 10; dört rol). */
export const WEEKLY_SUMMARY_PATH = `${SETTINGS_PATH}/eposta-ozeti`;

/** Rolün Ayarlar'da açılan sekmesi (spec 0038 Req 10). */
export function settingsPathFor(role: Role): string {
  return role === 'owner' ? USERS_PATH : WEEKLY_SUMMARY_PATH;
}

/**
 * Haftalık özeti kapatma sayfası (spec 0038 Req 11; oturumsuz): bağlantı fragment'ta (`/ozet-kapat#<token>`),
 * sunucuya adresle gitmez, istek gövdesiyle gider.
 */
export const UNSUBSCRIBE_PATH = '/ozet-kapat';

/** Davet sayfası (spec 0024 Req 4): bağlantı fragment'ta (`/davet#<token>`), sunucuya gitmez. */
export const INVITATION_PATH = '/davet';

/** Müşteri teklif sayfası (spec 0029 Req 4; oturumsuz): bağlantı fragment'ta (`/musteri-teklif#<token>`). */
export const SHARED_QUOTE_PATH = '/musteri-teklif';

/** Giderler ekranı (spec 0019 Req 1); aysız adres sunucunun "bu ay"ını açar. */
export const EXPENSES_PATH = '/giderler';

/** Seçili ayın giderleri (`YYYY-AA`). */
export function expensesMonthPath(period: string): string {
  return `${EXPENSES_PATH}/${period}`;
}

/** Yeni gider paneli açık. */
export function newExpensePath(period: string): string {
  return `${expensesMonthPath(period)}/yeni`;
}

/** Gider paneli açık. */
export function expensePath(period: string, id: string): string {
  return `${expensesMonthPath(period)}/${id}`;
}

/** Kategoriler paneli açık. */
export function expenseCategoriesPath(period: string): string {
  return `${expensesMonthPath(period)}/kategoriler`;
}

/** Giderler ekranında sağ panelde ne açık: yok, yeni gider, mevcut gider, kategoriler. */
export type ExpensePanelRoute =
  { kind: 'none' } | { kind: 'new' } | { kind: 'expense'; id: string } | { kind: 'categories' };

/** Hedefler ekranında sağ panelde ne açık: yok, bir ay, bir çeyrek. Yıl satırı seçilemez. */
export type TargetPanelRoute =
  { kind: 'none' } | { kind: 'month'; index: number } | { kind: 'quarter'; index: number };

/** Müşteriler sayfasında sağ panelde ne açık: yok, yeni kart, mevcut kart. */
export type CustomerPanelRoute = { kind: 'none' } | { kind: 'new' } | { kind: 'card'; id: string };

/** Teklifler sayfasında sağ panelde ne açık: yok, yeni teklif, mevcut teklif. */
export type QuotePanelRoute = { kind: 'none' } | { kind: 'new' } | { kind: 'quote'; id: string };

export type Route =
  | { name: 'login' }
  | { name: 'scorecard' }
  | { name: 'redirect'; to: string }
  | { name: 'quotes'; panel: QuotePanelRoute; customerId: string | undefined }
  | { name: 'customers'; panel: CustomerPanelRoute }
  | { name: 'revenue'; lineId: string | undefined; jobId: string | undefined }
  | { name: 'targets'; year: number | undefined; panel: TargetPanelRoute }
  | { name: 'expenses'; period: string | undefined; panel: ExpensePanelRoute }
  | { name: 'settings' }
  | { name: 'users' }
  | { name: 'weeklySummary' }
  | { name: 'unsubscribe' }
  | { name: 'invitation' }
  | { name: 'sharedQuote' }
  | { name: 'unknown' };

const YEAR = /^[1-9]\d{3}$/;
const MONTH_INDEX = /^(?:[1-9]|1[0-2])$/;
const QUARTER_INDEX = /^[1-4]$/;

/** `/hedefler/<yıl>[/ay/<n>|/ceyrek/<n>]`; yıl aralığının son sözü sunucuda (404). */
function matchTargets(rest: string): Route {
  const [year = '', kind, index = '', ...extra] = rest.split('/');
  if (!YEAR.test(year) || extra.length > 0) return { name: 'unknown' };
  const selected = Number(year);
  if (kind === undefined) return { name: 'targets', year: selected, panel: { kind: 'none' } };
  if (kind === 'ay' && MONTH_INDEX.test(index)) {
    return { name: 'targets', year: selected, panel: { kind: 'month', index: Number(index) } };
  }
  if (kind === 'ceyrek' && QUARTER_INDEX.test(index)) {
    return { name: 'targets', year: selected, panel: { kind: 'quarter', index: Number(index) } };
  }
  return { name: 'unknown' };
}

const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

export function matchRoute(pathname: string): Route {
  if (pathname === LOGIN_PATH) return { name: 'login' };
  if (pathname === INVITATION_PATH) return { name: 'invitation' };
  if (pathname === SHARED_QUOTE_PATH) return { name: 'sharedQuote' };
  if (pathname === UNSUBSCRIBE_PATH) return { name: 'unsubscribe' };
  if (pathname === SETTINGS_PATH) return { name: 'settings' };
  if (pathname === USERS_PATH) return { name: 'users' };
  if (pathname === WEEKLY_SUMMARY_PATH) return { name: 'weeklySummary' };
  if (pathname === '/') return { name: 'scorecard' };
  if (pathname === PIPELINE_PATH) return { name: 'redirect', to: QUOTES_PATH };
  if (pathname === QUOTES_PATH) {
    return { name: 'quotes', panel: { kind: 'none' }, customerId: undefined };
  }
  if (pathname === NEW_QUOTE_PATH) {
    return { name: 'quotes', panel: { kind: 'new' }, customerId: undefined };
  }
  if (pathname.startsWith(`${CUSTOMER_QUOTES_PATH}/`)) {
    const [customerId = '', rest, ...extra] = pathname
      .slice(CUSTOMER_QUOTES_PATH.length + 1)
      .split('/');
    if (UUID.test(customerId) && extra.length === 0) {
      if (rest === undefined) return { name: 'quotes', panel: { kind: 'none' }, customerId };
      if (rest === 'yeni') return { name: 'quotes', panel: { kind: 'new' }, customerId };
      if (UUID.test(rest))
        return { name: 'quotes', panel: { kind: 'quote', id: rest }, customerId };
    }
  }
  if (pathname.startsWith(`${QUOTES_PATH}/`)) {
    const id = pathname.slice(QUOTES_PATH.length + 1);
    if (UUID.test(id))
      return { name: 'quotes', panel: { kind: 'quote', id }, customerId: undefined };
  }
  if (pathname === CUSTOMERS_PATH) return { name: 'customers', panel: { kind: 'none' } };
  if (pathname === NEW_CUSTOMER_PATH) return { name: 'customers', panel: { kind: 'new' } };
  if (pathname.startsWith(`${CUSTOMERS_PATH}/`)) {
    const id = pathname.slice(CUSTOMERS_PATH.length + 1);
    if (UUID.test(id)) return { name: 'customers', panel: { kind: 'card', id } };
  }
  if (pathname === REVENUE_PATH) return { name: 'revenue', lineId: undefined, jobId: undefined };
  if (pathname.startsWith(`${REVENUE_JOBS_PATH}/`)) {
    const id = pathname.slice(REVENUE_JOBS_PATH.length + 1);
    if (UUID.test(id)) return { name: 'revenue', lineId: undefined, jobId: id };
  }
  if (pathname.startsWith(`${REVENUE_PATH}/`)) {
    const id = pathname.slice(REVENUE_PATH.length + 1);
    if (UUID.test(id)) return { name: 'revenue', lineId: id, jobId: undefined };
  }
  if (pathname === EXPENSES_PATH)
    return { name: 'expenses', period: undefined, panel: { kind: 'none' } };
  if (pathname.startsWith(`${EXPENSES_PATH}/`)) {
    const expenses = matchExpenses(pathname.slice(EXPENSES_PATH.length + 1));
    if (expenses !== undefined) return expenses;
  }
  if (pathname === TARGETS_PATH)
    return { name: 'targets', year: undefined, panel: { kind: 'none' } };
  if (pathname.startsWith(`${TARGETS_PATH}/`))
    return matchTargets(pathname.slice(TARGETS_PATH.length + 1));
  return { name: 'unknown' };
}

/**
 * Adreste taşınmayan gezinme durumu (`history.state`; plan 0037 R3): tarayıcı yenilemede korur,
 * paylaşılan adres taşımaz. `fromLineId`: iş panelini açan gelir planı satırı ("← Satıra dön").
 */
export interface NavigationState {
  fromLineId?: string;
}

export function navigate(
  to: string,
  options: { replace?: boolean; state?: NavigationState } = {},
): void {
  if (window.location.pathname === to || currentLocation() === to) return;
  const state = options.state ?? null;
  if (options.replace === true) window.history.replaceState(state, '', to);
  else window.history.pushState(state, '', to);
  window.dispatchEvent(new Event(NAVIGATE_EVENT));
}

export const LOGIN_PATH = '/login';

const RETURN_BASE = 'https://uygulama.invalid';

/**
 * Girişten sonra dönülecek adres (spec 0039 Req 8): yalnız uygulama içi, tek `/` ile başlayan yol (sorgu ve
 * fragment korunur). `//…`, ters bölü, denetim karakteri, şema ya da başka alan, `/login`'in kendisi ve
 * boş değer reddedilir → karne (`/`).
 */
export function safeReturnPath(raw: string | null | undefined): string {
  if (raw === null || raw === undefined || !raw.startsWith('/') || raw.startsWith('//')) return '/';
  // eslint-disable-next-line no-control-regex -- denetim karakterleri bilerek reddedilir
  if (/[\\\u0000-\u001f\u007f]/.test(raw)) return '/';
  let url: URL;
  try {
    url = new URL(raw, RETURN_BASE);
  } catch {
    return '/';
  }
  if (url.origin !== RETURN_BASE || url.pathname === LOGIN_PATH) return '/';
  return raw;
}

let returnPath: string | null = null;

/** Oturumsuz kişinin açmak istediği korunan adresi (yol + sorgu + fragment) bellekte tutar. */
export function rememberReturnPath(raw: string): void {
  returnPath = safeReturnPath(raw);
}

/** Dönüş adresini okur ve unutur; yoksa karne. */
export function takeReturnPath(): string {
  const value = returnPath ?? '/';
  returnPath = null;
  return value;
}

/** Dönüş adresini unutur (çıkış: sonraki giriş karneden başlar). */
export function forgetReturnPath(): void {
  returnPath = null;
}

/** Geçerli adres: yol + sorgu + fragment. */
export function currentLocation(): string {
  return `${window.location.pathname}${window.location.search}${window.location.hash}`;
}

function subscribe(onChange: () => void): () => void {
  window.addEventListener('popstate', onChange);
  window.addEventListener(NAVIGATE_EVENT, onChange);
  return () => {
    window.removeEventListener('popstate', onChange);
    window.removeEventListener(NAVIGATE_EVENT, onChange);
  };
}

export function usePathname(): string {
  return useSyncExternalStore(subscribe, () => window.location.pathname);
}

function readFromLineId(): string | undefined {
  const state: unknown = window.history.state;
  if (typeof state !== 'object' || state === null || !('fromLineId' in state)) return undefined;
  return typeof state.fromLineId === 'string' ? state.fromLineId : undefined;
}

/** Geçerli kaydın `history.state.fromLineId`'si (yoksa undefined). */
export function useFromLineId(): string | undefined {
  return useSyncExternalStore(subscribe, readFromLineId);
}

const PERIOD = /^\d{4}-(0[1-9]|1[0-2])$/;

/** `/giderler/<yyyy-aa>[/yeni|/kategoriler|/<id>]` (spec 0019). */
function matchExpenses(rest: string): Route | undefined {
  const [period = '', panel, ...extra] = rest.split('/');
  if (!PERIOD.test(period) || extra.length > 0) return undefined;
  if (panel === undefined) return { name: 'expenses', period, panel: { kind: 'none' } };
  if (panel === 'yeni') return { name: 'expenses', period, panel: { kind: 'new' } };
  if (panel === 'kategoriler') return { name: 'expenses', period, panel: { kind: 'categories' } };
  if (UUID.test(panel)) return { name: 'expenses', period, panel: { kind: 'expense', id: panel } };
  return undefined;
}
