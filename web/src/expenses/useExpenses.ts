// Gider API kancaları — spec 0019. Toplamlar, paylar, öneriler ve geçmiş ay bilgisi sunucuda
// hesaplanır; önyüz yalnız gösterir (yasak 7). Tutar ve tarih girişini sunucu doğrular: alan
// mesajları 400 `errors`'tan gelir.
import { useCallback, useEffect, useState } from 'react';
import {
  api,
  type Expense,
  type ExpenseCategory,
  type ExpenseMonth,
  type ExpenseRecurrence,
  type ProblemDetails,
} from '../api/client';

export type ExpenseMonthState =
  | { status: 'loading' }
  | { status: 'error' }
  | { status: 'not-found' }
  | { status: 'ready'; requested: string | undefined; data: ExpenseMonth };

function isMonth(data: ExpenseMonth | undefined): data is ExpenseMonth {
  return (
    data !== undefined &&
    typeof data.period === 'string' &&
    Array.isArray(data.expenses) &&
    Array.isArray(data.suggestions) &&
    Array.isArray(data.byCategory) &&
    Array.isArray(data.categories)
  );
}

/**
 * GET /api/expenses?period= — ayın giderleri (Req 1–3, 7). Ay yoksa sunucunun bu ayı. İlk
 * yüklemede ve "Yeniden dene"de iskelet; kayıttan sonraki yenilemede önceki liste ekranda kalır.
 */
export function useExpenseMonth(period: string | undefined, reloadKey: number) {
  const [attempt, setAttempt] = useState(0);
  const [state, setState] = useState<ExpenseMonthState>({ status: 'loading' });

  useEffect(() => {
    let active = true;
    api
      .GET('/api/expenses', { params: { query: period === undefined ? {} : { period } } })
      .then(({ data, response }) => {
        if (!active) return;
        if (isMonth(data)) setState({ status: 'ready', requested: period, data });
        else setState({ status: response.status === 404 ? 'not-found' : 'error' });
      })
      .catch(() => {
        if (active) setState({ status: 'error' });
      });
    return () => {
      active = false;
    };
  }, [period, reloadKey, attempt]);

  const retry = useCallback(() => {
    setState({ status: 'loading' });
    setAttempt((n) => n + 1);
  }, []);

  return { state, retry };
}

export const FORBIDDEN_MESSAGE = 'Bu işlem için yetkiniz yok.';
export const CONFLICT_MESSAGE = 'Bu gider siz düzenlerken değişti. Değişiklik kaydedilmedi.';
export const SAVE_ERROR_MESSAGE = 'Gider kaydedilemedi. Bağlantınızı kontrol edip tekrar deneyin.';

export type Outcome<T> =
  | { kind: 'ok'; value: T }
  /** 400: alan anahtarı (küçük harf: date, categoryId, amount, description, endPeriod, name) → mesajlar. */
  | { kind: 'invalid'; fields: Record<string, string[]>; other: string[] }
  /** 409 (kod ve sunucunun mesajı) ya da 404 (kayıt bu arada silindi). */
  | { kind: 'conflict'; code: string | undefined; message: string }
  | { kind: 'error' };

async function outcome<T>(
  request: Promise<{ data?: T; error?: unknown; response: Response }>,
  valid: (data: T) => boolean,
): Promise<Outcome<T>> {
  try {
    const result = await request;
    const { data, response } = result;
    const error = result.error as ProblemDetails | undefined;
    if (response.status === 204) return { kind: 'ok', value: undefined as T };
    if (data !== undefined) return valid(data) ? { kind: 'ok', value: data } : { kind: 'error' };
    if (response.status === 400 && error?.errors !== undefined) {
      const fields: Record<string, string[]> = {};
      for (const [key, messages] of Object.entries(error.errors)) {
        const field = key.replace(/^\$\./, '');
        const name = field.charAt(0).toLowerCase() + field.slice(1);
        fields[name] = [...new Set([...(fields[name] ?? []), ...messages])];
      }
      return { kind: 'invalid', fields, other: [] };
    }
    if (response.status === 403) return { kind: 'invalid', fields: {}, other: [FORBIDDEN_MESSAGE] };
    if (response.status === 409 || response.status === 404) {
      return { kind: 'conflict', code: error?.code, message: error?.title ?? CONFLICT_MESSAGE };
    }
    return { kind: 'error' };
  } catch {
    return { kind: 'error' };
  }
}

/** Tanımsız alanları atar (`exactOptionalPropertyTypes`): boş alanın mesajını sunucu verir. */
function compact<T extends Record<string, unknown>>(
  value: T,
): { [K in keyof T]?: Exclude<T[K], undefined> } {
  return Object.fromEntries(Object.entries(value).filter(([, v]) => v !== undefined)) as {
    [K in keyof T]?: Exclude<T[K], undefined>;
  };
}

const isExpense = (e: Expense) => typeof e.id === 'string' && typeof e.version === 'number';
const isRecurrence = (r: ExpenseRecurrence) => typeof r.id === 'string';
const isCategory = (c: ExpenseCategory) => typeof c.id === 'string';
const always = () => true;

export type ExpenseFields = {
  date: string | undefined;
  categoryId: string | undefined;
  amount: string;
  description: string;
};

/** POST — gider ekle (Req 4, 6); "Her ay tekrarla" ve bitiş ayı yalnız yeni giderde. */
export function createExpense(
  fields: ExpenseFields,
  repeatMonthly: boolean,
  endPeriod: string | undefined,
) {
  return outcome(
    api.POST('/api/expenses', {
      body: compact({
        ...fields,
        repeatMonthly,
        endPeriod: repeatMonthly ? endPeriod : undefined,
      }),
    }),
    isExpense,
  );
}

/** PUT — gideri değiştir (Req 4); `version` panelin açıldığı andaki sürüm (Req 11). */
export function updateExpense(id: string, fields: ExpenseFields, version: number) {
  return outcome(
    api.PUT('/api/expenses/{id}', {
      params: { path: { id } },
      body: { ...compact(fields), version },
    }),
    isExpense,
  );
}

/** DELETE — gideri sil (Req 4). */
export function deleteExpense(id: string, version: number) {
  return outcome(
    api.DELETE('/api/expenses/{id}', { params: { path: { id }, query: { version } } }),
    always,
  );
}

/** POST — öneriyi onayla (Req 7). */
export function confirmSuggestion(recurrenceId: string, period: string) {
  return outcome(
    api.POST('/api/expense-recurrences/{id}/periods/{period}/confirm', {
      params: { path: { id: recurrenceId, period } },
    }),
    isExpense,
  );
}

/** POST — öneriyi bu ay atla (Req 7). */
export function skipSuggestion(recurrenceId: string, period: string) {
  return outcome(
    api.POST('/api/expense-recurrences/{id}/periods/{period}/skip', {
      params: { path: { id: recurrenceId, period } },
    }),
    always,
  );
}

/** GET — tekrar kuralı (Req 8). */
export function getRecurrence(id: string) {
  return outcome(
    api.GET('/api/expense-recurrences/{id}', { params: { path: { id } } }),
    isRecurrence,
  );
}

/** PUT — tekrarı düzenle (Req 8): yalnız onaylanmamış önerilere uygulanır. */
export function updateRecurrence(
  id: string,
  fields: {
    categoryId: string | undefined;
    amount: string;
    description: string;
    endPeriod: string | undefined;
  },
  version: number,
) {
  return outcome(
    api.PUT('/api/expense-recurrences/{id}', {
      params: { path: { id } },
      body: { ...compact(fields), version },
    }),
    isRecurrence,
  );
}

/** POST — tekrarı bitir (Req 8): verilen ay son aydır. */
export function endRecurrence(id: string, period: string, version: number) {
  return outcome(
    api.POST('/api/expense-recurrences/{id}/end', {
      params: { path: { id } },
      body: { period, version },
    }),
    isRecurrence,
  );
}

/** GET — kategoriler ve kullanım sayıları (Req 5). */
export function listCategories() {
  return outcome(
    api
      .GET('/api/expense-categories')
      .then((result) =>
        result.data === undefined
          ? { error: result.error, response: result.response }
          : { data: result.data.categories, response: result.response },
      ),
    (data: ExpenseCategory[]) => Array.isArray(data),
  );
}

export function createCategory(name: string) {
  return outcome(api.POST('/api/expense-categories', { body: { name } }), isCategory);
}

export function renameCategory(id: string, name: string) {
  return outcome(
    api.PUT('/api/expense-categories/{id}', { params: { path: { id } }, body: { name } }),
    isCategory,
  );
}

export function deleteCategory(id: string) {
  return outcome(api.DELETE('/api/expense-categories/{id}', { params: { path: { id } } }), always);
}
