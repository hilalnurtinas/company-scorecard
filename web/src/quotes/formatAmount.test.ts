import { describe, expect, it } from 'vitest';
import {
  formatAmountFull,
  formatAmountWhole,
  formatDate,
  formatPeriod,
  toAmountInput,
  todayInOrganization,
} from './formatAmount';

describe('formatAmount', () => {
  it.each([
    ['1250001', '₺1.250.001'],
    ['1250000', '₺1.250.000'],
    ['999999999999', '₺999.999.999.999'],
    ['1000000000000', '₺1.000.000.000.000'],
    ['1000', '₺1.000'],
    ['395000', '₺395.000'],
    ['1', '₺1'],
  ])('kuruşsuz tutar "%s" iken listede %s gösterilir', (amountWhole, expected) => {
    expect(formatAmountWhole(amountWhole)).toBe(expected);
  });

  it('JS number sınırını aşan tutar iken hassasiyet kaybı olmadan gruplar', () => {
    // 2^53'ten büyük: number'a çevrilse son haneler bozulurdu.
    expect(formatAmountWhole('9007199254740993')).toBe('₺9.007.199.254.740.993');
    expect(toAmountInput('999999999999.99')).toBe('999.999.999.999,99');
  });

  it.each([
    ['1250000.50', '1.250.000,50'],
    ['1250000.5', '1.250.000,50'],
    ['1250000', '1.250.000,00'],
    ['0.01', '0,01'],
    ['86500.00', '86.500,00'],
  ])('tam tutar "%s" iken formda %s olur', (amount, expected) => {
    expect(toAmountInput(amount)).toBe(expected);
  });

  it('tam tutar iken salt okunur panelde ₺ ve kuruşla gösterilir', () => {
    expect(formatAmountFull('1250000.50')).toBe('₺1.250.000,50');
    expect(formatAmountFull('1250000')).toBe('₺1.250.000,00');
  });

  it('beklenmeyen biçim iken değeri olduğu gibi bırakır (tahmin etmez)', () => {
    expect(formatAmountWhole('1,250,000')).toBe('1,250,000');
    expect(toAmountInput('abc')).toBe('abc');
  });

  it('ISO gün iken gg.aa.yyyy gösterir', () => {
    expect(formatDate('2026-12-06')).toBe('06.12.2026');
    expect(formatDate('2027-01-05')).toBe('05.01.2027');
  });

  it("İstanbul'da gece yarısından sonra iken bugün yeni gündür", () => {
    expect(todayInOrganization(new Date('2026-12-06T21:30:00Z'))).toBe('2026-12-07');
    expect(todayInOrganization(new Date('2026-12-06T20:59:00Z'))).toBe('2026-12-06');
  });

  it('ay dönemi iken Türkçe ay adı ve yıl gösterir; tanınmayan değeri olduğu gibi bırakır', () => {
    expect(formatPeriod('2026-12')).toBe('Aralık 2026');
    expect(formatPeriod('2027-01')).toBe('Ocak 2027');
    expect(formatPeriod('2027-02')).toBe('Şubat 2027');
    expect(formatPeriod('2026-1')).toBe('2026-1');
  });
});
