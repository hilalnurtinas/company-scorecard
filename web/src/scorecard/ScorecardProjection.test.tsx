import { render, screen, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { SCORECARD_EMPTY } from '../test/scorecard';
import { ScorecardProjection } from './ScorecardProjection';
import type { ScorecardProjectionMonth } from './useScorecard';

const NOTE =
  'Planlı gelir: dönemi o ay olan, henüz tahsil edilmemiş gelir planı satırları. Planlı gider: o aya girilmiş giderler ve tekrarlı giderler.';

const PROJECTION: ScorecardProjectionMonth[] = [
  {
    period: '2027-01',
    targetWhole: '500000',
    plannedWhole: '420000',
    differenceWhole: '80000',
    differenceDirection: 'short',
    plannedExpenseWhole: '372500',
    netWhole: '47500',
  },
  {
    period: '2027-02',
    targetWhole: '500000',
    plannedWhole: '520000',
    differenceWhole: '20000',
    differenceDirection: 'over',
    plannedExpenseWhole: '520000',
    netWhole: '0',
  },
  {
    period: '2027-03',
    targetWhole: '500000',
    plannedWhole: '500000',
    differenceWhole: '0',
    differenceDirection: 'equal',
    plannedExpenseWhole: '662500',
    netWhole: '-162500',
  },
];

function rows(): string[][] {
  const table = screen.getByRole('table', {
    name: 'İleri 3 ay: hedef, planlı gelir ve planlı gider',
  });
  return within(table)
    .getAllByRole('row')
    .slice(1)
    .map((row) => Array.from(row.querySelectorAll('th, td'), (cell) => cell.textContent));
}

describe('ScorecardProjection', () => {
  it('sunucunun fark ve yönüyle iken "eksik", "fazla" ve "Hedefe eşit" yazar; tutarlar tam', () => {
    render(<ScorecardProjection projection={PROJECTION} />);

    expect(screen.getByRole('heading', { name: 'İleri 3 ay · projeksiyon' })).toBeInTheDocument();
    const table = screen.getByRole('table', {
      name: 'İleri 3 ay: hedef, planlı gelir ve planlı gider',
    });
    expect(
      within(table)
        .getAllByRole('columnheader')
        .map((th) => th.textContent),
    ).toEqual(['Dönem', 'Hedef', 'Planlı gelir', 'Fark', 'Planlı gider', 'Net']);
    for (const th of within(table).getAllByRole('columnheader')) {
      expect(th).toHaveAttribute('scope', 'col');
    }
    expect(rows()).toEqual([
      ['Ocak 2027', '₺500.000', '₺420.000', '₺80.000 eksik', '₺372.500', '₺47.500'],
      ['Şubat 2027', '₺500.000', '₺520.000', '₺20.000 fazla', '₺520.000', '₺0'],
      // Spec 0020 CB-3: negatif net tipografik eksiyle (U+2212).
      ['Mart 2027', '₺500.000', '₺500.000', 'Hedefe eşit', '₺662.500', '−₺162.500'],
    ]);
    expect(screen.getByText(NOTE)).toBeInTheDocument();
  });

  it('hedefsiz ayda iken hedef ve fark "—", planlı gelir tam tutarla yazılır', () => {
    render(
      <ScorecardProjection
        projection={[
          {
            period: '2027-01',
            plannedWhole: '210000',
            plannedExpenseWhole: '0',
            netWhole: '210000',
          },
          ...SCORECARD_EMPTY.projection.slice(1),
        ]}
      />,
    );

    expect(rows()).toEqual([
      ['Ocak 2027', '—', '₺210.000', '—', '₺0', '₺210.000'],
      ['Şubat 2027', '—', '₺0', '—', '₺0', '₺0'],
      ['Mart 2027', '—', '₺0', '—', '₺0', '₺0'],
    ]);
  });
});
