// Spec 0019 Req 8 (kural özeti "Ocak 2026'dan"; review round 1 L-4) ve ay gezinmesi.
import { describe, expect, it } from 'vitest';
import { formatPeriodFrom, periodsBetween, shiftPeriod, toIsoDate, yearAblative } from './format';

describe('expenses/format', () => {
  it('yılın ayrılma hâli eki iken son okunan sözcüğe uyar', () => {
    expect(formatPeriodFrom('2026-01')).toBe("Ocak 2026'dan");
    expect(
      [
        2020, 2021, 2023, 2024, 2025, 2026, 2027, 2028, 2029, 2030, 2040, 2060, 2070, 2090, 2000,
      ].map(yearAblative),
    ).toEqual([
      "'den",
      "'den",
      "'ten",
      "'ten",
      "'ten",
      "'dan",
      "'den",
      "'den",
      "'dan",
      "'dan",
      "'tan",
      "'tan",
      "'ten",
      "'dan",
      "'den",
    ]);
  });

  it('ay gezinmesi ve tarih çevirisi iken yıl sınırı ve geçersiz tarih doğru', () => {
    expect(shiftPeriod('2026-12', 1)).toBe('2027-01');
    expect(shiftPeriod('2026-01', -1)).toBe('2025-12');
    expect(periodsBetween('2026-11', '2027-02')).toEqual([
      '2026-11',
      '2026-12',
      '2027-01',
      '2027-02',
    ]);
    expect(toIsoDate('3.12.2026')).toBe('2026-12-03');
    expect(toIsoDate('31.02.2026')).toBeUndefined();
    expect(toIsoDate('2026-12-03')).toBeUndefined();
  });
});
