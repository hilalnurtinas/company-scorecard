// Hedef ekranının gösterim yardımcıları — spec 0015 Req 2, BR-15. Tutarlar sunucudan dize gelir;
// önyüz tutarla aritmetik yapmaz, JS `number`'a çevirmez (docs/conventions.md, Known traps):
// yalnız gruplar ve sembol ekler. Dönem adları sunucunun verdiği yıl ve sıradan biçimlenir.
import { formatAmountFull, formatAmountWhole, formatPeriod } from '../quotes/formatAmount';

const WHOLE = /^\d+$/;
const ZERO_FRACTION = /^(\d+)\.0+$/;

/**
 * Kuruşsuz tam tutar: "450000" → "₺450.000". Sunucu kuruşlu bir değer gönderirse (sözleşme
 * kuruşsuz der) önyüz yuvarlamaz: kuruş sıfırsa atılır, değilse kuruşlu gösterilir.
 */
export function formatTargetAmount(amount: string): string {
  const zero = ZERO_FRACTION.exec(amount);
  if (zero !== null) return formatAmountWhole(zero[1] ?? amount);
  return WHOLE.test(amount) ? formatAmountWhole(amount) : formatAmountFull(amount);
}

/** Hedef alanının başlangıç değeri (sembolsüz, bin ayraçlı): "450000" → "450.000". */
export function toTargetInput(amount: string): string {
  return formatTargetAmount(amount).replace('₺', '');
}

/** Ay dönemi: (2026, 11) → "Kasım 2026". */
export function monthLabel(year: number, month: number): string {
  return formatPeriod(`${String(year)}-${String(month).padStart(2, '0')}`);
}

/** Çeyrek satırı: 4 → "4. Çeyrek". */
export function quarterLabel(quarter: number): string {
  return `${String(quarter)}. Çeyrek`;
}

/** Yıl satırı: 2026 → "2026 yılı". */
export function yearLabel(year: number): string {
  return `${String(year)} yılı`;
}
