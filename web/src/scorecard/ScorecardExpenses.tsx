// Karnede bu ayın gider dağılımı — spec 0020 CB-2, mockup 0020 #karne-*. Tutarlar ve paylar sunucunun
// hesabıdır (Giderler ekranının kategori özetiyle aynı; yasak 7); tutarlar tam, kuruşsuz.
import { formatAmountWhole } from '../quotes/formatAmount';
import { expensesMonthPath } from '../router';
import { formatMonthName } from './formatMonth';
import { KpiLink } from './ScorecardKpis';
import type { ScorecardExpenseShare } from './useScorecard';

export function ScorecardExpenses({
  expenses,
  month,
}: {
  expenses: readonly ScorecardExpenseShare[];
  month: string;
}) {
  return (
    // Adsız `section`: karnedeki adlı bölgeler (region) yalnız dört kahraman karttır (spec 0016 UX).
    <section className="kc-box">
      <div className="kc-box-head">
        <h3>Gider dağılımı · {formatMonthName(month)}</h3>
        <span className="kc-muted kc-box-aside">Tüm tutarlar KDV hariç</span>
      </div>
      {expenses.length === 0 ? (
        <>
          <p className="kc-note">Bu ay gider yok.</p>
          <p className="kc-note">
            <KpiLink to={expensesMonthPath(month)}>Giderlere git</KpiLink>
          </p>
        </>
      ) : (
        <div className="sk-table-wrap">
          <table className="sk-table">
            <caption className="cs-sr">Bu ayın gider dağılımı</caption>
            <thead>
              <tr>
                <th scope="col">Kategori</th>
                <th scope="col" className="num">
                  Tutar
                </th>
                <th scope="col" className="num">
                  Pay
                </th>
              </tr>
            </thead>
            <tbody>
              {expenses.map((share) => (
                <tr key={share.categoryId}>
                  <th scope="row">{share.categoryName}</th>
                  <td className="num">
                    <span className="sk-amount">{formatAmountWhole(share.amountWhole)}</span>
                  </td>
                  <td className="num">%{share.sharePercent}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}
