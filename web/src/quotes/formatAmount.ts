// Tutar ve tarih gösterimi — spec 0006 Req 3, plan R3.
// Sunucu tutarı dize olarak verir (`amount` = "1250000.50", `amountWhole` = "1250001"). Önyüz
// tutarla aritmetik yapmaz ve tutarı JS `number`'a çevirmez (docs/conventions.md, Known traps):
// tam sayı kısmı BigInt olarak `Intl.NumberFormat('tr-TR')` ile gruplanır, kuruş dizeden eklenir.

/** v1: kurumun para birimi sabit (BR-15). */
const CURRENCY = '₺';

const GROUPING = new Intl.NumberFormat('tr-TR', { useGrouping: true });

const DECIMAL = /^(-?)(\d+)(?:\.(\d+))?$/;

function parts(value: string): { sign: string; whole: string; fraction: string } | undefined {
  const match = DECIMAL.exec(value.trim());
  if (match === null) return undefined;
  return { sign: match[1] ?? '', whole: match[2] ?? '0', fraction: match[3] ?? '' };
}

function group(whole: string): string {
  return GROUPING.format(BigInt(whole));
}

/** Listede kuruşsuz tutar: "1250001" → "₺1.250.001" (yuvarlama sunucuda yapılmıştır). */
export function formatAmountWhole(amountWhole: string): string {
  const p = parts(amountWhole);
  if (p === undefined) return amountWhole;
  return `${p.sign}${CURRENCY}${group(p.whole)}`;
}

function withKurus(whole: string, fraction: string): string {
  return `${group(whole)},${fraction.padEnd(2, '0')}`;
}

/** tr-TR kuruşlu sayı (sembolsüz): "1250000.5" → "1.250.000,50". Form alanının değeri. */
export function toAmountInput(amount: string): string {
  const p = parts(amount);
  if (p === undefined) return amount;
  return `${p.sign}${withKurus(p.whole, p.fraction)}`;
}

/** Salt okunur panelde kuruşlu tam tutar: "1250000.50" → "₺1.250.000,50". */
export function formatAmountFull(amount: string): string {
  const p = parts(amount);
  if (p === undefined) return amount;
  return `${p.sign}${CURRENCY}${withKurus(p.whole, p.fraction)}`;
}

/** ISO tarih (gün) → "06.12.2026". Saat dilimi dönüşümü yok: tarih sunucudan gün olarak gelir. */
export function formatDate(isoDate: string): string {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(isoDate);
  if (match === null) return isoDate;
  return `${match[3] ?? ''}.${match[2] ?? ''}.${match[1] ?? ''}`;
}

/** Kurumun (v1: Europe/Istanbul) bugünü, ISO gün olarak — form ön dolgusu için; son söz sunucuda. */
export function todayInOrganization(now: Date = new Date()): string {
  return new Intl.DateTimeFormat('en-CA', {
    timeZone: 'Europe/Istanbul',
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
  }).format(now);
}

const MONTH = new Intl.DateTimeFormat('tr-TR', { timeZone: 'UTC', month: 'long', year: 'numeric' });

/**
 * Ay dönemi (`YYYY-AA`) → "Aralık 2026" (spec 0011, gelir planı). Yalnız gösterim: dönem
 * aritmetiği yok, dönemler sunucudan gelir.
 */
export function formatPeriod(period: string): string {
  const match = /^(\d{4})-(\d{2})$/.exec(period);
  if (match === null) return period;
  const date = new Date(Date.UTC(Number(match[1]), Number(match[2]) - 1, 1));
  return Number.isNaN(date.getTime()) ? period : MONTH.format(date);
}
