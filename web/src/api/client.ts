// API'ye tek giriş noktası: contracts/openapi.json'dan üretilen tipler (schema.d.ts) + openapi-fetch.
// docs/architecture.md yasak bağımlılık 8 — elle yazılmış API tipi/istemcisi yok.
import createClient, { type Middleware } from 'openapi-fetch';
import { session, type RefreshResult } from '../session/session';
import type { components, paths } from './schema';

export type CurrentOrganization = components['schemas']['CurrentOrganizationResponse'];
export type Role = CurrentOrganization['role'];
export type Customer = components['schemas']['Customer'];
export type CustomerPage = components['schemas']['CustomerPage'];
export type CreateCustomerRequest = components['schemas']['CreateCustomerRequest'];
export type UpdateCustomerRequest = components['schemas']['UpdateCustomerRequest'];
export type Quote = components['schemas']['Quote'];
export type QuotePage = components['schemas']['QuotePage'];
export type CreateQuoteRequest = components['schemas']['CreateQuoteRequest'];
export type UpdateQuoteRequest = components['schemas']['UpdateQuoteRequest'];
export type QuoteSummary = components['schemas']['QuoteSummary'];
export type QuoteEvent = components['schemas']['QuoteEvent'];
export type QuoteRevision = components['schemas']['QuoteRevision'];
export type TransitionQuoteRequest = components['schemas']['TransitionQuoteRequest'];
export type LossReason = NonNullable<Quote['lossReason']>;
export type Job = components['schemas']['Job'];
export type RevenueLine = components['schemas']['RevenueLine'];
export type JobEndPreview = components['schemas']['JobEndPreview'];
export type AllocationPreview = components['schemas']['AllocationPreview'];
export type WinQuoteRequest = components['schemas']['WinQuoteRequest'];
/** Teklif listesinin durum süzgeci (`GET /api/quotes?status=`). */
export type QuoteStatusFilter = NonNullable<
  NonNullable<paths['/api/quotes']['get']['parameters']['query']>['status']
>;
export type RevenueLineItem = components['schemas']['RevenueLineItem'];
export type RevenueLinePage = components['schemas']['RevenueLinePage'];
export type CollectionSummary = components['schemas']['CollectionSummary'];
export type RevenueLineDetail = components['schemas']['RevenueLineDetail'];
export type RevenueLineEvent = components['schemas']['RevenueLineEvent'];
export type CollectRequest = components['schemas']['CollectRequest'];
export type CollectPreview = components['schemas']['CollectPreview'];
/** Gelir planı listesinin durum süzgeci (`GET /api/revenue-lines?status=`, spec 0012 Req 3). */
export type RevenueStatusFilter = NonNullable<
  NonNullable<paths['/api/revenue-lines']['get']['parameters']['query']>['status']
>;
export type TargetYear = components['schemas']['TargetYear'];
export type TargetMonth = components['schemas']['TargetMonth'];
export type TargetQuarter = components['schemas']['TargetQuarter'];
export type TargetTotal = components['schemas']['TargetTotal'];
export type TargetDetail = components['schemas']['TargetDetail'];
export type TargetHistoryEntry = components['schemas']['TargetHistoryEntry'];
export type SetTargetRequest = components['schemas']['SetTargetRequest'];
/** Hedefin kapsamı: ay ya da elle çeyrek hedefi (spec 0015). */
export type TargetScope = TargetDetail['scope'];
export type Assignee = components['schemas']['Assignee'];
export type UserListItem = components['schemas']['UserListItem'];
export type InvitationLink = components['schemas']['InvitationLink'];
export type InvitationInfo = components['schemas']['InvitationInfo'];
export type SharedQuote = components['schemas']['SharedQuote'];
export type ExpenseMonth = components['schemas']['ExpenseMonth'];
export type Expense = components['schemas']['Expense'];
export type ExpenseSuggestion = components['schemas']['ExpenseSuggestion'];
export type ExpenseRecurrence = components['schemas']['ExpenseRecurrence'];
export type ExpenseCategory = components['schemas']['ExpenseCategory'];
export type ProblemDetails = components['schemas']['ProblemDetails'];
export type CustomerImportPreview = components['schemas']['CustomerImportPreview'];
export type CustomerImportResult = components['schemas']['CustomerImportResult'];
export type ImportCellError = components['schemas']['ImportCellError'];
export type QuoteImportPreview = components['schemas']['QuoteImportPreview'];
export type QuoteImportResult = components['schemas']['QuoteImportResult'];
export type ExpenseImportPreview = components['schemas']['ExpenseImportPreview'];

const SESSION_EXPIRED_CODE = 'auth.session_expired';

/**
 * Oturumsuz uçlar (sözleşmede `bearer` güvenliği yok): oturum uçları ile davet, müşteri teklif bağlantısı ve
 * haftalık özet kapatma. Bunların 401'i oturumla ilgili değildir — yenileme tetiklemez, oturuma dokunmaz (G4).
 */
const ANONYMOUS_PATH_PREFIXES = [
  '/api/auth/',
  '/api/invitations/',
  '/api/shared-quotes/',
  '/api/weekly-summary/unsubscribe',
];
const AUTH_PATH_PREFIX = '/api/auth/';

export function isAnonymousPath(schemaPath: string): boolean {
  return ANONYMOUS_PATH_PREFIXES.some((prefix) => schemaPath.startsWith(prefix));
}

async function problemCode(response: Response): Promise<unknown> {
  return response
    .clone()
    .json()
    .then((body: unknown) =>
      typeof body === 'object' && body !== null && 'code' in body ? body.code : undefined,
    )
    .catch(() => undefined);
}

/** Kimlikli isteğin tekrarı için gönderilmeden önce alınan kopyası (gövde akışı bir kez okunur). */
const retryCopies = new WeakMap<Request, Request>();

/**
 * Oturum token'ını ekler. Kimlikli bir uç 401 döndürürse oturumu bir kez yeniler ve isteği bir kez tekrarlar
 * (spec 0039 Req 4c); yenileme başarısızsa ya da tekrar yine 401 alırsa oturum sona erer (giriş ekranı
 * "Oturumunuz sona erdi."). `auth.session_expired` (spec 0024 Req 8: rol/erişim değişti) yenilenmeden sona erer.
 */
const sessionMiddleware: Middleware = {
  onRequest({ request, schemaPath }) {
    const current = session.get();
    if (current !== null && !schemaPath.startsWith(AUTH_PATH_PREFIX)) {
      request.headers.set('Authorization', `Bearer ${current.accessToken}`);
      if (!isAnonymousPath(schemaPath)) retryCopies.set(request, request.clone());
    }
    return request;
  },
  async onResponse({ request, response, schemaPath }) {
    if (response.status !== 401 || isAnonymousPath(schemaPath)) return response;
    const copy = retryCopies.get(request);
    retryCopies.delete(request);
    if (copy === undefined) {
      // Oturumsuz gönderilmiş kimlikli istek: yenilenecek oturum yok.
      session.clear();
      return response;
    }
    if ((await problemCode(response)) === SESSION_EXPIRED_CODE) {
      session.expire();
      return response;
    }
    const used = request.headers.get('Authorization')?.replace(/^Bearer /, '');
    const refreshed = await session.refresh(used);
    if (!refreshed.ok) {
      // Çıkış sürerken gelen 401 oturumu "sona erdi" yapmaz.
      if (refreshed.reason !== 'ended') session.expire();
      return response;
    }
    copy.headers.set('Authorization', `Bearer ${refreshed.session.accessToken}`);
    const retried = await fetch(copy);
    if (retried.status === 401) session.expire();
    return retried;
  },
};

const configuredBase = import.meta.env.VITE_API_BASE_URL;

export const api = createClient<paths>({
  baseUrl:
    configuredBase !== undefined && configuredBase !== '' ? configuredBase : window.location.origin,
  // Yenileme cookie'si (HttpOnly, Path=/api/auth) aynı kökene gider; JS onu okumaz.
  credentials: 'same-origin',
  // Global fetch her çağrıda okunur (testler fetch'i stub'lar).
  fetch: (request) => fetch(request),
});
api.use(sessionMiddleware);

/** `POST /api/auth/refresh` (gövdesiz; cookie tarayıcıca gönderilir) → yeni erişim token'ı. */
async function requestRefresh(): Promise<RefreshResult> {
  try {
    const { data, response } = await api.POST('/api/auth/refresh');
    if (data !== undefined) {
      const expiresAt = Date.parse(data.expiresAt);
      const accessToken: unknown = data.accessToken;
      if (typeof accessToken !== 'string' || accessToken === '' || Number.isNaN(expiresAt)) {
        return { ok: false, reason: 'unavailable' };
      }
      return { ok: true, session: { accessToken, expiresAt } };
    }
    return { ok: false, reason: response.status === 401 ? 'invalid' : 'unavailable' };
  } catch {
    return { ok: false, reason: 'unavailable' };
  }
}

/** `POST /api/auth/logout`: sunucu zinciri iptal eder ve cookie'yi siler. Hata çağırana bırakılır. */
async function requestLogout(): Promise<void> {
  await api.POST('/api/auth/logout');
}

session.useTransport({ refresh: requestRefresh, logout: requestLogout });
