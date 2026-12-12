// Kategoriye göre özet — spec 0019 Req 3. Toplam, pay ve sıralama sunucudan (yasak 7).
import type { ExpenseMonth } from '../api/client';
import { formatAmountWhole } from './format';

export function CategorySummary({ data }: { data: ExpenseMonth }) {
  if (data.byCategory.length === 0) return null;
  return (
    <div className="sk-table-wrap">
      <table className="sk-table">
        <caption className="gd-caption">Kategoriye göre</caption>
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
          {data.byCategory.map((share) => (
            <tr key={share.categoryId}>
              <td>{share.categoryName}</td>
              <td className="num">
                <span className="sk-amount">{formatAmountWhole(share.amountWhole)}</span>
              </td>
              <td className="num">%{share.sharePercent}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
