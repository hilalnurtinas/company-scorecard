// Giderler ekranı — spec 0019 Req 1–3, 7, 12; UX "Ekran" durumları (mockup 0019 #giderler-*). Liste,
// öneriler, toplam ve kategori özeti sunucudan (yasak 7). Panel açılıp kapanınca liste yeniden
// kurulmaz: Esc ile kapanınca odak seçili satıra ya da "Gider ekle"ye döner.
import { useCallback, useEffect, useRef, useState } from 'react';
import type { Expense, Role } from '../api/client';
import { todayInOrganization } from '../quotes/formatAmount';
import {
  EXPENSES_PATH,
  expenseCategoriesPath,
  expensePath,
  expensesMonthPath,
  navigate,
  newExpensePath,
  type ExpensePanelRoute,
} from '../router';
import { CategoriesPanel } from './CategoriesPanel';
import { CategorySummary } from './CategorySummary';
import { ExpensePanel } from './ExpensePanel';
import { ExpenseTable } from './ExpenseTable';
import { formatPeriod, shiftPeriod } from './format';
import { ExpenseImportPanel } from './ExpenseImportPanel';
import { canEditExpenses, READ_ONLY_NOTE } from './permissions';
import { SuggestionTable } from './SuggestionTable';
import { useExpenseMonth } from './useExpenses';

export const LOAD_ERROR_MESSAGE = 'Giderler yüklenemedi.';
export const LOAD_ERROR_HINT = 'Bağlantınızı kontrol edip tekrar deneyin.';
const SKELETON_ROWS = 5;

interface ExpensesPageProps {
  role: Role | undefined;
  /** Adresteki ay (`/giderler/<yyyy-aa>`); yoksa sunucunun bu ayı. */
  period: string | undefined;
  panel: ExpensePanelRoute;
}

export function ExpensesPage({ role, period, panel }: ExpensesPageProps) {
  const [reloadKey, setReloadKey] = useState(0);
  const [reopenKey, setReopenKey] = useState(0);
  /** Az önce kaydedilen gider: panel yeniden kurulsa da "Gider kaydedildi." görünür. */
  const [savedId, setSavedId] = useState<string | undefined>(undefined);
  /** Excel aktarım paneli (spec 0023): rota değil, sayfa durumu (0021–0022 gibi). */
  const [importing, setImporting] = useState(false);
  // Başka bir panel (gider, kategoriler) açılınca aktarım paneli kapanır; o panel kapanınca geri belirmez
  // (render sırasında önceki değere göre ayar; React "storing information from previous renders").
  const [lastPanelKind, setLastPanelKind] = useState(panel.kind);
  if (lastPanelKind !== panel.kind) {
    setLastPanelKind(panel.kind);
    if (panel.kind !== 'none') setImporting(false);
  }
  const { state, retry } = useExpenseMonth(period, reloadKey);
  const listRef = useRef<HTMLDivElement>(null);
  const addRef = useRef<HTMLButtonElement>(null);
  const canEdit = canEditExpenses(role);

  useEffect(() => {
    if (state.status === 'not-found') navigate(EXPENSES_PATH, { replace: true });
  }, [state.status]);

  const data =
    state.status === 'ready' && (state.requested === period || state.data.period === period)
      ? state.data
      : undefined;
  const shown = period ?? data?.period;
  // Liste gelene kadar üst çubuk adresteki ayı, yoksa kurumun bu ayını gösterir (VERIFY F-3); son söz sunucuda.
  const headerPeriod = shown ?? todayInOrganization().slice(0, 7);

  const reload = useCallback(() => {
    setReloadKey((n) => n + 1);
  }, []);

  const closePanel = useCallback(() => {
    setSavedId(undefined);
    const selected = listRef.current?.querySelector<HTMLElement>('tbody tr[aria-current="true"]');
    (selected ?? addRef.current)?.focus();
    navigate(shown === undefined ? EXPENSES_PATH : expensesMonthPath(shown));
  }, [shown]);

  const selectedExpense: Expense | undefined =
    panel.kind === 'expense' ? data?.expenses.find((e) => e.id === panel.id) : undefined;

  let body;
  if (state.status === 'error') {
    body = (
      <div className="cs-alert cs-alert-danger" role="alert">
        <span>{LOAD_ERROR_MESSAGE}</span>
        <span>{LOAD_ERROR_HINT}</span>
        <button className="sk-btn" type="button" onClick={retry}>
          Yeniden dene
        </button>
      </div>
    );
  } else if (data === undefined) {
    body = (
      <div aria-busy="true" aria-label="Giderler yükleniyor">
        {Array.from({ length: SKELETON_ROWS }, (_, index) => (
          <div key={index} className="sk-skeleton" data-testid="expenses-skeleton-row" />
        ))}
      </div>
    );
  } else if (data.expenses.length === 0 && data.suggestions.length === 0) {
    body = (
      <div className="sk-state" role="status">
        <h3>{formatPeriod(data.period)} için gider yok.</h3>
        {canEdit && (
          <>
            <p>Gider ekleyerek başlayın.</p>
            <button
              className="sk-btn sk-btn-primary"
              type="button"
              onClick={() => {
                navigate(newExpensePath(data.period));
              }}
            >
              Gider ekle
            </button>
          </>
        )}
      </div>
    );
  } else {
    body = (
      <>
        {data.suggestions.length > 0 && (
          <SuggestionTable suggestions={data.suggestions} canEdit={canEdit} onChanged={reload} />
        )}
        {data.expenses.length > 0 && (
          <ExpenseTable
            data={data}
            selectedId={panel.kind === 'expense' ? panel.id : undefined}
            onSelect={(expense) => {
              navigate(expensePath(data.period, expense.id));
            }}
          />
        )}
        <CategorySummary data={data} />
      </>
    );
  }

  const importOpen = canEdit && importing && panel.kind === 'none';
  const panelOpen =
    data !== undefined &&
    (panel.kind === 'categories' ||
      (canEdit && panel.kind === 'new') ||
      (panel.kind === 'expense' && selectedExpense !== undefined));

  return (
    <main className="ct">
      <div className={panelOpen || importOpen ? 'cs-split' : 'tg-single'}>
        <div className="cs-left" ref={listRef}>
          <div className="cs-head">
            <div>
              <div className="sk-kpi-eyebrow">Giderler</div>
              <h2>Aylık giderler</h2>
              <div className="sk-cell-id">Tüm tutarlar KDV hariç</div>
            </div>
            <div className="cs-tools">
              <div className="gd-month">
                <button
                  className="sk-btn"
                  type="button"
                  aria-label="Önceki ay"
                  disabled={data === undefined || data.period <= data.selectableFrom}
                  onClick={() => {
                    if (data !== undefined)
                      navigate(expensesMonthPath(shiftPeriod(data.period, -1)));
                  }}
                >
                  ‹
                </button>
                <b aria-live="polite">{formatPeriod(headerPeriod)}</b>
                <button
                  className="sk-btn"
                  type="button"
                  aria-label="Sonraki ay"
                  disabled={data === undefined || data.period >= data.selectableTo}
                  onClick={() => {
                    if (data !== undefined)
                      navigate(expensesMonthPath(shiftPeriod(data.period, 1)));
                  }}
                >
                  ›
                </button>
              </div>
              {canEdit && (
                <button
                  className="sk-btn"
                  type="button"
                  onClick={() => {
                    setImporting(true);
                    navigate(expensesMonthPath(data?.period ?? headerPeriod));
                  }}
                >
                  Excel'den aktar
                </button>
              )}
              {canEdit && (
                <button
                  className="sk-btn"
                  type="button"
                  onClick={() => {
                    setImporting(false);
                    navigate(expenseCategoriesPath(data?.period ?? headerPeriod));
                  }}
                >
                  Kategoriler
                </button>
              )}
              {canEdit && (
                <button
                  ref={addRef}
                  className="sk-btn sk-btn-primary"
                  type="button"
                  onClick={() => {
                    navigate(newExpensePath(data?.period ?? headerPeriod));
                  }}
                >
                  Gider ekle
                </button>
              )}
            </div>
          </div>
          {!canEdit && role !== undefined && <p className="cs-note">{READ_ONLY_NOTE}</p>}
          {body}
        </div>
        {importOpen && (
          <ExpenseImportPanel
            onClose={() => {
              setImporting(false);
            }}
            onImported={reload}
          />
        )}
        {panelOpen && panel.kind === 'categories' && (
          <CategoriesPanel canEdit={canEdit} onClose={closePanel} onChanged={reload} />
        )}
        {panelOpen && panel.kind !== 'categories' && (
          <ExpensePanel
            key={`${panel.kind === 'expense' ? panel.id : 'new'}/${String(reopenKey)}`}
            saved={panel.kind === 'expense' && savedId === panel.id}
            data={data}
            expense={selectedExpense}
            canEdit={canEdit}
            onClose={closePanel}
            onSaved={(expense) => {
              setSavedId(expense.id);
              reload();
              navigate(expensePath(expense.period, expense.id));
            }}
            onDeleted={() => {
              setSavedId(undefined);
              reload();
              navigate(expensesMonthPath(data.period));
            }}
            onReopen={() => {
              setSavedId(undefined);
              setReopenKey((n) => n + 1);
              reload();
            }}
          />
        )}
      </div>
    </main>
  );
}
