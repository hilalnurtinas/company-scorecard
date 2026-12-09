// Gelir planı özet kartları — spec 0012 Req 4 (mockup 0012 #gelir-plani-dolu). Hesap sunucuda:
// tutarlar sunucunun kuruşsuz toplamıdır (`*Whole`), önyüz yalnız biçimlendirir (tam tutar,
// kısaltma yok — docs/process.md kontrol listesi madde 5; docs/architecture.md yasak 7). Süzgeç ve
// aramadan bağımsız, tüm kurum.
import type { CollectionSummary } from '../api/client';
import { formatAmountWhole, formatPeriod } from '../quotes/formatAmount';

interface Card {
  label: string;
  value: string;
  meta: string;
  danger?: boolean;
}

function cardsOf(summary: CollectionSummary): Card[] {
  const month = `${formatPeriod(summary.month)} gerçekleşme`;
  return [
    {
      label: 'Bu ay tahsil edilen',
      value: formatAmountWhole(summary.collectedWhole),
      // Tahsilat yokken sayı yazılmaz (mockup #gelir-plani-bos).
      meta: summary.collectedCount > 0 ? `${month} · ${summary.collectedCount} tahsilat` : month,
    },
    {
      label: 'Geciken tahsilat',
      value: formatAmountWhole(summary.overdueWhole),
      meta: `${summary.overdueCount} satır`,
      danger: true,
    },
    {
      label: 'Bekleyen',
      value: formatAmountWhole(summary.pendingWhole),
      meta: `bu ay ve ileri dönem · ${summary.pendingCount} satır`,
    },
  ];
}

export function RevenueSummaryCards({ summary }: { summary: CollectionSummary }) {
  // Tek canlı bölge: tahsilattan sonra yenilenen değerler duyurulur (aria-live).
  return (
    <div className="qt-kpis" aria-live="polite">
      {cardsOf(summary).map((card) => (
        <div key={card.label} className={card.danger === true ? 'sk-kpi sk-kpi-danger' : 'sk-kpi'}>
          <div className="sk-kpi-eyebrow">{card.label}</div>
          <div className="sk-kpi-value">{card.value}</div>
          <div className="sk-kpi-meta">{card.meta}</div>
        </div>
      ))}
    </div>
  );
}
