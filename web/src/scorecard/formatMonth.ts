// Karnede ay adları — yalnız gösterim. Dönemler (`YYYY-AA`) sunucudan gelir; dönem aritmetiği yok.

const LONG = new Intl.DateTimeFormat('tr-TR', { timeZone: 'UTC', month: 'long' });
const SHORT = new Intl.DateTimeFormat('tr-TR', { timeZone: 'UTC', month: 'short' });

function toDate(period: string): Date | undefined {
  const match = /^(\d{4})-(\d{2})$/.exec(period);
  if (match === null) return undefined;
  const date = new Date(Date.UTC(Number(match[1]), Number(match[2]) - 1, 1));
  return Number.isNaN(date.getTime()) ? undefined : date;
}

/** "2026-11" → "Kasım". */
export function formatMonthName(period: string): string {
  const date = toDate(period);
  return date === undefined ? period : LONG.format(date);
}

/** "2026-11" → "Kas" (grafiğin ay ekseni). */
export function formatMonthShort(period: string): string {
  const date = toDate(period);
  return date === undefined ? period : SHORT.format(date);
}
