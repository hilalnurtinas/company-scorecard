// Ayın gider listesi — spec 0019 Req 2. Satır klavyeyle seçilir (Tab + Enter); tutarlar ve ay toplamı
// sunucudan, kuruşsuz (BR-15). "Tekrarlı" rozeti metin taşır.
import type { Expense, ExpenseMonth } from '../api/client';
import { formatAmountWhole, formatDate, formatPeriod } from './format';

interface ExpenseTableProps {
  data: ExpenseMonth;
  selectedId: string | undefined;
  onSelect: (expense: Expense) => void;
}

export function ExpenseTable({ data, selectedId, onSelect }: ExpenseTableProps) {
  return (
    <div className="sk-table-wrap">
      <table className="sk-table">
        <caption className="cs-sr">{formatPeriod(data.period)} giderleri</caption>
        <thead>
          <tr>
            <th scope="col">Tarih</th>
            <th scope="col">Kategori</th>
            <th scope="col">Açıklama</th>
            <th scope="col" className="num">
              Tutar
            </th>
          </tr>
        </thead>
        <tbody>
          {data.expenses.map((expense) => (
            <tr
              key={expense.id}
              tabIndex={0}
              aria-current={expense.id === selectedId ? 'true' : undefined}
              className={expense.id === selectedId ? 'is-selected' : undefined}
              onClick={() => {
                onSelect(expense);
              }}
              onKeyDown={(event) => {
                if (event.key !== 'Enter') return;
                // Enter'ın varsayılan eylemi, odak panelin formuna geçince formu göndermesin (VERIFY F-1).
                event.preventDefault();
                onSelect(expense);
              }}
            >
              <td>{formatDate(expense.date)}</td>
              <td>{expense.categoryName}</td>
              <td>
                {expense.description ?? <span className="cs-muted">—</span>}
                {expense.recurrenceId !== undefined && <span className="gd-tag">Tekrarlı</span>}
              </td>
              <td className="num">
                <span className="sk-amount">{formatAmountWhole(expense.amountWhole)}</span>
              </td>
            </tr>
          ))}
        </tbody>
        <tfoot>
          <tr>
            <td colSpan={3}>Ay toplamı</td>
            <td className="num">
              <span className="sk-amount">{formatAmountWhole(data.totalWhole)}</span>
            </td>
          </tr>
        </tfoot>
      </table>
    </div>
  );
}
