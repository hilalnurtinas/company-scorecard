// Tahsilat kaydet diyaloğu — spec 0012 Req 6–7, 11, 13, UX "Tahsilat" akışı (mockup 0012
// #tahsilat-*). İki adım: tutar, tarih ve not; sonra onay. Kalan tutar, gerçekleşme ayı, kısmi ve
// geçmiş ay bilgisi sunucunun önizlemesinden gelir; önyüz tutarla hesap yapmaz, yalnız biçimlendirir
// (docs/architecture.md, yasak 7; plan 0012 R1, R7). Doğrulamanın son sözü sunucuda: alan mesajları
// 400 yanıtının `errors` haritasından gelir.
import {
  useCallback,
  useEffect,
  useId,
  useLayoutEffect,
  useRef,
  useState,
  type KeyboardEvent,
  type SubmitEvent,
} from 'react';
import { createPortal } from 'react-dom';
import type { CollectPreview, RevenueLineDetail } from '../api/client';
import {
  formatAmountFull,
  formatPeriod,
  toAmountInput,
  todayInOrganization,
} from '../quotes/formatAmount';
import { trapTab } from '../quotes/QuoteTransitions';
import {
  collectRevenueLine,
  previewCollection,
  type CollectField,
  type CollectFieldErrors,
  type CollectOutcome,
  type CollectParams,
} from './useRevenueLines';

export const COLLECT_ERROR_MESSAGE =
  'Tahsilat kaydedilemedi. Bağlantınızı kontrol edip tekrar deneyin.';
export const COLLECT_CONFLICT_MESSAGE =
  'Bu satır siz işlem yaparken değişti. Tahsilat kaydedilmedi.';
export const IRREVERSIBLE_MESSAGE = 'Tahsilat kaydedildikten sonra geri alınamaz.';
export const PREVIEW_ERROR_MESSAGE = 'Önizleme alınamadı.';
/** Girdi değişikliğinden sonra önizleme bu kadar bekleyip istenir (plan 0012 R7). */
export const PREVIEW_DEBOUNCE_MS = 250;
const DATE_REQUIRED_MESSAGE = 'Tahsilat tarihi zorunludur.';
const FIELD_ORDER: readonly CollectField[] = ['amount', 'date', 'note'];

const TR_GROUPED = /^-?\d{1,3}(\.\d{3})+(,\d+)?$/;
const TR_PLAIN = /^-?\d+(,\d+)?$/;

/**
 * Formdaki tr-TR tutarı (`250.000,00`, spec 0006 Req 3 biçimi) sözleşmenin değişmez kültürüne
 * (`250000.00`) yazar. Yalnız biçim dönüşümüdür: sayıya çevrilmez, yuvarlanmaz. Biçime uymayan
 * girdi olduğu gibi gider; kural mesajını sunucu verir.
 */
export function toInvariantAmount(input: string): string {
  const value = input.replace(/\s/g, '');
  if (TR_GROUPED.test(value) || TR_PLAIN.test(value)) {
    return value.replace(/\./g, '').replace(',', '.');
  }
  return value;
}

/** `key`: önizlemenin istendiği girdiler; kayıt yalnız ekrandaki (güncel) önizlemeyle yapılır. */
type PreviewState =
  | { status: 'none' }
  | { status: 'ready'; preview: CollectPreview; key: string }
  | { status: 'error' };

type Alert =
  | { kind: 'none' }
  | { kind: 'error' }
  | { kind: 'preview-error' }
  | { kind: 'conflict' }
  | { kind: 'other'; messages: string[] };

type Busy = 'none' | 'continuing' | 'saving';

interface CollectDialogProps {
  line: RevenueLineDetail;
  /** Vazgeç, kapatma ya da Esc: hiçbir şey yazılmaz (Req 11). */
  onCancel: () => void;
  onDone: (line: RevenueLineDetail) => void;
  /** "Satırı yeniden aç": diyalog kapanır, satır sunucudan yeniden yüklenir (Req 13). */
  onReload: () => void;
}

export function CollectDialog({ line, onCancel, onDone, onReload }: CollectDialogProps) {
  const [step, setStep] = useState<1 | 2>(1);
  const [amount, setAmount] = useState(() => toAmountInput(line.amount));
  const [date, setDate] = useState(() => todayInOrganization());
  const [note, setNote] = useState('');
  const [errors, setErrors] = useState<CollectFieldErrors>({});
  const [preview, setPreview] = useState<PreviewState>({ status: 'none' });
  const [pending, setPending] = useState(false);
  const [alert, setAlert] = useState<Alert>({ kind: 'none' });
  const [busy, setBusy] = useState<Busy>('none');
  const id = useId();
  const dialogRef = useRef<HTMLDivElement>(null);
  const headingRef = useRef<HTMLHeadingElement>(null);
  const alertRef = useRef<HTMLDivElement>(null);
  const amountRef = useRef<HTMLInputElement>(null);
  const dateRef = useRef<HTMLInputElement>(null);
  const noteRef = useRef<HTMLTextAreaElement>(null);
  const pendingFocus = useRef<CollectField | null>(null);
  /** Son önizleme isteğinin sırası: eski yanıtlar atılır (plan 0012 R7). */
  const sequence = useRef(0);
  /** Son istenen önizlemenin girdileri; aynı girdiler yeniden istenmez. */
  const requestedKey = useRef<string | null>(null);

  const params: CollectParams = { amount: toInvariantAmount(amount), date };
  const paramsKey = JSON.stringify(params);
  const saving = busy === 'saving';
  const conflict = alert.kind === 'conflict';
  const view = conflict ? 'conflict' : step;
  // Kullanıcının onayladığı sonuç ekrandaki sonuçtur: önizleme bu girdilerle gelmiş olmalı, yolda
  // yeni bir istek olmamalı (0011 review F-1 dersi).
  const shown = preview.status === 'ready' && preview.key === paramsKey ? preview.preview : null;
  const previewCurrent = shown !== null && !pending;

  // Açılışta ve adım değişince odak adım başlığına (commit içinde; Known traps, React 19).
  useLayoutEffect(() => {
    headingRef.current?.focus();
  }, [view]);

  useEffect(() => {
    // Hata yanıtından sonra ilk hatalı alana odak (alanlar yeniden etkinleştikten sonra).
    if (busy !== 'none' || step !== 1 || pendingFocus.current === null) return;
    const field = pendingFocus.current;
    pendingFocus.current = null;
    const input =
      field === 'amount' ? amountRef.current : field === 'date' ? dateRef.current : noteRef.current;
    input?.focus();
  }, [busy, errors, step]);

  useEffect(() => {
    // Kayıt hatasında odak uyarıya: pasifleşen düğmeden body'ye düşmez, Esc/Tab çalışır.
    if (busy === 'none' && alert.kind === 'error') alertRef.current?.focus();
  }, [busy, alert]);

  const loadPreview = useCallback(
    async (next: CollectParams): Promise<CollectOutcome<CollectPreview> | undefined> => {
      sequence.current += 1;
      const mine = sequence.current;
      requestedKey.current = JSON.stringify(next);
      const outcome = await previewCollection(line.id, next);
      // Bu arada yeni bir istek başladıysa (ya da girdiler değiştiyse) yanıt atılır.
      if (mine !== sequence.current) return undefined;
      return outcome;
    },
    [line.id],
  );

  /** Önizleme yanıtı: kalan bilgisi, tutar/tarih alan hataları, çakışma ya da bağlantı hatası. */
  const applyPreview = useCallback((outcome: CollectOutcome<CollectPreview>, key: string) => {
    setPending(false);
    if (outcome.kind === 'ok') {
      setErrors((current) => (current.note === undefined ? {} : { note: current.note }));
      setPreview({ status: 'ready', preview: outcome.data, key });
      setAlert((current) =>
        current.kind === 'other' || current.kind === 'preview-error' ? { kind: 'none' } : current,
      );
      return;
    }
    if (outcome.kind === 'invalid') {
      const { note: noteErrors, ...fields } = outcome.fields;
      setErrors((current) => ({
        ...fields,
        ...(noteErrors !== undefined
          ? { note: noteErrors }
          : current.note !== undefined
            ? { note: current.note }
            : {}),
      }));
      setPreview({ status: 'none' });
      setAlert(
        outcome.other.length > 0 ? { kind: 'other', messages: outcome.other } : { kind: 'none' },
      );
      return;
    }
    if (outcome.kind === 'conflict') {
      setAlert({ kind: 'conflict' });
      return;
    }
    setPreview({ status: 'error' });
  }, []);

  useEffect(() => {
    // Adım 1'de tutar ya da tarih değişince önizleme PREVIEW_DEBOUNCE_MS sonra yeniden istenir;
    // arada dönen eski yanıtlar atılır (son istek kazanır). Boş alan sorguya yazılmaz.
    if (step !== 1 || busy !== 'none' || conflict || paramsKey === requestedKey.current) return;
    sequence.current += 1;
    requestedKey.current = null;
    const next = JSON.parse(paramsKey) as CollectParams;
    if (next.amount === '' || next.date === '') return;
    const timer = setTimeout(() => {
      setPending(true);
      void loadPreview(next).then((outcome) => {
        if (outcome !== undefined) applyPreview(outcome, paramsKey);
      });
    }, PREVIEW_DEBOUNCE_MS);
    return () => {
      clearTimeout(timer);
    };
  }, [step, busy, conflict, paramsKey, loadPreview, applyPreview]);

  async function handleContinue() {
    if (busy !== 'none' || conflict) return;
    if (date === '') {
      // Boş tarih sorguya yazılamaz: istek gönderilmeden alan altında söylenir.
      setErrors((current) => ({ ...current, date: [DATE_REQUIRED_MESSAGE] }));
      pendingFocus.current = 'date';
      return;
    }
    setBusy('continuing');
    setAlert({ kind: 'none' });
    // "Devam" önizlemeyi güncel girdilerle ister: tutar ve tarih kuralları sunucuda.
    const key = paramsKey;
    const outcome = await loadPreview(params);
    setBusy('none');
    if (outcome === undefined) return;
    applyPreview(outcome, key);
    if (outcome.kind === 'ok') {
      setStep(2);
      return;
    }
    if (outcome.kind === 'invalid') {
      pendingFocus.current =
        FIELD_ORDER.find((field) => outcome.fields[field] !== undefined) ?? null;
      return;
    }
    if (outcome.kind === 'error') setAlert({ kind: 'preview-error' });
  }

  async function handleSave() {
    if (busy !== 'none' || conflict || !previewCurrent) return;
    // Odaklı düğme pasifleşince odak body'ye düşer; önce diyalog kabına taşınır.
    dialogRef.current?.focus();
    setBusy('saving');
    setAlert({ kind: 'none' });
    const trimmed = note.trim();
    const outcome = await collectRevenueLine(line.id, {
      ...params,
      ...(trimmed === '' ? {} : { note: trimmed }),
      version: line.version,
    });
    if (outcome.kind === 'ok') {
      onDone(outcome.data);
      return;
    }
    setBusy('none');
    if (outcome.kind === 'invalid') {
      // Alanlar adım 1'de: oraya dönülür, hata alanın yanında (girdiler korunur).
      setErrors(outcome.fields);
      setPreview({ status: 'none' });
      setAlert(
        outcome.other.length > 0 ? { kind: 'other', messages: outcome.other } : { kind: 'none' },
      );
      pendingFocus.current =
        FIELD_ORDER.find((field) => outcome.fields[field] !== undefined) ?? null;
      setStep(1);
      return;
    }
    setAlert({ kind: outcome.kind });
  }

  function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault();
    event.stopPropagation();
    if (step === 1) void handleContinue();
    else void handleSave();
  }

  function onKeyDown(event: KeyboardEvent<HTMLDivElement>) {
    if (event.key === 'Escape') {
      // Panelin Esc'i çalışmaz: yalnız diyalog kapanır (hiçbir şey yazılmaz).
      event.stopPropagation();
      event.nativeEvent.stopImmediatePropagation();
      if (!saving) onCancel();
      return;
    }
    if (event.key !== 'Tab' || dialogRef.current === null) return;
    if (saving) {
      // Kaydedilirken düğmeler pasif: odak diyalog kabında kalır, sayfaya çıkmaz.
      event.preventDefault();
      return;
    }
    trapTab(event, dialogRef.current);
  }

  function field(name: CollectField, hint?: string) {
    const fieldId = `${id}-${name}`;
    const fieldErrors = errors[name];
    const invalid = fieldErrors !== undefined;
    const hintId = `${fieldId}-hint`;
    const errorId = `${fieldId}-err`;
    const describedBy = [hint !== undefined ? hintId : null, invalid ? errorId : null]
      .filter((value) => value !== null)
      .join(' ');
    return {
      notes: (
        <>
          {hint !== undefined && (
            <span className="cs-hint" id={hintId}>
              {hint}
            </span>
          )}
          {invalid && (
            <span className="cs-err" id={errorId}>
              {fieldErrors.join(' ')}
            </span>
          )}
        </>
      ),
      attrs: {
        id: fieldId,
        disabled: saving,
        className: invalid ? 'is-invalid' : undefined,
        'aria-invalid': invalid ? true : undefined,
        'aria-describedby': describedBy === '' ? undefined : describedBy,
      },
    };
  }

  const titleId = `${id}-title`;
  const stepId = `${id}-step`;
  const period = formatPeriod(line.period);
  const required = <span className="cs-req">(zorunlu)</span>;
  const summary = (
    <div className="rv-sum">
      <b>{line.jobNumber}</b> · {line.customerTitle} · {period} · Satır tutarı{' '}
      <b>{formatAmountFull(line.amount)}</b>
    </div>
  );
  const alerts = (
    <>
      {alert.kind === 'error' && (
        <div ref={alertRef} className="cs-alert cs-alert-danger" role="alert" tabIndex={-1}>
          <span>{COLLECT_ERROR_MESSAGE}</span>
        </div>
      )}
      {alert.kind === 'preview-error' && (
        <div className="cs-alert cs-alert-danger" role="alert">
          <span>{PREVIEW_ERROR_MESSAGE}</span>
        </div>
      )}
      {alert.kind === 'other' && (
        <div className="cs-alert cs-alert-danger" role="alert">
          {alert.messages.map((message) => (
            <span key={message}>{message}</span>
          ))}
        </div>
      )}
    </>
  );

  let content;
  if (conflict) {
    // Çakışma (mockup #tahsilat-cakisma): hiçbir şey yazılmadı; satır yeniden açılarak görülür.
    content = (
      <>
        <h3 ref={headingRef} id={titleId} tabIndex={-1}>
          Tahsilat kaydet
        </h3>
        <div className="cs-alert cs-alert-warning" role="alert">
          <span>{COLLECT_CONFLICT_MESSAGE}</span>
          <button className="sk-btn" type="button" onClick={onReload}>
            Satırı yeniden aç
          </button>
        </div>
      </>
    );
  } else if (step === 1) {
    const amountField = field('amount', 'KDV hariç, kuruşlu; varsayılan satırın tamamı');
    const dateField = field('date');
    const noteField = field('note', 'En çok 500 karakter');
    content = (
      <form noValidate onSubmit={handleSubmit}>
        <div className="qt-step" id={stepId}>
          Adım 1/2
        </div>
        <h3 ref={headingRef} id={titleId} tabIndex={-1} aria-describedby={stepId}>
          Tahsilat kaydet
        </h3>
        {summary}
        <div className="fld">
          <label htmlFor={amountField.attrs.id}>Tahsil edilen tutar {required}</label>
          <input
            ref={amountRef}
            inputMode="decimal"
            autoComplete="off"
            {...amountField.attrs}
            value={amount}
            onChange={(event) => {
              setAmount(event.target.value);
            }}
          />
          {amountField.notes}
        </div>
        {/* Kalan tutar yalnız sunucunun güncel önizlemesinden (Req 9; plan 0012 R1). */}
        <div className="cs-hint" aria-live="polite">
          {shown?.partial === true
            ? `Kalan ${formatAmountFull(shown.remaining)} aynı dönemde (${period}) yeni satıra geçer.`
            : ''}
        </div>
        <div className="fld">
          <label htmlFor={dateField.attrs.id}>Tahsilat tarihi {required}</label>
          <input
            ref={dateRef}
            type="date"
            {...dateField.attrs}
            value={date}
            onChange={(event) => {
              setDate(event.target.value);
            }}
          />
          {dateField.notes}
        </div>
        <div className="fld">
          <label htmlFor={noteField.attrs.id}>
            Not <span className="cs-req">(isteğe bağlı)</span>
          </label>
          <textarea
            ref={noteRef}
            {...noteField.attrs}
            value={note}
            onChange={(event) => {
              setNote(event.target.value);
              setErrors((current) => {
                const next = { ...current };
                delete next.note;
                return next;
              });
            }}
          />
          {noteField.notes}
        </div>
        {alerts}
        <div className="cs-actions">
          <button className="sk-btn" type="button" disabled={busy !== 'none'} onClick={onCancel}>
            Vazgeç
          </button>
          <button className="sk-btn sk-btn-primary" type="submit" disabled={busy !== 'none'}>
            Devam
          </button>
        </div>
      </form>
    );
  } else {
    content = (
      <form noValidate onSubmit={handleSubmit}>
        <div className="qt-step" id={stepId}>
          Adım 2/2
        </div>
        <h3 ref={headingRef} id={titleId} tabIndex={-1} aria-describedby={stepId}>
          Tahsilatı onayla
        </h3>
        {summary}
        {shown !== null ? (
          <ul className="rv-confirm">
            <li className="strong">
              Gerçekleşmeye {formatAmountFull(params.amount)} yazılacak (
              {formatPeriod(shown.actualMonth)}).
            </li>
            {shown.partial && (
              <li>
                Kalan {formatAmountFull(shown.remaining)}, {period} döneminde yeni bir BEKLİYOR
                satıra geçer.
              </li>
            )}
            {shown.pastMonth && (
              <li className="warn">
                Tahsilat geçmiş bir aya ({formatPeriod(shown.actualMonth)}) yazılıyor; o ayın
                gerçekleşmesi değişir.
              </li>
            )}
            <li className="warn">{IRREVERSIBLE_MESSAGE}</li>
          </ul>
        ) : (
          <p className="cs-note">{PREVIEW_ERROR_MESSAGE}</p>
        )}
        {alerts}
        <div className="cs-actions">
          <button
            className="sk-btn"
            type="button"
            disabled={saving}
            onClick={() => {
              // Adım 1'e dönülür; girdiler korunur.
              setAlert({ kind: 'none' });
              setStep(1);
            }}
          >
            Geri
          </button>
          <button
            className="sk-btn sk-btn-primary"
            type="submit"
            disabled={saving}
            aria-disabled={previewCurrent ? undefined : true}
          >
            {saving ? 'Kaydediliyor…' : 'Tahsilatı kaydet'}
          </button>
        </div>
      </form>
    );
  }

  return createPortal(
    <div className="qt-dialog-back">
      <div
        ref={dialogRef}
        className={conflict ? 'qt-dialog' : 'qt-dialog qt-dialog-wide'}
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        aria-busy={saving}
        tabIndex={-1}
        onKeyDown={onKeyDown}
      >
        {content}
      </div>
    </div>,
    document.body,
  );
}

interface CollectActionProps {
  line: RevenueLineDetail;
  /** Diyalog açılıp kapandı (açıkken panelin Esc'i çalışmaz). */
  onOpenChange: (open: boolean) => void;
  onCollected: (line: RevenueLineDetail) => void;
  onReload: () => void;
}

/**
 * "Tahsil edildi" düğmesi ve Tahsilat kaydet diyaloğu (BEKLİYOR ve GECİKTİ; yalnız Sahip ve Finans
 * için çizilir — yetkinin son sözü sunucuda). Vazgeç/Esc ile kapanınca odak düğmeye döner.
 */
export function CollectAction({ line, onOpenChange, onCollected, onReload }: CollectActionProps) {
  const [open, setOpen] = useState(false);
  const trigger = useRef<HTMLButtonElement>(null);
  const restoreFocus = useRef(false);

  useEffect(() => {
    onOpenChange(open);
  }, [open, onOpenChange]);

  useEffect(() => {
    if (open || !restoreFocus.current) return;
    restoreFocus.current = false;
    if (trigger.current?.isConnected === true) trigger.current.focus();
  }, [open]);

  return (
    <>
      <button
        ref={trigger}
        className="sk-btn sk-btn-primary"
        type="button"
        onClick={() => {
          setOpen(true);
        }}
      >
        Tahsil edildi
      </button>
      {open && (
        <CollectDialog
          line={line}
          onCancel={() => {
            restoreFocus.current = true;
            setOpen(false);
          }}
          onDone={(collected) => {
            setOpen(false);
            onOpenChange(false);
            onCollected(collected);
          }}
          onReload={() => {
            setOpen(false);
            onOpenChange(false);
            onReload();
          }}
        />
      )}
    </>
  );
}
