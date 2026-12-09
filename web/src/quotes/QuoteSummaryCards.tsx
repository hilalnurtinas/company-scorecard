// Açık hat özet kartları — spec 0007 Req 9 (mockup #teklifler-ozet*). Hesap sunucuda: toplam
// sunucunun kuruşsuz tutarıdır (`openTotalWhole`), önyüz yalnız biçimlendirir (tam tutar, kısaltma
// yok — docs/process.md kontrol listesi madde 5; docs/architecture.md yasak 7).
import { formatAmountWhole } from './formatAmount';
import type { QuoteSummaryState } from './useQuotes';

const MISSING = '—';

interface Card {
  label: string;
  value: string;
  meta: string;
}

function cardsOf(state: QuoteSummaryState): Card[] {
  if (state.status !== 'ready') {
    return [
      { label: 'Açık teklif hattı', value: MISSING, meta: '' },
      { label: 'Açık teklif', value: MISSING, meta: '' },
      { label: 'Ortalama yaş', value: MISSING, meta: '' },
    ];
  }
  const { summary } = state;
  const none = summary.openCount === 0;
  return [
    {
      label: 'Açık teklif hattı',
      value: formatAmountWhole(summary.openTotalWhole),
      meta: none ? 'Açık teklif yok' : 'GÖNDERİLDİ ve REVİZYONDA',
    },
    {
      label: 'Açık teklif',
      value: String(summary.openCount),
      meta: 'teklif yanıt bekliyor',
    },
    {
      label: 'Ortalama yaş',
      value: summary.averageAgeDays === undefined ? MISSING : `${summary.averageAgeDays} gün`,
      meta: none ? 'Açık teklif yok' : 'gönderimden bugüne',
    },
  ];
}

interface QuoteSummaryCardsProps {
  state: QuoteSummaryState;
  onRetry: () => void;
}

export function QuoteSummaryCards({ state, onRetry }: QuoteSummaryCardsProps) {
  // Tek canlı bölge: yükleme bitince ve geçişten sonra değerler duyurulur (aria-live).
  return (
    <>
      <div className="qt-kpis" aria-live="polite">
        {state.status === 'loading'
          ? Array.from({ length: 3 }, (_, index) => (
              <div key={index} className="sk-kpi" aria-busy="true" data-testid="summary-skeleton">
                <div className="sk-skeleton" style={{ width: '60%' }} />
                <div className="sk-skeleton" style={{ height: 24 }} />
              </div>
            ))
          : cardsOf(state).map((card) => (
              <div key={card.label} className="sk-kpi">
                <div className="sk-kpi-eyebrow">{card.label}</div>
                <div className="sk-kpi-value">{card.value}</div>
                <div className="sk-kpi-meta">{card.meta}</div>
              </div>
            ))}
      </div>
      {state.status === 'error' && (
        <div className="cs-alert cs-alert-danger" role="alert">
          <span>Özet yüklenemedi.</span>
          <button className="sk-btn" type="button" onClick={onRetry}>
            Yeniden dene
          </button>
        </div>
      )}
    </>
  );
}
