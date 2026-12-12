// Gider gösterimi — spec 0019. Tutarlar, toplamlar ve paylar sunucudan gelir (yasak 7); burada
// yalnız biçimlenir. Ay gezinmesi `YYYY-AA` dizesi üzerinde yapılır; seçilebilir aralığı sunucu verir.
import { formatPeriod } from '../quotes/formatAmount';

export {
  formatAmountFull,
  formatAmountWhole,
  formatDate,
  formatPeriod,
  toAmountInput,
} from '../quotes/formatAmount';

/** "2026-12" + 1 → "2027-01". Yalnız gezinme içindir; aralık denetimi sunucuda. */
export function shiftPeriod(period: string, months: number): string {
  const [year = 0, month = 1] = period.split('-').map(Number);
  const index = year * 12 + (month - 1) + months;
  const y = Math.floor(index / 12);
  const m = (index % 12) + 1;
  return `${String(y)}-${String(m).padStart(2, '0')}`;
}

/** Bir aralıktaki aylar (dahil), eskiden yeniye. */
export function periodsBetween(from: string, to: string): string[] {
  const result: string[] = [];
  for (let p = from; p <= to; p = shiftPeriod(p, 1)) result.push(p);
  return result;
}

/** "03.12.2026" → "2026-12-03"; geçersiz metin → undefined (sunucu "Tarih seçin." der). */
export function toIsoDate(text: string): string | undefined {
  const match = /^(\d{1,2})\.(\d{1,2})\.(\d{4})$/.exec(text.trim());
  if (match === null) return undefined;
  const [, d = '', m = '', y = ''] = match;
  const iso = `${y}-${m.padStart(2, '0')}-${d.padStart(2, '0')}`;
  const date = new Date(`${iso}T00:00:00Z`);
  return Number.isNaN(date.getTime()) || date.toISOString().slice(0, 10) !== iso ? undefined : iso;
}

/** ISO gün → `YYYY-AA`. */
export function periodOf(isoDate: string): string {
  return isoDate.slice(0, 7);
}

/**
 * Yılın ayrılma hâli eki: 2026 → "'dan", 2027 → "'den", 2023 → "'ten" (son okunan sözcüğün ünlüsü ve
 * sertliği). Yalnız 2000–2099 aralığı (seçilebilir aylar) için.
 */
export function yearAblative(year: number): string {
  const ones = ["'den", "'den", "'den", "'ten", "'ten", "'ten", "'dan", "'den", "'den", "'dan"];
  const tens = ["'den", "'dan", "'den", "'dan", "'tan", "'den", "'tan", "'ten", "'den", "'dan"];
  const last = year % 10;
  if (last !== 0) return ones[last] ?? "'den";
  const ten = Math.floor(year / 10) % 10;
  if (ten !== 0) return tens[ten] ?? "'den";
  return "'den";
}

/** "2026-01" → "Ocak 2026'dan". */
export function formatPeriodFrom(period: string): string {
  return `${formatPeriod(period)}${yearAblative(Number(period.slice(0, 4)))}`;
}
