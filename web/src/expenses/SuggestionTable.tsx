// Önerilen tekrarlı giderler — spec 0019 Req 7. Öneri onaylanana kadar toplama girmez; "Onayla" ve
// "Bu ay atla" yalnız Sahip ve Finans'a görünür.
import { useState } from 'react';
import type { ExpenseSuggestion } from '../api/client';
import { formatAmountWhole, formatDate } from './format';
import { confirmSuggestion, SAVE_ERROR_MESSAGE, skipSuggestion } from './useExpenses';

interface SuggestionTableProps {
  suggestions: ExpenseSuggestion[];
  canEdit: boolean;
  onChanged: () => void;
}

export function SuggestionTable({ suggestions, canEdit, onChanged }: SuggestionTableProps) {
  const [busy, setBusy] = useState<string | undefined>(undefined);
  const [message, setMessage] = useState<string | undefined>(undefined);

  async function act(suggestion: ExpenseSuggestion, action: 'confirm' | 'skip') {
    const key = `${suggestion.recurrenceId}/${suggestion.period}`;
    setBusy(key);
    setMessage(undefined);
    const result =
      action === 'confirm'
        ? await confirmSuggestion(suggestion.recurrenceId, suggestion.period)
        : await skipSuggestion(suggestion.recurrenceId, suggestion.period);
    setBusy(undefined);
    if (result.kind === 'ok') onChanged();
    else if (result.kind === 'conflict') {
      setMessage(result.message);
      onChanged();
    } else if (result.kind === 'invalid') setMessage(result.other.join(' '));
    else setMessage(SAVE_ERROR_MESSAGE);
  }

  return (
    <div className="sk-table-wrap">
      {message !== undefined && (
        <div className="cs-alert cs-alert-danger" role="alert">
          {message}
        </div>
      )}
      <table className="sk-table">
        <caption className="gd-caption">
          Önerilen tekrarlı giderler{' '}
          <span className="cs-muted">· onaylanana kadar toplama girmez</span>
        </caption>
        <thead>
          <tr>
            <th scope="col">Tarih</th>
            <th scope="col">Kategori</th>
            <th scope="col">Açıklama</th>
            <th scope="col" className="num">
              Tutar
            </th>
            {canEdit && (
              <th scope="col" className="num">
                <span className="cs-sr">İşlem</span>
              </th>
            )}
          </tr>
        </thead>
        <tbody>
          {suggestions.map((suggestion) => {
            const key = `${suggestion.recurrenceId}/${suggestion.period}`;
            return (
              <tr key={key} className="gd-sug">
                <td>{formatDate(suggestion.date)}</td>
                <td>{suggestion.categoryName}</td>
                <td>{suggestion.description ?? <span className="cs-muted">—</span>}</td>
                <td className="num">
                  <span className="sk-amount">{formatAmountWhole(suggestion.amountWhole)}</span>
                </td>
                {canEdit && (
                  <td className="num">
                    <span className="gd-row-actions">
                      <button
                        className="gd-btn-sm"
                        type="button"
                        disabled={busy !== undefined}
                        onClick={() => void act(suggestion, 'confirm')}
                      >
                        Onayla
                      </button>
                      <button
                        className="gd-btn-sm"
                        type="button"
                        disabled={busy !== undefined}
                        onClick={() => void act(suggestion, 'skip')}
                      >
                        Bu ay atla
                      </button>
                    </span>
                  </td>
                )}
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
