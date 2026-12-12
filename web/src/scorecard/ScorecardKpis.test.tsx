import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import {
  SCORECARD_EMPTY,
  SCORECARD_EXCEEDED,
  SCORECARD_FILLED,
  SCORECARD_NO_EXPENSES,
  SCORECARD_NO_TARGET,
} from '../test/scorecard';
import { ScorecardKpis } from './ScorecardKpis';
import type { Scorecard } from './useScorecard';

// Metin eşleştirmede boşluklar normalleşir: ICU'nun bölünmez boşluğu (`₺135 B`) düz boşlukla bulunur.

function card(title: string): HTMLElement {
  return screen.getByRole('region', { name: title });
}

describe('ScorecardKpis', () => {
  it('bu ayın hedefi varken iken gerçekleşmeyi, hedefi, %30 çubuğu ve kalanı kısaltılmış gösterir', () => {
    render(<ScorecardKpis scorecard={SCORECARD_FILLED} />);

    const target = card('Hedef → gerçekleşme');
    expect(target).toHaveTextContent('Hedef → gerçekleşme · Aralık');
    expect(within(target).getByText('₺135 B')).toBeInTheDocument();
    expect(within(target).getByText('/ ₺450 B hedef')).toBeInTheDocument();
    const bar = within(target).getByRole('progressbar', { name: 'Bu ayın hedefine ilerleme' });
    expect(bar).toHaveAttribute('aria-valuenow', '30');
    expect(bar).toHaveAttribute('aria-valuemax', '100');
    expect(within(target).getByText('%30 · kalan ₺315 B')).toBeInTheDocument();
    expect(within(target).queryByRole('link')).not.toBeInTheDocument();
    expect(screen.getAllByRole('region')).toHaveLength(4);
  });

  it('hedef aşıldığında iken "%112 · hedef ₺54 B aşıldı" yazar ve çubuk %100\'de durur', () => {
    render(<ScorecardKpis scorecard={SCORECARD_EXCEEDED} />);

    const target = card('Hedef → gerçekleşme');
    expect(within(target).getByText('₺504 B')).toBeInTheDocument();
    expect(within(target).getByText('%112 · hedef ₺54 B aşıldı')).toBeInTheDocument();
    expect(within(target).getByRole('progressbar')).toHaveAttribute('aria-valuenow', '100');
    expect(target).not.toHaveTextContent('kalan');
  });

  it('bu ayın hedefi yokken iken gerçekleşmeyi, "Bu ay için hedef yok" ve Hedefler bağlantısını gösterir; çubuk ve oran yoktur', async () => {
    render(<ScorecardKpis scorecard={SCORECARD_NO_TARGET} />);

    const target = card('Hedef → gerçekleşme');
    expect(within(target).getByText('₺135 B')).toBeInTheDocument();
    expect(within(target).getByText('Bu ay için hedef yok')).toBeInTheDocument();
    expect(within(target).queryByRole('progressbar')).not.toBeInTheDocument();
    expect(target).not.toHaveTextContent('%');
    const link = within(target).getByRole('link', { name: 'Hedeflere git' });
    expect(link).toHaveAttribute('href', '/hedefler');

    await userEvent.setup().click(link);
    expect(window.location.pathname).toBe('/hedefler');
  });

  it('açık teklif ve geciken tahsilat varken iken toplamı kısaltılmış, adet ve ortalama yaşı, tehlike rengini ve Gelir planı bağlantısını gösterir', async () => {
    render(<ScorecardKpis scorecard={SCORECARD_FILLED} />);

    const pipeline = card('Açık teklif hattı');
    expect(within(pipeline).getByText('₺4,5 Mn')).toBeInTheDocument();
    expect(within(pipeline).getByText('12 teklif · ort. 18 gün')).toBeInTheDocument();

    const overdue = card('Geciken tahsilat');
    expect(within(overdue).getByText('₺612 B')).toBeInTheDocument();
    expect(within(overdue).getByText('7 satır gecikti')).toBeInTheDocument();
    expect(overdue).toHaveClass('sk-kpi-danger');
    const link = within(overdue).getByRole('link', { name: 'Gelir planında gör' });
    expect(link).toHaveAttribute('href', '/is-ve-gelir-plani');

    await userEvent.setup().click(link);
    expect(window.location.pathname).toBe('/is-ve-gelir-plani');
  });

  it('açık teklif ve geciken tahsilat yokken iken "₺0", "Açık teklif yok" ve "Geciken tahsilat yok" gösterir; bağlantı ve tehlike rengi yoktur', () => {
    const zero: Scorecard = {
      ...SCORECARD_EXCEEDED,
      pipeline: { openTotalWhole: '0', openCount: 0 },
    };
    render(<ScorecardKpis scorecard={zero} />);

    const pipeline = card('Açık teklif hattı');
    expect(within(pipeline).getByText('₺0')).toBeInTheDocument();
    expect(within(pipeline).getByText('Açık teklif yok')).toBeInTheDocument();

    const overdue = card('Geciken tahsilat');
    expect(within(overdue).getByText('₺0')).toBeInTheDocument();
    expect(within(overdue).getByText('Geciken tahsilat yok')).toBeInTheDocument();
    expect(within(overdue).queryByRole('link')).not.toBeInTheDocument();
    expect(overdue).not.toHaveClass('sk-kpi-danger');
  });

  // Spec 0020 CB-1 (0016 Req 4 / AC-4'ün yerine): değer sunucunun neti, altında gelir ve gider.
  it.each([
    ['gider gelirden fazla', SCORECARD_FILLED, '−₺343 B', 'Gelir ₺135 B · Gider ₺478 B', true],
    ['hedef aşıldı', SCORECARD_EXCEEDED, '₺26 B', 'Gelir ₺504 B · Gider ₺478 B', false],
    ['bu ay gider yok', SCORECARD_NO_EXPENSES, '₺135 B', 'Gelir ₺135 B · Gider ₺0', false],
  ])(
    'gelir − gider kartında %s iken değer net, altında gelir ve gider; negatif net tehlike rengi',
    (_, scorecard, value, meta, negative) => {
      render(<ScorecardKpis scorecard={scorecard} />);

      const incomeCard = card('Bu ay gelir − gider');
      expect(within(incomeCard).getByText(value)).toHaveClass('sk-kpi-value');
      expect(within(incomeCard).getByText(meta)).toBeInTheDocument();
      expect(incomeCard.classList.contains('kc-kpi-negative')).toBe(negative);
      expect(within(incomeCard).queryByText('—')).not.toBeInTheDocument();
    },
  );

  // Review 1 L-1: yalnız gider girilmiş kurumda karne boş sayılır; negatif net yine tehlike rengindedir.
  it('karne boş ama gider girilmişken iken negatif net tehlike renginde görünür', () => {
    render(
      <ScorecardKpis
        scorecard={{
          ...SCORECARD_EMPTY,
          income: {
            incomeWhole: '0',
            expenseWhole: '46000',
            netWhole: '-46000',
            hasExpenses: true,
          },
        }}
      />,
    );

    const incomeCard = card('Bu ay gelir − gider');
    expect(within(incomeCard).getByText('−₺46 B')).toBeInTheDocument();
    expect(incomeCard).toHaveClass('kpi-ghost', 'kc-kpi-negative');
  });

  it('bu ay gider yokken iken kartta "Bu ay gider girilmedi." yazar; gider varken yazmaz', () => {
    const { unmount } = render(<ScorecardKpis scorecard={SCORECARD_NO_EXPENSES} />);
    expect(
      within(card('Bu ay gelir − gider')).getByText('Bu ay gider girilmedi.'),
    ).toBeInTheDocument();
    unmount();

    render(<ScorecardKpis scorecard={SCORECARD_FILLED} />);
    expect(screen.queryByText('Bu ay gider girilmedi.')).not.toBeInTheDocument();
  });

  it('karne boşken iken kartlar sıfır değerleriyle ve hedef yok durumuyla durur', () => {
    render(<ScorecardKpis scorecard={SCORECARD_EMPTY} />);

    const target = card('Hedef → gerçekleşme');
    expect(within(target).getByText('₺0')).toBeInTheDocument();
    expect(within(target).getByText('Bu ay için hedef yok')).toBeInTheDocument();
    expect(within(target).getByRole('link', { name: 'Hedeflere git' })).toBeInTheDocument();
    expect(within(card('Açık teklif hattı')).getByText('Açık teklif yok')).toBeInTheDocument();
    expect(within(card('Geciken tahsilat')).getByText('Geciken tahsilat yok')).toBeInTheDocument();
  });
});
