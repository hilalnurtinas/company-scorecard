// İleri 3 ay projeksiyonu — spec 0016 Req 9, mockup 0016 #karne-*. Hedef, planlı gelir, fark ve
// yönü sunucunun hesabıdır (yasak 7); tutarlar tam, kuruşsuz.
import { formatAmountWhole, formatPeriod } from '../quotes/formatAmount';
import type { ScorecardProjectionMonth } from './useScorecard';

function Difference({ month }: { month: ScorecardProjectionMonth }) {
  const { differenceWhole, differenceDirection } = month;
  if (differenceDirection === 'equal') return <span className="kc-equal">Hedefe eşit</span>;
  if (differenceWhole !== undefined && differenceDirection === 'short') {
    return <span className="kc-short">{formatAmountWhole(differenceWhole)} eksik</span>;
  }
  if (differenceWhole !== undefined && differenceDirection === 'over') {
    return <span className="kc-over">{formatAmountWhole(differenceWhole)} fazla</span>;
  }
  return <span className="kc-muted">—</span>;
}

export function ScorecardProjection({
  projection,
}: {
  projection: readonly ScorecardProjectionMonth[];
}) {
  return (
    // Adsız `section`: karnedeki adlı bölgeler (region) yalnız dört kahraman karttır (spec 0016 UX).
    <section className="kc-box">
      <div className="kc-box-head">
        <h3>İleri 3 ay · projeksiyon</h3>
      </div>
      <div className="sk-table-wrap">
        <table className="sk-table kc-projection">
          <caption className="cs-sr">İleri 3 ay: hedef ve planlı gelir</caption>
          <thead>
            <tr>
              <th scope="col">Dönem</th>
              <th scope="col" className="num">
                Hedef
              </th>
              <th scope="col" className="num">
                Planlı gelir
              </th>
              <th scope="col" className="num">
                Fark
              </th>
            </tr>
          </thead>
          <tbody>
            {projection.map((month) => (
              <tr key={month.period}>
                <th scope="row">{formatPeriod(month.period)}</th>
                <td className="num">
                  {month.targetWhole === undefined ? (
                    <span className="kc-muted">—</span>
                  ) : (
                    formatAmountWhole(month.targetWhole)
                  )}
                </td>
                <td className="num">
                  <span className="sk-amount">{formatAmountWhole(month.plannedWhole)}</span>
                </td>
                <td className="num">
                  <Difference month={month} />
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <p className="kc-note">
        Planlı gelir: dönemi o ay olan, henüz tahsil edilmemiş gelir planı satırları. Gider
        projeksiyonu Giderler ekranıyla gelir.
      </p>
    </section>
  );
}
