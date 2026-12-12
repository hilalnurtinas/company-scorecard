// Son 6 ay grafiği — spec 0016 Req 7–8, mockup 0016 #karne-*. CSS çubukları (yeni paket yok, plan
// R8). Hedef, gerçekleşme ve geçmiş ay işareti sunucudan gelir; ekran okuyucu için aynı değerler tam
// tutarla bir metin tablosunda.
import { formatAmountWhole, formatPeriod } from '../quotes/formatAmount';
import { formatMonthName, formatMonthShort } from './formatMonth';
import type { ScorecardMonth } from './useScorecard';

/**
 * Çubuk yüksekliği (%) — yalnız görsel ölçek, iş hesabı değil (plan R8): değer ÷ penceredeki en
 * büyük değer. Sıfır değer boş çubuk olarak görünsün diye en az %1. Tutarlar gösterilmez; gösterilen
 * her tutar sunucunun dizesidir.
 */
export function barHeightPercent(valueWhole: string, maxWhole: number): number {
  if (maxWhole <= 0) return 1;
  return Math.max(1, Math.round((Number(valueWhole) / maxWhole) * 100));
}

/** Penceredeki en büyük hedef ya da gerçekleşme — `barHeightPercent`'in ölçeği. */
export function chartScale(months: readonly ScorecardMonth[]): number {
  return Math.max(
    0,
    ...months.flatMap((m) => [Number(m.actualWhole), Number(m.targetWhole ?? '0')]),
  );
}

const PAST_MONTH_CHANGED = 'Geçmiş ay değişti';

interface ScorecardChartProps {
  months: readonly ScorecardMonth[];
  /** Bu ay (`YYYY-AA`); vurgulanır. */
  currentMonth: string;
}

export function ScorecardChart({ months, currentMonth }: ScorecardChartProps) {
  const max = chartScale(months);
  const flagged = months.filter((m) => m.pastMonthChanged);
  return (
    <figure className="kc-box kc-figure" aria-labelledby="kc-chart-title">
      <div className="kc-box-head">
        <h3 id="kc-chart-title">Son 6 ay · hedef ve gerçekleşme</h3>
        <span className="kc-muted">Tahsil edilen gelir</span>
      </div>
      <div className="kc-chart" aria-hidden="true">
        {months.map((m) => (
          <div
            key={m.period}
            className={m.period === currentMonth ? 'kc-col is-now' : 'kc-col'}
            data-testid="chart-month"
          >
            {m.targetWhole === undefined ? (
              <span className="kc-bar kc-bar-none" title="Hedef yok" />
            ) : (
              <span
                className="kc-bar kc-bar-t"
                data-testid="bar-target"
                style={{ height: `${String(barHeightPercent(m.targetWhole, max))}%` }}
                title={`Hedef ${formatAmountWhole(m.targetWhole)}`}
              />
            )}
            <span
              className="kc-bar kc-bar-a"
              data-testid="bar-actual"
              style={{ height: `${String(barHeightPercent(m.actualWhole, max))}%` }}
              title={`Gerçekleşme ${formatAmountWhole(m.actualWhole)}`}
            />
          </div>
        ))}
      </div>
      <div className="kc-xs" aria-hidden="true">
        {months.map((m) => (
          <div key={m.period} className={m.period === currentMonth ? 'is-now' : undefined}>
            {formatMonthShort(m.period)}
            {m.pastMonthChanged && (
              <>
                <br />
                <span className="kc-flag">{PAST_MONTH_CHANGED}</span>
              </>
            )}
          </div>
        ))}
      </div>
      <figcaption className="kc-legend">
        <span>
          <i className="kc-key-t" />
          Hedef
        </span>
        <span>
          <i className="kc-key-a" />
          Gerçekleşme
        </span>
      </figcaption>
      {flagged.map((m) => (
        <p key={m.period} className="kc-note">
          {formatMonthName(m.period)}: geçmiş ay düzeltmesi yapıldı (tahsilat, hedef ya da gider).
          Ayrıntı olay kaydında.
        </p>
      ))}
      {/* Tablo width:1px'i yok sayar; görünmez kapsayıcı sayfayı genişletmez (mobil, Req 13). */}
      <div className="kc-sr">
        <table>
          <caption>Son 6 ay hedef ve gerçekleşme</caption>
          <thead>
            <tr>
              <th scope="col">Dönem</th>
              <th scope="col">Hedef</th>
              <th scope="col">Gerçekleşme</th>
              <th scope="col">Not</th>
            </tr>
          </thead>
          <tbody>
            {months.map((m) => (
              <tr key={m.period}>
                <th scope="row">{formatPeriod(m.period)}</th>
                <td>{m.targetWhole === undefined ? '—' : formatAmountWhole(m.targetWhole)}</td>
                <td>{formatAmountWhole(m.actualWhole)}</td>
                <td>{m.pastMonthChanged ? PAST_MONTH_CHANGED : ''}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </figure>
  );
}
