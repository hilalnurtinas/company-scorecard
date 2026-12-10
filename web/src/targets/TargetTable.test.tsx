// Spec 0015 Req 2–4, AC-3 — elle çeyrek hedefinin notu tablo satırında (mockup #hedefler-dolu).
// Fark ve yönü sunucudan gelir; tablo yalnız biçimlendirir.
import { render, screen, within } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import type { TargetYear } from '../api/client';
import { YEAR_2026 } from '../test/targets';
import { manualQuarterNote, TargetTable } from './TargetTable';

const data = YEAR_2026 as unknown as TargetYear;

function renderTable(year: TargetYear = data) {
  render(<TargetTable data={year} selected={{ kind: 'none' }} onSelect={vi.fn()} />);
  return screen.getByRole('table', { name: `${String(year.year)} hedefleri` });
}

function cells(table: HTMLElement, period: string) {
  const header = within(table).getByRole('rowheader', { name: period });
  const row = header.closest('tr') as HTMLElement;
  return within(row)
    .getAllByRole('cell')
    .map((cell) => cell.textContent);
}

describe('TargetTable', () => {
  it('elle çeyrek hedefi ay toplamından yüksekken iken çeyrek satırı elle hedefi ve "ay toplamı … düşük" notunu gösterir', () => {
    const table = renderTable();

    expect(cells(table, '4. Çeyrek')).toEqual([
      '₺1.300.000Elle · ay toplamı ₺1.200.000 (₺100.000 düşük)',
      '₺385.000',
      '₺0',
    ]);
    expect(within(table).getByText('Elle · ay toplamı ₺1.200.000 (₺100.000 düşük)')).toHaveClass(
      'tg-warn',
    );
    // Elle hedefi olmayan çeyrek: not yok.
    expect(cells(table, '3. Çeyrek')).toEqual(['₺950.000', '₺220.000', '₺0']);
  });

  it.each([
    [
      'ay toplamı yüksek',
      { monthsTotal: '1400000', difference: '100000', differenceDirection: 'higher' },
      'Elle · ay toplamı ₺1.400.000 (₺100.000 yüksek)',
    ],
    ['eşit (fark yazılmaz)', { monthsTotal: '1300000' }, 'Elle · ay toplamı ₺1.300.000'],
    ['hiç ay hedefi yok', {}, 'Elle · ay hedefi yok'],
  ])('elle çeyrek hedefinde %s iken not "%s" olur', (_, fields, expected) => {
    expect(
      manualQuarterNote({
        quarter: 4,
        target: '1300000',
        manualTarget: '1300000',
        previousYearActual: '0',
        ...fields,
      } as Parameters<typeof manualQuarterNote>[0]),
    ).toBe(expected);
  });

  it('elle hedef yokken iken not yoktur', () => {
    expect(
      manualQuarterNote({
        quarter: 3,
        target: '950000',
        monthsTotal: '950000',
        previousYearActual: '0',
      }),
    ).toBeUndefined();
  });

  it('tabloda iken başlık ve sütunlar, 12 ay + 4 çeyrek + yıl satırı sırasıyla, hedefsiz dönem "—" ve kuruşsuz tutar gösterilir', () => {
    const table = renderTable();

    expect(
      within(table)
        .getAllByRole('columnheader')
        .map((th) => th.textContent),
    ).toEqual(['Dönem', 'Hedef', 'Gerçekleşme 2026', 'Gerçekleşme 2025']);
    expect(
      within(table)
        .getAllByRole('rowheader')
        .map((th) => th.textContent),
    ).toEqual([
      'Ocak 2026',
      'Şubat 2026',
      'Mart 2026',
      '1. Çeyrek',
      'Nisan 2026',
      'Mayıs 2026',
      'Haziran 2026',
      '2. Çeyrek',
      'Temmuz 2026',
      'Ağustos 2026',
      'Eylül 2026',
      '3. Çeyrek',
      'Ekim 2026',
      'Kasım 2026',
      'Aralık 2026',
      '4. Çeyrek',
      '2026 yılı',
    ]);
    expect(cells(table, 'Ocak 2026')).toEqual(['—', '₺0', '₺0']);
    expect(cells(table, 'Aralık 2026')).toEqual(['₺450.000', '₺135.000', '₺0']);
    expect(cells(table, '1. Çeyrek')).toEqual(['—', '₺0', '₺0']);
    expect(cells(table, '2026 yılı')).toEqual(['₺2.150.000', '₺605.000', '₺0']);
  });

  it('bu aydan sonraki ayda iken gerçekleşme "—" gösterilir (sunucu alanı göndermez)', () => {
    const future = {
      ...data,
      months: data.months.map(({ actual, ...month }) =>
        month.month === 12 || actual === undefined ? month : { ...month, actual },
      ),
    };
    const table = renderTable(future);

    expect(cells(table, 'Aralık 2026')).toEqual(['₺450.000', '—', '₺0']);
  });
});
