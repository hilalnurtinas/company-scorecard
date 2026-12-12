// Kahraman kartlarda kısaltılmış tutar — spec 0016 Req 6, plan R6, docs/process.md kontrol listesi
// madde 5. tr-TR compact para biçimi sembolü sona koyar (`4,5 Mn ₺`; docs/conventions.md, Known
// traps): sayı `style: 'decimal'` compact biçimle üretilir, `₺` önüne eklenir, en çok 1 ondalık.
// Sunucu tutarı kuruşsuz dize verir; önyüz tutarla aritmetik yapmaz, dize BigInt olarak biçimlenir.

import { formatAmountWhole } from '../quotes/formatAmount';

/** v1: kurumun para birimi sabit (BR-15). */
const CURRENCY = '₺';

const COMPACT = new Intl.NumberFormat('tr-TR', {
  style: 'decimal',
  notation: 'compact',
  maximumFractionDigits: 1,
});

const WHOLE = /^(-?)(\d+)$/;

/** Tipografik eksi (U+2212; spec 0020, mockup 0020): `−₺343 B`. */
const MINUS = '\u2212';

/**
 * "135000" → "₺135 B", "4500000" → "₺4,5 Mn"; küçük tutar olduğu gibi: "850" → "₺850"; negatif
 * "-343000" → "−₺343 B" (gelir − gider, spec 0020 CB-1).
 */
export function formatCompact(amountWhole: string): string {
  const match = WHOLE.exec(amountWhole.trim());
  if (match === null) return amountWhole;
  const sign = match[1] === '-' ? MINUS : '';
  return `${sign}${CURRENCY}${COMPACT.format(BigInt(match[2] ?? '0'))}`;
}

/** Tam tutar, negatifte tipografik eksiyle: "-26000" → "−₺26.000" (projeksiyonun Net sütunu). */
export function formatSignedWhole(amountWhole: string): string {
  const formatted = formatAmountWhole(amountWhole);
  return formatted.startsWith('-') ? `${MINUS}${formatted.slice(1)}` : formatted;
}
