// Gider paneli — spec 0019 Req 4, 6, 8, 9, 11; UX "Panel" durumları (mockup 0019 #gider-*). Tutar ve
// tarih metni olduğu gibi gönderilir; alan mesajları sunucudan (400 `errors`). Geçmiş ay uyarısı
// yalnız ipucudur: işaretin son sözü sunucuda (olay kaydı).
import { useEffect, useLayoutEffect, useRef, useState } from 'react';
import type { Expense, ExpenseMonth, ExpenseRecurrence } from '../api/client';
import { todayInOrganization } from '../quotes/formatAmount';
import {
  formatAmountFull,
  formatDate,
  formatPeriod,
  formatPeriodFrom,
  periodOf,
  periodsBetween,
  toAmountInput,
  toIsoDate,
} from './format';
import { READ_ONLY_NOTE } from './permissions';
import {
  CONFLICT_MESSAGE,
  createExpense,
  deleteExpense,
  endRecurrence,
  getRecurrence,
  SAVE_ERROR_MESSAGE,
  updateExpense,
  updateRecurrence,
  type Outcome,
} from './useExpenses';

export const SAVED_MESSAGE = 'Gider kaydedildi.';
export const PAST_WARNING =
  'Geçmiş bir ayın giderini değiştiriyorsunuz. Değişiklik geçmiş ay düzeltmesi olarak kaydedilir.';
export const RECURRENCE_NOTE =
  'Değişiklik yalnız henüz onaylanmamış önerilere uygulanır; onaylanmış giderler değişmez.';

type Status = 'idle' | 'saving' | 'saved' | 'error' | 'conflict';

interface ExpensePanelProps {
  data: ExpenseMonth;
  /** Yoksa yeni gider. */
  expense: Expense | undefined;
  canEdit: boolean;
  /** Az önce kaydedildi: "Gider kaydedildi." gösterilir (panel kayıttan sonra yeniden kurulur). */
  saved?: boolean;
  onClose: () => void;
  /** Kayıttan sonra: liste yenilenir, panel giderin ayında açık kalır. */
  onSaved: (expense: Expense) => void;
  onDeleted: () => void;
  /** Çakışmada "Gideri yeniden aç": listeyi ve paneli sunucudan yeniden yükler. */
  onReopen: () => void;
}

function useEscapeToClose(onClose: () => void) {
  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') onClose();
    };
    document.addEventListener('keydown', onKeyDown);
    return () => {
      document.removeEventListener('keydown', onKeyDown);
    };
  }, [onClose]);
}

function initialDate(data: ExpenseMonth): string {
  const today = todayInOrganization();
  return formatDate(periodOf(today) === data.period ? today : `${data.period}-01`);
}

function FieldError({ id, messages }: { id: string; messages: string[] | undefined }) {
  if (messages === undefined || messages.length === 0) return null;
  return (
    <span className="cs-err" id={id}>
      {messages.join(' ')}
    </span>
  );
}

export function ExpensePanel({
  data,
  expense,
  canEdit,
  saved = false,
  onClose,
  onSaved,
  onDeleted,
  onReopen,
}: ExpensePanelProps) {
  const isNew = expense === undefined;
  const [date, setDate] = useState(isNew ? initialDate(data) : formatDate(expense.date));
  const [categoryId, setCategoryId] = useState(expense?.categoryId ?? '');
  const [amount, setAmount] = useState(isNew ? '' : toAmountInput(expense.amount));
  const [description, setDescription] = useState(expense?.description ?? '');
  const [repeat, setRepeat] = useState(false);
  const [endPeriod, setEndPeriod] = useState('');
  const [status, setStatus] = useState<Status>(saved ? 'saved' : 'idle');
  const [errors, setErrors] = useState<Record<string, string[]>>({});
  const [other, setOther] = useState<string[]>([]);
  const [conflictMessage, setConflictMessage] = useState(CONFLICT_MESSAGE);
  const [confirmingDelete, setConfirmingDelete] = useState(false);
  const [recurrence, setRecurrence] = useState<ExpenseRecurrence | undefined>(undefined);
  const [editingRecurrence, setEditingRecurrence] = useState(false);
  const headingRef = useRef<HTMLHeadingElement>(null);
  const firstFieldRef = useRef<HTMLInputElement>(null);

  const cancelDeleteRef = useRef<HTMLButtonElement>(null);
  const deleteButtonRef = useRef<HTMLButtonElement>(null);
  const deleteDialogOpened = useRef(false);
  // Esc önce silme onayını kapatır, sonra paneli (review round 1 L-2).
  useEscapeToClose(
    confirmingDelete
      ? () => {
          setConfirmingDelete(false);
        }
      : onClose,
  );
  useLayoutEffect(() => {
    if (confirmingDelete) {
      deleteDialogOpened.current = true;
      cancelDeleteRef.current?.focus();
    } else if (deleteDialogOpened.current) {
      // Onay penceresi Vazgeç ya da Esc ile kapanınca odak "Sil"e döner (review round 2 I-4).
      deleteDialogOpened.current = false;
      deleteButtonRef.current?.focus();
    }
  }, [confirmingDelete]);

  // İlk odak düzen etkisinde (React 19, Known traps: pasif etki odağı geç verir).
  useLayoutEffect(() => {
    if (canEdit) firstFieldRef.current?.focus();
    else headingRef.current?.focus();
  }, [canEdit, expense?.id]);

  const recurrenceId = expense?.recurrenceId;
  useEffect(() => {
    if (recurrenceId === undefined) return;
    let active = true;
    void getRecurrence(recurrenceId).then((result) => {
      if (active && result.kind === 'ok') setRecurrence(result.value);
    });
    return () => {
      active = false;
    };
  }, [recurrenceId]);

  const iso = toIsoDate(date);
  const past =
    (iso !== undefined && periodOf(iso) < data.currentPeriod) || (expense?.pastPeriod ?? false);
  const saving = status === 'saving';
  const startPeriod = iso !== undefined ? periodOf(iso) : data.period;
  const endOptions = periodsBetween(startPeriod, data.selectableTo);

  function handle<T>(result: Outcome<T>, ok: (value: T) => void) {
    setErrors({});
    setOther([]);
    if (result.kind === 'ok') {
      setStatus('saved');
      ok(result.value);
    } else if (result.kind === 'invalid') {
      setStatus('idle');
      setErrors(result.fields);
      setOther(result.other);
    } else if (result.kind === 'conflict') {
      setStatus('conflict');
      setConflictMessage(result.message);
    } else setStatus('error');
  }

  async function save() {
    setStatus('saving');
    const fields = {
      date: iso,
      categoryId: categoryId === '' ? undefined : categoryId,
      amount,
      description,
    };
    const result = isNew
      ? await createExpense(fields, repeat, endPeriod === '' ? undefined : endPeriod)
      : await updateExpense(expense.id, fields, expense.version);
    handle(result, onSaved);
  }

  async function remove() {
    if (expense === undefined) return;
    setConfirmingDelete(false);
    setStatus('saving');
    handle(await deleteExpense(expense.id, expense.version), () => {
      onDeleted();
    });
  }

  const describedBy = (field: string) =>
    errors[field] !== undefined ? `expense-${field}-error` : undefined;

  const title =
    editingRecurrence && recurrence !== undefined
      ? `Tekrarı düzenle · ${recurrence.description ?? recurrence.categoryName}`
      : isNew
        ? 'Yeni gider'
        : `Gider · ${formatDate(expense.date)}`;
  return (
    <aside className="cs-panel" aria-label="Gider ayrıntısı">
      <div className="cs-panel-head">
        <h3 ref={headingRef} tabIndex={-1}>
          {title}
        </h3>
        <button className="cs-x" type="button" aria-label="Paneli kapat" onClick={onClose}>
          ×
        </button>
      </div>

      {status === 'saved' && (
        <div className="cs-alert rv-ok" role="status" aria-live="polite">
          {SAVED_MESSAGE}
        </div>
      )}
      {status === 'error' && (
        <div className="cs-alert cs-alert-danger" role="alert">
          {SAVE_ERROR_MESSAGE}
        </div>
      )}
      {status === 'conflict' && (
        <div className="cs-alert cs-alert-danger" role="alert">
          <span>{conflictMessage}</span>
          <button className="sk-btn" type="button" onClick={onReopen}>
            Gideri yeniden aç
          </button>
        </div>
      )}
      {other.length > 0 && (
        <div className="cs-alert cs-alert-danger" role="alert">
          {other.join(' ')}
        </div>
      )}

      {recurrence !== undefined && (
        <div className="gd-rule" role="note">
          Tekrarlı · Her ay · {formatPeriodFrom(recurrence.startPeriod)} ·{' '}
          {recurrence.endPeriod === undefined
            ? 'bitiş yok'
            : `bitiş ${formatPeriod(recurrence.endPeriod)}`}
        </div>
      )}

      {!canEdit && !isNew && (
        <>
          <dl className="cs-dl">
            <dt>Tarih</dt>
            <dd>{formatDate(expense.date)}</dd>
            <dt>Kategori</dt>
            <dd>{expense.categoryName}</dd>
            <dt>Tutar</dt>
            <dd>
              <span className="sk-amount">{formatAmountFull(expense.amount)}</span>
            </dd>
            <dt>Açıklama</dt>
            <dd>{expense.description ?? '—'}</dd>
          </dl>
          <p className="cs-note">{READ_ONLY_NOTE}</p>
        </>
      )}

      {canEdit && editingRecurrence && recurrence !== undefined && (
        <RecurrenceForm
          data={data}
          recurrence={recurrence}
          onCancel={() => {
            setEditingRecurrence(false);
          }}
          onSaved={(updated) => {
            setRecurrence(updated);
            setEditingRecurrence(false);
            onReopen();
          }}
        />
      )}

      {canEdit && !editingRecurrence && (
        <form
          className="gd-form"
          onSubmit={(event) => {
            event.preventDefault();
            void save();
          }}
        >
          {past && (
            <div className="cs-alert cs-alert-warning" role="note" aria-live="polite">
              {PAST_WARNING}
            </div>
          )}
          <div className="fld">
            <label htmlFor="expense-date">Tarih</label>
            <input
              id="expense-date"
              ref={firstFieldRef}
              value={date}
              placeholder="gg.aa.yyyy"
              disabled={saving}
              aria-invalid={errors['date'] !== undefined ? true : undefined}
              aria-describedby={describedBy('date')}
              onChange={(event) => {
                setDate(event.target.value);
              }}
            />
            <FieldError id="expense-date-error" messages={errors['date']} />
          </div>
          <div className="fld">
            <label htmlFor="expense-category">Kategori</label>
            <select
              id="expense-category"
              value={categoryId}
              disabled={saving}
              aria-invalid={errors['categoryId'] !== undefined ? true : undefined}
              aria-describedby={describedBy('categoryId')}
              onChange={(event) => {
                setCategoryId(event.target.value);
              }}
            >
              <option value="">Kategori seçin</option>
              {data.categories.map((category) => (
                <option key={category.id} value={category.id}>
                  {category.name}
                </option>
              ))}
            </select>
            <FieldError id="expense-categoryId-error" messages={errors['categoryId']} />
          </div>
          <div className="fld">
            <label htmlFor="expense-amount">Tutar (₺)</label>
            <input
              id="expense-amount"
              value={amount}
              inputMode="decimal"
              placeholder="12.500,50"
              disabled={saving}
              aria-invalid={errors['amount'] !== undefined ? true : undefined}
              aria-describedby={describedBy('amount')}
              onChange={(event) => {
                setAmount(event.target.value);
              }}
            />
            <FieldError id="expense-amount-error" messages={errors['amount']} />
          </div>
          <div className="fld">
            <label htmlFor="expense-description">
              Açıklama <span className="cs-req">(isteğe bağlı)</span>
            </label>
            <textarea
              id="expense-description"
              value={description}
              disabled={saving}
              aria-invalid={errors['description'] !== undefined ? true : undefined}
              aria-describedby={describedBy('description') ?? 'expense-description-hint'}
              onChange={(event) => {
                setDescription(event.target.value);
              }}
            />
            <span className="cs-hint" id="expense-description-hint">
              En çok 200 karakter.
            </span>
            <FieldError id="expense-description-error" messages={errors['description']} />
          </div>
          {isNew && (
            <>
              <label className="gd-check">
                <input
                  type="checkbox"
                  checked={repeat}
                  disabled={saving}
                  onChange={(event) => {
                    setRepeat(event.target.checked);
                  }}
                />{' '}
                Her ay tekrarla
              </label>
              {repeat && (
                <div className="fld">
                  <label htmlFor="expense-end">
                    Bitiş ayı <span className="cs-req">(isteğe bağlı)</span>
                  </label>
                  <select
                    id="expense-end"
                    value={endPeriod}
                    disabled={saving}
                    aria-invalid={errors['endPeriod'] !== undefined ? true : undefined}
                    aria-describedby={describedBy('endPeriod')}
                    onChange={(event) => {
                      setEndPeriod(event.target.value);
                    }}
                  >
                    <option value="">Bitiş yok</option>
                    {endOptions.map((period) => (
                      <option key={period} value={period}>
                        {formatPeriod(period)}
                      </option>
                    ))}
                  </select>
                  <FieldError id="expense-endPeriod-error" messages={errors['endPeriod']} />
                </div>
              )}
            </>
          )}
          <div className="cs-actions">
            <button className="sk-btn sk-btn-primary" type="submit" disabled={saving}>
              {saving ? 'Kaydediliyor…' : 'Kaydet'}
            </button>
            {isNew ? (
              <button className="sk-btn" type="button" disabled={saving} onClick={onClose}>
                Vazgeç
              </button>
            ) : (
              <button
                ref={deleteButtonRef}
                className="sk-btn"
                type="button"
                disabled={saving}
                onClick={() => {
                  setConfirmingDelete(true);
                }}
              >
                Sil
              </button>
            )}
            {recurrence !== undefined && (
              <>
                <button
                  className="sk-btn"
                  type="button"
                  disabled={saving}
                  onClick={() => {
                    setEditingRecurrence(true);
                  }}
                >
                  Tekrarı düzenle
                </button>
                <button
                  className="sk-btn"
                  type="button"
                  disabled={saving}
                  onClick={() => {
                    if (expense === undefined) return;
                    void endRecurrence(recurrence.id, expense.period, recurrence.version).then(
                      (result) => {
                        if (result.kind === 'ok') {
                          setRecurrence(result.value);
                          onReopen();
                        } else handle(result, () => undefined);
                      },
                    );
                  }}
                >
                  Tekrarı bitir
                </button>
              </>
            )}
          </div>
        </form>
      )}

      {confirmingDelete && (
        <div className="qt-dialog-back">
          <div
            className="qt-dialog"
            role="alertdialog"
            aria-modal="true"
            aria-labelledby="expense-delete-title"
          >
            <h3 id="expense-delete-title">Bu gider silinsin mi?</h3>
            <p className="cs-note">Silinen gider geri getirilemez.</p>
            <div className="cs-actions">
              <button className="sk-btn sk-btn-primary" type="button" onClick={() => void remove()}>
                Sil
              </button>
              <button
                ref={cancelDeleteRef}
                className="sk-btn"
                type="button"
                onClick={() => {
                  setConfirmingDelete(false);
                }}
              >
                Vazgeç
              </button>
            </div>
          </div>
        </div>
      )}
    </aside>
  );
}

interface RecurrenceFormProps {
  data: ExpenseMonth;
  recurrence: ExpenseRecurrence;
  onCancel: () => void;
  onSaved: (recurrence: ExpenseRecurrence) => void;
}

/** Tekrarı düzenle (Req 8): kategori, tutar, açıklama, bitiş ayı. */
function RecurrenceForm({ data, recurrence, onCancel, onSaved }: RecurrenceFormProps) {
  const [categoryId, setCategoryId] = useState(recurrence.categoryId);
  const [amount, setAmount] = useState(toAmountInput(recurrence.amount));
  const [description, setDescription] = useState(recurrence.description ?? '');
  const [endPeriod, setEndPeriod] = useState(recurrence.endPeriod ?? '');
  const [errors, setErrors] = useState<Record<string, string[]>>({});
  const [message, setMessage] = useState<string | undefined>(undefined);
  const [saving, setSaving] = useState(false);

  async function save() {
    setSaving(true);
    const result = await updateRecurrence(
      recurrence.id,
      { categoryId, amount, description, endPeriod: endPeriod === '' ? undefined : endPeriod },
      recurrence.version,
    );
    setSaving(false);
    setErrors({});
    setMessage(undefined);
    if (result.kind === 'ok') onSaved(result.value);
    else if (result.kind === 'invalid') setErrors(result.fields);
    else if (result.kind === 'conflict') setMessage(result.message);
    else setMessage(SAVE_ERROR_MESSAGE);
  }

  return (
    <form
      className="gd-form"
      aria-label="Tekrarı düzenle"
      onSubmit={(event) => {
        event.preventDefault();
        void save();
      }}
    >
      <p className="cs-note">{RECURRENCE_NOTE}</p>
      {message !== undefined && (
        <div className="cs-alert cs-alert-danger" role="alert">
          {message}
        </div>
      )}
      <div className="fld">
        <label htmlFor="recurrence-category">Kategori</label>
        <select
          id="recurrence-category"
          value={categoryId}
          disabled={saving}
          aria-invalid={errors['categoryId'] !== undefined ? true : undefined}
          aria-describedby={
            errors['categoryId'] !== undefined ? 'recurrence-categoryId-error' : undefined
          }
          onChange={(event) => {
            setCategoryId(event.target.value);
          }}
        >
          {data.categories.map((category) => (
            <option key={category.id} value={category.id}>
              {category.name}
            </option>
          ))}
        </select>
        <FieldError id="recurrence-categoryId-error" messages={errors['categoryId']} />
      </div>
      <div className="fld">
        <label htmlFor="recurrence-amount">Tutar (₺)</label>
        <input
          id="recurrence-amount"
          value={amount}
          inputMode="decimal"
          disabled={saving}
          aria-invalid={errors['amount'] !== undefined ? true : undefined}
          aria-describedby={errors['amount'] !== undefined ? 'recurrence-amount-error' : undefined}
          onChange={(event) => {
            setAmount(event.target.value);
          }}
        />
        <FieldError id="recurrence-amount-error" messages={errors['amount']} />
      </div>
      <div className="fld">
        <label htmlFor="recurrence-description">
          Açıklama <span className="cs-req">(isteğe bağlı)</span>
        </label>
        <textarea
          id="recurrence-description"
          value={description}
          disabled={saving}
          aria-invalid={errors['description'] !== undefined ? true : undefined}
          aria-describedby={
            errors['description'] !== undefined ? 'recurrence-description-error' : undefined
          }
          onChange={(event) => {
            setDescription(event.target.value);
          }}
        />
        <FieldError id="recurrence-description-error" messages={errors['description']} />
      </div>
      <div className="fld">
        <label htmlFor="recurrence-end">
          Bitiş ayı <span className="cs-req">(isteğe bağlı)</span>
        </label>
        <select
          id="recurrence-end"
          value={endPeriod}
          disabled={saving}
          aria-invalid={errors['endPeriod'] !== undefined ? true : undefined}
          aria-describedby={
            errors['endPeriod'] !== undefined ? 'recurrence-endPeriod-error' : undefined
          }
          onChange={(event) => {
            setEndPeriod(event.target.value);
          }}
        >
          <option value="">Bitiş yok</option>
          {periodsBetween(recurrence.startPeriod, data.selectableTo).map((period) => (
            <option key={period} value={period}>
              {formatPeriod(period)}
            </option>
          ))}
        </select>
        <FieldError id="recurrence-endPeriod-error" messages={errors['endPeriod']} />
      </div>
      <div className="cs-actions">
        <button className="sk-btn sk-btn-primary" type="submit" disabled={saving}>
          {saving ? 'Kaydediliyor…' : 'Tekrarı kaydet'}
        </button>
        <button className="sk-btn" type="button" disabled={saving} onClick={onCancel}>
          Vazgeç
        </button>
      </div>
    </form>
  );
}
