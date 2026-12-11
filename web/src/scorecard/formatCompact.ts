// Kahraman kartlarda kısaltılmış tutar — spec 0016 Req 6, plan R6, docs/process.md kontrol listesi
// madde 5. tr-TR compact para biçimi sembolü sona koyar (`4,5 Mn ₺`; docs/conventions.md, Known
// traps): sayı `style: 'decimal'` compact biçimle üretilir, `₺` önüne eklenir, en çok 1 ondalık.
// Sunucu tutarı kuruşsuz dize verir; önyüz tutarla aritmetik yapmaz, dize BigInt olarak biçimlenir.

/** v1: kurumun para birimi sabit (BR-15). */
const CURRENCY = '₺';

const COMPACT = new Intl.NumberFormat('tr-TR', {
  style: 'decimal',
  notation: 'compact',
  maximumFractionDigits: 1,
});

const WHOLE = /^(-?)(\d+)$/;

/** "135000" → "₺135 B", "4500000" → "₺4,5 Mn"; küçük tutar olduğu gibi: "850" → "₺850". */
export function formatCompact(amountWhole: string): string {
  const match = WHOLE.exec(amountWhole.trim());
  if (match === null) return amountWhole;
  return `${match[1] ?? ''}${CURRENCY}${COMPACT.format(BigInt(match[2] ?? '0'))}`;
}
