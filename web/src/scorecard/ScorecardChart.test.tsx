import { render, screen, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { SCORECARD_EMPTY, SCORECARD_FILLED, SCORECARD_NO_TARGET } from '../test/scorecard';
import { barHeightPercent, chartScale, ScorecardChart } from './ScorecardChart';

const NOTE =
  'Kasım: geçmiş ay düzeltmesi yapıldı (tahsilat, hedef ya da gider). Ayrıntı olay kaydında.';

function rows(): string[][] {
  const table = screen.getByRole('table', { name: 'Son 6 ay hedef ve gerçekleşme' });
  return within(table)
    .getAllByRole('row')
    .slice(1)
    .map((row) => Array.from(row.querySelectorAll('th, td'), (cell) => cell.textContent));
}

describe('ScorecardChart', () => {
  it('dolu karnede iken figure başlıklıdır ve metin tablosu Temmuz–Aralık 2026 değerlerini eskiden yeniye tam tutarla verir', () => {
    render(<ScorecardChart months={SCORECARD_FILLED.months} currentMonth="2026-12" />);

    expect(
      screen.getByRole('figure', { name: 'Son 6 ay · hedef ve gerçekleşme' }),
    ).toBeInTheDocument();
    expect(rows()).toEqual([
      ['Temmuz 2026', '₺300.000', '₺0', ''],
      ['Ağustos 2026', '₺300.000', '₺40.000', ''],
      ['Eylül 2026', '₺350.000', '₺180.000', ''],
      ['Ekim 2026', '₺350.000', '₺0', ''],
      ['Kasım 2026', '₺400.000', '₺250.000', 'Geçmiş ay değişti'],
      ['Aralık 2026', '₺450.000', '₺135.000', ''],
    ]);
    const legend = screen.getByRole('figure').querySelector('figcaption');
    expect(legend).not.toBeNull();
    expect(within(legend as HTMLElement).getByText('Hedef')).toBeInTheDocument();
    expect(within(legend as HTMLElement).getByText('Gerçekleşme')).toBeInTheDocument();
    // Bu ay vurgulanır.
    expect(screen.getAllByTestId('chart-month')[5]).toHaveClass('is-now');
    expect(screen.getAllByTestId('chart-month')[4]).not.toHaveClass('is-now');
  });

  it('geçmiş ay işaretli ay varken iken yalnız o ayın altında "Geçmiş ay değişti" etiketi ve grafiğin altında not çıkar', () => {
    render(<ScorecardChart months={SCORECARD_FILLED.months} currentMonth="2026-12" />);

    expect(screen.getByText(NOTE)).toBeInTheDocument();
    // Etiket görünür eksende bir kez (yalnız Kasım), metin tablosunda Kasım satırında bir kez.
    expect(screen.getAllByText('Geçmiş ay değişti')).toHaveLength(2);
    expect(rows().filter((row) => row[3] === 'Geçmiş ay değişti')).toHaveLength(1);
  });

  it('işaretli ay yokken iken etiket ve not çıkmaz', () => {
    render(<ScorecardChart months={SCORECARD_EMPTY.months} currentMonth="2026-12" />);

    expect(screen.queryByText('Geçmiş ay değişti')).not.toBeInTheDocument();
    expect(screen.queryByText(/geçmiş ay düzeltmesi/)).not.toBeInTheDocument();
  });

  it('hedefsiz ayda iken hedef çubuğu çizilmez ve metin tablosunda hedef "—" olur', () => {
    render(<ScorecardChart months={SCORECARD_NO_TARGET.months} currentMonth="2026-12" />);

    const december = screen.getAllByTestId('chart-month')[5];
    expect(december?.querySelector('[data-testid="bar-target"]')).toBeNull();
    expect(december?.querySelector('[data-testid="bar-actual"]')).not.toBeNull();
    expect(rows()[5]).toEqual(['Aralık 2026', '—', '₺135.000', '']);
    expect(screen.getAllByTestId('bar-target')).toHaveLength(5);
  });

  it('boş karnede iken altı ay sıfır gerçekleşme ve hedefsiz çizilir', () => {
    render(<ScorecardChart months={SCORECARD_EMPTY.months} currentMonth="2026-12" />);

    expect(rows()).toHaveLength(6);
    expect(rows().every((row) => row[1] === '—' && row[2] === '₺0')).toBe(true);
    expect(screen.queryAllByTestId('bar-target')).toHaveLength(0);
    expect(screen.getAllByTestId('bar-actual')).toHaveLength(6);
  });

  // Plan R8: yükseklik görsel bir ölçektir (değer ÷ penceredeki en büyük), iş hesabı değil; sıfır
  // değer boş çubuk olarak görünür.
  it('çubuk ölçeğinde iken en büyük değer %100, sıfır %1 ve hepsi sıfırken %1 olur', () => {
    const max = chartScale(SCORECARD_FILLED.months);
    expect(max).toBe(450000);
    expect(barHeightPercent('450000', max)).toBe(100);
    expect(barHeightPercent('135000', max)).toBe(30);
    expect(barHeightPercent('0', max)).toBe(1);
    expect(barHeightPercent('0', chartScale(SCORECARD_EMPTY.months))).toBe(1);
  });
});
