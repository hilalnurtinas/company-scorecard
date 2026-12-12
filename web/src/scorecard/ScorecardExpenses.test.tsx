import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { SCORECARD_FILLED } from '../test/scorecard';
import { ScorecardExpenses } from './ScorecardExpenses';

function rows(): string[][] {
  const table = screen.getByRole('table', { name: 'Bu ayın gider dağılımı' });
  return within(table)
    .getAllByRole('row')
    .map((row) => Array.from(row.querySelectorAll('th, td'), (cell) => cell.textContent));
}

// Spec 0020 CB-2 — mockup 0020 #karne-dolu, #karne-gider-yok.
describe('ScorecardExpenses', () => {
  it('bu ayın giderleri varken iken kategori, tam tutar ve pay sunucunun sırasıyla görünür', () => {
    render(<ScorecardExpenses expenses={SCORECARD_FILLED.expenses} month="2026-12" />);

    expect(screen.getByRole('heading', { name: 'Gider dağılımı · Aralık' })).toBeInTheDocument();
    expect(rows()).toEqual([
      ['Kategori', 'Tutar', 'Pay'],
      ['Personel', '₺310.000', '%64'],
      ['Taşeron / dış hizmet', '₺92.000', '%19'],
      ['Ofis ve operasyon', '₺46.000', '%9'],
      ['Pazarlama', '₺30.000', '%6'],
    ]);
    expect(screen.queryByText('Bu ay gider yok.')).not.toBeInTheDocument();
  });

  it('bu ay gider yokken iken "Bu ay gider yok." ve bu ayın Giderler ekranına bağlantı gösterir', async () => {
    window.history.pushState({}, '', '/');
    render(<ScorecardExpenses expenses={[]} month="2026-12" />);

    expect(screen.getByText('Bu ay gider yok.')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
    const link = screen.getByRole('link', { name: 'Giderlere git' });
    expect(link).toHaveAttribute('href', '/giderler/2026-12');

    await userEvent.click(link);
    expect(window.location.pathname).toBe('/giderler/2026-12');
  });
});
