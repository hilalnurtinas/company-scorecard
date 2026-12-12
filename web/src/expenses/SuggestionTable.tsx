// Önerilen tekrarlı giderler — spec 0019 Req 7. Öneri onaylanana kadar toplama girmez; "Onayla" ve
// "Bu ay atla" yalnız Sahip ve Finans'a görünür.
import { useState } from 'react';
import type { ExpenseSuggestion } from '../api/client';
import { formatAmountWhole, formatDate } from './format';
import { PAST_WARNING } from './ExpensePanel';
import { confirmSuggestion, SAVE_ERROR_MESSAGE, skipSuggestion } from './useExpenses';

interface SuggestionTableProps {
  suggestions: ExpenseSuggestion[];
  canEdit: boolean;
  onChanged: () => void;
}

export function SuggestionTable({ suggestions, canEdit, onChanged }: SuggestionTableProps) {
  const [busy, setBusy] = useState<string | undefined>(undefined);
  const [message, setMessage] = useState<string | undefined>(undefined);
  /** Geçmiş ayın önerisi: onaydan önce uyarı ve onay adımı (Req 9; review round 1 H-2). */
  const [pastPending, setPastPending] = useState<string | undefined>(undefined);

  async function act(suggestion: ExpenseSuggestion, action: 'confirm' | 'skip') {
    const key = `${suggestion.recurrenceId}/${suggestion.period}`;
    setBusy(key);
    setPastPending(undefined);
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
            return [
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
                        onClick={() => {
                          if (suggestion.pastPeriod && pastPending !== key) setPastPending(key);
                          else void act(suggestion, 'confirm');
                        }}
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
              </tr>,
              pastPending === key && (
                <tr key={`${key}/past`}>
                  <td colSpan={canEdit ? 5 : 4}>
                    <div className="cs-alert cs-alert-warning" role="alert">
                      <span>{PAST_WARNING}</span>
                      <span className="gd-row-actions">
                        <button
                          className="sk-btn sk-btn-primary"
                          type="button"
                          disabled={busy !== undefined}
                          onClick={() => void act(suggestion, 'confirm')}
                        >
                          Geçmiş aya onayla
                        </button>
                        <button
                          className="sk-btn"
                          type="button"
                          onClick={() => {
                            setPastPending(undefined);
                          }}
                        >
                          Vazgeç
                        </button>
                      </span>
                    </div>
                  </td>
                </tr>
              ),
            ];
          })}
        </tbody>
      </table>
    </div>
  );
}
