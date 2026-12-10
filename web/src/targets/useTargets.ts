// Hedef API kancaları — spec 0015. Roll-up (çeyrek ve yıl hedefi), elle çeyrek farkı ve yönü,
// gerçekleşme ve geçmiş dönem bilgisi sunucuda hesaplanır; önyüz yalnız gösterir ve biçimlendirir
// (docs/architecture.md, yasak 7). Tutar girişini de sunucu ayrıştırır (plan 0015 R8): önyüz
// yazılan metni olduğu gibi gönderir, mesajlar 400 `errors.amount`'tan gelir.
import { useCallback, useEffect, useState } from 'react';
import {
  api,
  type ProblemDetails,
  type TargetDetail,
  type TargetScope,
  type TargetYear,
} from '../api/client';

export type TargetYearState =
  | { status: 'loading' }
  | { status: 'error' }
  | { status: 'not-found' }
  /** `requested`: istenen yıl (yok = sunucunun bu yılı); ekran eski yılın tablosunu göstermez. */
  | { status: 'ready'; requested: number | undefined; data: TargetYear };

function isTargetYear(data: TargetYear | undefined): data is TargetYear {
  // Sözleşme dışı gövde (ör. vekil sunucunun sayfası) hata sayılır; ekran çökmez.
  return (
    data !== undefined &&
    typeof data.year === 'number' &&
    Array.isArray(data.selectableYears) &&
    Array.isArray(data.months) &&
    Array.isArray(data.quarters) &&
    typeof data.total === 'object'
  );
}

/**
 * GET /api/targets?year= — yılın tablosu (Req 1–5). `year` yoksa sunucu "bu yıl"ı (kurumun saat
 * dilimi) döner. İlk yüklemede ve "Yeniden dene"de iskelet; yıl değişirken ve kaydetmeden sonraki
 * yenilemede önceki tablo ekranda kalır (ekran, istenen yıl gelene kadar iskelet gösterir). 404 =
 * yıl seçilebilir aralığın dışında (Req 1).
 */
export function useTargetYear(year: number | undefined, reloadKey: number) {
  const [attempt, setAttempt] = useState(0);
  const [state, setState] = useState<TargetYearState>({ status: 'loading' });

  useEffect(() => {
    let active = true;
    api
      .GET('/api/targets', { params: { query: year === undefined ? {} : { year } } })
      .then(({ data, response }) => {
        if (!active) return;
        if (isTargetYear(data)) setState({ status: 'ready', requested: year, data });
        else setState({ status: response.status === 404 ? 'not-found' : 'error' });
      })
      .catch(() => {
        if (active) setState({ status: 'error' });
      });
    return () => {
      active = false;
    };
  }, [year, reloadKey, attempt]);

  const retry = useCallback(() => {
    setState({ status: 'loading' });
    setAttempt((n) => n + 1);
  }, []);

  return { state, retry };
}

/** Panelde açık dönem: yıl, kapsam (ay ya da çeyrek) ve sıra (ay 1–12, çeyrek 1–4). */
export interface TargetPeriod {
  year: number;
  scope: TargetScope;
  index: number;
}

export type TargetDetailState =
  | { status: 'loading' }
  | { status: 'error' }
  | { status: 'not-found' }
  | { status: 'ready'; detail: TargetDetail };

function isDetail(data: TargetDetail | undefined): data is TargetDetail {
  return (
    data !== undefined &&
    typeof data.year === 'number' &&
    typeof data.index === 'number' &&
    typeof data.pastPeriod === 'boolean' &&
    Array.isArray(data.history)
  );
}

function getDetail({ year, scope, index }: TargetPeriod) {
  return scope === 'month'
    ? api.GET('/api/targets/{year}/months/{month}', { params: { path: { year, month: index } } })
    : api.GET('/api/targets/{year}/quarters/{quarter}', {
        params: { path: { year, quarter: index } },
      });
}

/** GET ay ya da çeyrek ayrıntısı + tarihçe (Req 6, 8). 404 = yıl ya da dönem aralık dışında. */
export function useTargetDetail(period: TargetPeriod) {
  const { year, scope, index } = period;
  const [attempt, setAttempt] = useState(0);
  const [state, setState] = useState<TargetDetailState>({ status: 'loading' });

  useEffect(() => {
    let active = true;
    getDetail({ year, scope, index })
      .then(({ data, response }) => {
        if (!active) return;
        if (isDetail(data)) setState({ status: 'ready', detail: data });
        else setState({ status: response.status === 404 ? 'not-found' : 'error' });
      })
      .catch(() => {
        if (active) setState({ status: 'error' });
      });
    return () => {
      active = false;
    };
  }, [year, scope, index, attempt]);

  /** Ayrıntıyı sunucudan yeniden yükler (çakışmada "Hedefi yeniden aç", hatada "Yeniden dene"). */
  const reload = useCallback(() => {
    setState({ status: 'loading' });
    setAttempt((n) => n + 1);
  }, []);

  /** Kaydedilen hedefi (sunucu yanıtı) gösterir; yeni istek atmaz. */
  const replace = useCallback((detail: TargetDetail) => {
    setState({ status: 'ready', detail });
  }, []);

  return { state, reload, replace };
}

/** 403: rol hedef değiştiremez (Finans, Satış, Görüntüleyici; Req 12) — bağlantı hatası değildir. */
export const FORBIDDEN_MESSAGE = 'Bu işlem için yetkiniz yok.';

export type TargetOutcome =
  | { kind: 'ok'; detail: TargetDetail }
  /** 400: `amount` alanının mesajları alan yanında, diğerleri (ve 403) uyarıda. */
  | { kind: 'invalid'; amount: string[]; other: string[] }
  /** 409 `target.concurrency_conflict` ya da 404 (hedef bu arada kaldırıldı): Req 11. */
  | { kind: 'conflict' }
  /** Ağ hatası, 5xx, okunamayan yanıt. */
  | { kind: 'error' };

const CONFLICT_CODE = 'target.concurrency_conflict';

async function outcome(
  request: Promise<{ data?: TargetDetail; error?: unknown; response: Response }>,
): Promise<TargetOutcome> {
  try {
    const result = await request;
    const { data, response } = result;
    // Gövde okunamazsa (vekil sayfası, boş yanıt) hata nesnesi olmayabilir.
    const error = result.error as ProblemDetails | undefined;
    if (data !== undefined)
      return isDetail(data) ? { kind: 'ok', detail: data } : { kind: 'error' };
    if (response.status === 400 && error?.errors !== undefined) {
      const amount: string[] = [];
      const other: string[] = [];
      for (const [key, messages] of Object.entries(error.errors)) {
        // Sunucunun alan anahtarı: "amount", "Amount" ya da "$.amount".
        if (key.replace(/^\$\./, '').toLowerCase() === 'amount') amount.push(...messages);
        else other.push(...messages);
      }
      return { kind: 'invalid', amount: [...new Set(amount)], other: [...new Set(other)] };
    }
    if (response.status === 403) return { kind: 'invalid', amount: [], other: [FORBIDDEN_MESSAGE] };
    if (response.status === 404 || (response.status === 409 && error?.code === CONFLICT_CODE)) {
      return { kind: 'conflict' };
    }
    return { kind: 'error' };
  } catch {
    return { kind: 'error' };
  }
}

/**
 * PUT — hedefi koy ya da değiştir (yalnız Sahip; Req 7). `amount` kullanıcının yazdığı metindir
 * (`450.000`, `450000`; boş da gönderilir — mesajı sunucu verir); `version` var olan hedefin
 * sürümüdür, ilk kez konan hedefte yoktur. Aynı değer sunucuda değişiklik sayılmaz.
 */
export function saveTarget(
  { year, scope, index }: TargetPeriod,
  amount: string,
  version: number | undefined,
): Promise<TargetOutcome> {
  const body = version === undefined ? { amount } : { amount, version };
  return outcome(
    scope === 'month'
      ? api.PUT('/api/targets/{year}/months/{month}', {
          params: { path: { year, month: index } },
          body,
        })
      : api.PUT('/api/targets/{year}/quarters/{quarter}', {
          params: { path: { year, quarter: index } },
          body,
        }),
  );
}

/** DELETE — hedefi (çeyrekte elle hedefi) kaldır (yalnız Sahip; Req 7, plan A-1). Onay istemez. */
export function removeTarget(
  { year, scope, index }: TargetPeriod,
  version: number,
): Promise<TargetOutcome> {
  return outcome(
    scope === 'month'
      ? api.DELETE('/api/targets/{year}/months/{month}', {
          params: { path: { year, month: index }, query: { version } },
        })
      : api.DELETE('/api/targets/{year}/quarters/{quarter}', {
          params: { path: { year, quarter: index }, query: { version } },
        }),
  );
}
