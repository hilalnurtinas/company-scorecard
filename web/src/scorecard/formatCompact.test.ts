import { describe, expect, it } from 'vitest';
import { formatCompact, formatSignedWhole } from './formatCompact';

// Plan R6: Node tam ICU ile tr-TR compact biçimi sabitlenir; ICU farkı sessiz geçmez, kırmızı olur.
// Sayı ile kısaltma arasındaki boşluk ICU'nun bölünmez boşluğudur (U+00A0).
const NBSP = ' ';

describe('formatCompact', () => {
  it.each([
    ['135000', `₺135${NBSP}B`],
    ['4500000', `₺4,5${NBSP}Mn`],
    ['612000', `₺612${NBSP}B`],
    ['450000', `₺450${NBSP}B`],
    ['0', '₺0'],
    ['850', '₺850'],
  ])('tutar %s iken %s yazar (sembol önde, en çok 1 ondalık)', (amount, expected) => {
    expect(formatCompact(amount)).toBe(expected);
  });

  // Spec 0020 CB-1, CB-3: negatif tutar tipografik eksiyle (U+2212), ASCII tire değil.
  it('negatif tutar geldiğinde iken tipografik eksiyle yazar', () => {
    expect(formatCompact('-343000')).toBe(`\u2212₺343${NBSP}B`);
    expect(formatSignedWhole('-162500')).toBe('\u2212₺162.500');
    expect(formatSignedWhole('47500')).toBe('₺47.500');
  });

  it('sayı olmayan dize geldiğinde iken dizeyi olduğu gibi döner', () => {
    expect(formatCompact('—')).toBe('—');
  });
});
