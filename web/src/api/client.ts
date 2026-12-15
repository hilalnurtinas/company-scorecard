// API'ye tek giriş noktası: contracts/openapi.json'dan üretilen tipler (schema.d.ts) + openapi-fetch.
// docs/architecture.md yasak bağımlılık 8 — elle yazılmış API tipi/istemcisi yok.
import createClient, { type Middleware } from 'openapi-fetch';
import { session } from '../session/session';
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

const LOGIN_PATH = '/api/auth/login';
const SESSION_EXPIRED_CODE = 'auth.session_expired';

/** Oturum token'ını ekler; giriş dışındaki her 401'de oturumu düşürür (SessionGuard → giriş). */
const sessionMiddleware: Middleware = {
  onRequest({ request, schemaPath }) {
    const current = session.get();
    if (current !== null && schemaPath !== LOGIN_PATH) {
      request.headers.set('Authorization', `Bearer ${current.accessToken}`);
    }
    return request;
  },
  async onResponse({ response, schemaPath }) {
    if (response.status !== 401 || schemaPath === LOGIN_PATH) return response;
    // Spec 0024 Req 8: rol değiştiyse ya da erişim kapandıysa giriş ekranı nedenini söyler.
    const code = await response
      .clone()
      .json()
      .then((body: unknown) =>
        typeof body === 'object' && body !== null && 'code' in body ? body.code : undefined,
      )
      .catch(() => undefined);
    if (code === SESSION_EXPIRED_CODE) session.expire();
    else session.clear();
    return response;
  },
};

const configuredBase = import.meta.env.VITE_API_BASE_URL;

export const api = createClient<paths>({
  baseUrl:
    configuredBase !== undefined && configuredBase !== '' ? configuredBase : window.location.origin,
  // Global fetch her çağrıda okunur (testler fetch'i stub'lar).
  fetch: (request) => fetch(request),
});
api.use(sessionMiddleware);
