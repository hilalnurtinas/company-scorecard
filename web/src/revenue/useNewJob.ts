// Teklifsiz doğrudan sözleşmeyle iş açma — spec 0036 Req 3, 5–7. Önizleme ve kayıt sunucuda
// (`POST /api/jobs/preview`, `POST /api/jobs`); satırlar, toplam ve sözleşme tutarı sunucudan gelir,
// önyüz tutarla hesap yapmaz (docs/architecture.md, yasak 7). Doğrulamanın son sözü sunucuda.
import { api, type ProblemDetails } from '../api/client';
import type { components } from '../api/schema';
import { winErrors, type WinField, type WinParams } from '../quotes/useQuotes';
import type { AllocationOutcome } from '../quotes/WinWizard';

export type CreatedDirectJob = components['schemas']['CreatedDirectJob'];

/** Adım 1'in alanları (`date` dağıtım alanlarıyla ortaktır). */
export type NewJobStepOneField = 'customerId' | 'subject' | 'date' | 'amount';
export type NewJobField = NewJobStepOneField | WinField;
export type NewJobFieldErrors = Partial<Record<NewJobField, string[]>>;

const STEP_ONE_EXTRA = ['customerId', 'subject', 'amount'] as const;

/** Önizleme isteği: sözleşme tarihi, tutar ve dağıtım girdileri (müşteri ve konu yok). */
export type NewJobPreviewParams = WinParams & { amount: string };
export type NewJobRequest = NewJobPreviewParams & { customerId: string; subject: string };

/**
 * Sunucunun `errors` haritası → sihirbaz alanları ("CustomerId", "$.subject", "Amount",
 * "StartPeriod", "Lines[0].Amount"; büyük/küçük harf duyarsız) ve alana bağlanmayan mesajlar.
 */
export function newJobErrors(errors: Record<string, string[]>): {
  fields: NewJobFieldErrors;
  other: string[];
} {
  const fields: NewJobFieldErrors = {};
  const rest: Record<string, string[]> = {};
  for (const [key, messages] of Object.entries(errors)) {
    const lower = key.replace(/^\$\./, '').toLowerCase();
    const field = STEP_ONE_EXTRA.find((name) => name.toLowerCase() === lower);
    if (field === undefined) rest[key] = messages;
    else fields[field] = [...new Set([...(fields[field] ?? []), ...messages])];
  }
  const allocation = winErrors(rest);
  return { fields: { ...allocation.fields, ...fields }, other: allocation.other };
}

async function outcomeOf<T>(
  request: Promise<{ data?: T; error?: ProblemDetails; response: Response }>,
  valid: (data: T) => boolean,
): Promise<AllocationOutcome<T>> {
  try {
    const { data, error, response } = await request;
    if (data !== undefined) return valid(data) ? { kind: 'ok', data } : { kind: 'error' };
    if (response.status === 400 && error?.errors !== undefined) {
      return { kind: 'invalid', ...newJobErrors(error.errors) };
    }
    // 403 (rol), 404 (müşteri yok ya da başka kurumun), 5xx: kayıt yapılmadı; sihirbaz açık kalır.
    return { kind: 'error' };
  } catch {
    // Ağ hatası, okunamayan yanıt.
    return { kind: 'error' };
  }
}

/** POST /api/jobs/preview — oluşacak gelir planı (Req 5); hiçbir şey yazmaz. */
export function previewDirectJob(params: NewJobPreviewParams): Promise<AllocationOutcome> {
  return outcomeOf(
    api.POST('/api/jobs/preview', { body: params }),
    (data) =>
      Array.isArray(data.lines) &&
      typeof data.total === 'string' &&
      typeof data.contractAmount === 'string',
  );
}

/** POST /api/jobs — iş, satırlar ve olay tek işlemde yazılır (Req 6). */
export function createDirectJob(body: NewJobRequest): Promise<AllocationOutcome<CreatedDirectJob>> {
  return outcomeOf(
    api.POST('/api/jobs', { body }),
    (data) => typeof data.number === 'string' && typeof data.firstLineId === 'string',
  );
}

export const CUSTOMER_REQUIRED_MESSAGE = 'Müşteri seçin.';
export const SUBJECT_REQUIRED_MESSAGE = 'Konu zorunludur.';
export const SUBJECT_MAX_LENGTH = 200;
export const SUBJECT_TOO_LONG_MESSAGE = `Konu en çok ${SUBJECT_MAX_LENGTH} karakter olabilir.`;
export const DATE_REQUIRED_MESSAGE = 'Sözleşme tarihi zorunludur.';
export const DATE_FUTURE_MESSAGE = 'Sözleşme tarihi bugünden ileri olamaz.';
export const DATE_TOO_OLD_MESSAGE = 'Sözleşme tarihi en fazla 24 ay geriye gidebilir.';
export const AMOUNT_REQUIRED_MESSAGE = 'Tutar zorunludur.';

/** Sözleşme tarihi en çok bu kadar takvim ayı geri gidebilir (Req 3). */
const CONTRACT_DATE_MONTHS = 24;

/**
 * Sözleşme tarihinin alt sınırı: bugünden 24 takvim ayı geri; ayda o gün yoksa ayın son günü
 * (29.02.2028 → 28.02.2026). Yalnız gün aritmetiği (tutar değil); son söz sunucuda.
 */
export function contractDateFloor(today: string): string {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(today);
  if (match === null) return today;
  const year = Number(match[1]) - CONTRACT_DATE_MONTHS / 12;
  const month = Number(match[2]);
  const lastDay = new Date(Date.UTC(year, month, 0)).getUTCDate();
  const day = Math.min(Number(match[3]), lastDay);
  return `${String(year).padStart(4, '0')}-${match[2] ?? ''}-${String(day).padStart(2, '0')}`;
}

/** Konu kuralı (teklif konusuyla aynı): kırpılır, ardışık boşluklar teke iner. */
export function normalizeSubject(subject: string): string {
  return subject.trim().replace(/\s+/g, ' ');
}

export interface StepOneValues {
  customerId: string | undefined;
  subject: string;
  date: string;
  amount: string;
}

/**
 * Adım 1'in istemci denetimi (Req 3): müşteri, konu, tarih sınırları ve boş tutar. Tutarın biçim ve
 * sınır kuralları sunucuda ("Devam" önizlemesi); önyüz tutarı sayıya çevirmez (Known traps).
 */
export function validateStepOne(values: StepOneValues, today: string): NewJobFieldErrors {
  const errors: NewJobFieldErrors = {};
  if (values.customerId === undefined) errors.customerId = [CUSTOMER_REQUIRED_MESSAGE];
  const subject = normalizeSubject(values.subject);
  if (subject === '') errors.subject = [SUBJECT_REQUIRED_MESSAGE];
  else if (subject.length > SUBJECT_MAX_LENGTH) errors.subject = [SUBJECT_TOO_LONG_MESSAGE];
  // ISO günleri metin olarak sıralanır.
  if (values.date === '') errors.date = [DATE_REQUIRED_MESSAGE];
  else if (values.date > today) errors.date = [DATE_FUTURE_MESSAGE];
  else if (values.date < contractDateFloor(today)) errors.date = [DATE_TOO_OLD_MESSAGE];
  if (values.amount.trim() === '') errors.amount = [AMOUNT_REQUIRED_MESSAGE];
  return errors;
}
