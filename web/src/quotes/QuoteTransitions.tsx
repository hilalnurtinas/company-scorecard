// Teklif durum geçişleri — spec 0007 Req 1–6, UX "Teklif paneli" (mockup #teklif-gonder-onay,
// #teklif-kaybedildi-formu, #teklif-vazgecildi-formu, #teklif-gecis-*); spec 0008 Req 1, 3–5
// (mockup 0008 #teklif-revize-onay, #teklif-revizyon-gonder). Geçiş kurallarının ve tarih
// doğrulamasının son sözü sunucuda: alan mesajları 400 yanıtının `errors` haritasından gelir.
import {
  useEffect,
  useId,
  useRef,
  useState,
  type KeyboardEvent,
  type ReactNode,
  type SubmitEvent,
} from 'react';
import { createPortal } from 'react-dom';
import {
  api,
  type LossReason,
  type ProblemDetails,
  type Quote,
  type TransitionQuoteRequest,
} from '../api/client';
import { todayInOrganization } from './formatAmount';

export const TRANSITION_ERROR_MESSAGE =
  'Durum değiştirilemedi. Bağlantınızı kontrol edip tekrar deneyin.';
export const TRANSITION_CONFLICT_MESSAGE =
  'Bu teklif siz işlem yaparken değişti; işleminiz uygulanmadı. Teklifi yeniden açıp güncel durumunu görün.';
const DATE_REQUIRED_MESSAGE = 'Tarih zorunludur.';
const IRREVERSIBLE = 'Bu işlem geri alınamaz.';

export const LOSS_REASONS: readonly { value: LossReason; label: string }[] = [
  { value: 'price', label: 'Fiyat' },
  { value: 'competitor', label: 'Rakip' },
  { value: 'timing', label: 'Zamanlama' },
  { value: 'other', label: 'Diğer' },
];

export function lossReasonLabel(reason: LossReason): string {
  return LOSS_REASONS.find((option) => option.value === reason)?.label ?? reason;
}

type Target = 'sent' | 'revised' | 'lost' | 'abandoned';

interface DialogText {
  title: string;
  submit: string;
  /** Tarih alanının etiketi; revize onayında tarih sorulmaz (kurumun bugünü gider). */
  dateLabel: string | undefined;
  notes: string[];
}

/** "R2" → 2; tanınmayan biçimde undefined. */
export function revisionNumber(revision: string): number | undefined {
  const match = /^R(\d+)$/.exec(revision);
  return match === null ? undefined : Number(match[1]);
}

/** Sayının okunuşuna göre ilgi hâli eki: R0'ın, R1'in, R2'nin, R3'ün, R9'un, R10'un, R40'ın. */
export function genitive(revision: string): string {
  const n = revisionNumber(revision);
  if (n === undefined) return `${revision}'in`;
  const ones = ['ın', 'in', 'nin', 'ün', 'ün', 'in', 'nın', 'nin', 'in', 'un'];
  const tens = ['', 'un', 'nin', 'un', 'ın', 'nin', 'ın', 'in', 'in', 'ın'];
  let suffix: string;
  if (n % 10 !== 0 || n === 0) suffix = ones[n % 10] ?? 'in';
  else if (n % 100 !== 0) suffix = tens[(n / 10) % 10] ?? 'in';
  else if (n % 1000 !== 0) suffix = 'ün';
  else suffix = 'in';
  return `${revision}'${suffix}`;
}

/**
 * Revizyon açılırken gönderilen tarih (sözleşmede `date` zorunlu, revize onayında tarih sorulmaz):
 * kurumun bugünü. Sunucu yalnız "bugünden ileri olamaz" diye doğrular, saklamaz (plan 0008, A-5).
 */
function revisionOpenDate(): string {
  return todayInOrganization();
}

/** Açılacak revizyon: geçerli sürümden bir sonraki (GÖNDERİLDİ'de her sürüm gönderilmiştir). */
export function nextRevision(quote: Quote): string {
  const n = revisionNumber(quote.currentRevision);
  return n === undefined ? 'Yeni sürüm' : `R${String(n + 1)}`;
}

function dialogText(target: Target, quote: Quote): DialogText {
  switch (target) {
    case 'sent': {
      if (quote.status === 'revised') {
        const draft = quote.draftRevision?.revision ?? 'Revizyon';
        return {
          title: 'Revizyonu gönder',
          submit: 'Revizyonu gönder',
          dateLabel: 'Gönderim tarihi',
          notes: [`${draft} gönderilince donar ve geçerli sürüm olur. ${IRREVERSIBLE}`],
        };
      }
      return {
        title: 'Teklifi gönder',
        submit: 'Gönder',
        dateLabel: 'Gönderim tarihi',
        notes: [`Gönderildikten sonra teklif düzenlenemez. ${IRREVERSIBLE}`],
      };
    }
    case 'revised':
      return {
        title: 'Teklifi revize et',
        submit: 'Revize et',
        dateLabel: undefined,
        notes: [
          `${nextRevision(quote)} açılır ve düzenlenebilir. Gönderilene kadar müşteriye giden tutar ${genitive(quote.currentRevision)} tutarıdır.`,
          'Revizyon iptal edilemez; gönderilir ya da teklif kapatılır.',
        ],
      };
    case 'lost':
      return {
        title: 'Kaybedildi olarak kapat',
        submit: 'Kaybedildi olarak kapat',
        dateLabel: 'Kapanış tarihi',
        notes: [IRREVERSIBLE],
      };
    case 'abandoned':
      return {
        title: 'Vazgeçildi olarak kapat',
        submit: 'Vazgeçildi olarak kapat',
        dateLabel: 'Kapanış tarihi',
        notes: [IRREVERSIBLE],
      };
  }
}

type Field = 'lossReason' | 'note' | 'date';
type FieldErrors = Partial<Record<Field, string[]>>;
/** Formdaki sıra: hata yanıtından sonra ilk hatalı alana odaklanılır. */
const FIELD_ORDER: readonly Field[] = ['lossReason', 'note', 'date'];

/** Sunucunun alan anahtarı ("Date", "$.lossReason", "note") → form alanı. */
function fieldOf(key: string): Field | undefined {
  const base = key.replace(/^\$\./, '');
  const name = base.charAt(0).toLowerCase() + base.slice(1);
  return (FIELD_ORDER as readonly string[]).includes(name) ? (name as Field) : undefined;
}

type Outcome =
  | { kind: 'done'; quote: Quote }
  | { kind: 'invalid'; fields: FieldErrors; other: string[] }
  | { kind: 'conflict' }
  | { kind: 'error' };

async function transition(id: string, body: TransitionQuoteRequest): Promise<Outcome> {
  try {
    const { data, error, response }: { data?: Quote; error?: ProblemDetails; response: Response } =
      await api.POST('/api/quotes/{id}/transitions', { params: { path: { id } }, body });
    if (data !== undefined) return { kind: 'done', quote: data };
    if (response.status === 400 && error?.errors !== undefined) {
      const fields: FieldErrors = {};
      const other: string[] = [];
      for (const [key, messages] of Object.entries(error.errors)) {
        const field = fieldOf(key);
        if (field === undefined) other.push(...messages);
        else fields[field] = [...new Set([...(fields[field] ?? []), ...messages])];
      }
      return { kind: 'invalid', fields, other };
    }
    // Teklif bu arada değişti, durumu artık bu geçişe izin vermiyor ya da teklif yok (404):
    // güncel hali yeniden açılarak görülür.
    if (
      response.status === 404 ||
      (response.status === 409 &&
        (error?.code === 'quote.concurrency_conflict' ||
          error?.code === 'quote.invalid_transition' ||
          error?.code === 'quote.not_editable'))
    ) {
      return { kind: 'conflict' };
    }
    return { kind: 'error' };
  } catch {
    return { kind: 'error' };
  }
}

const FOCUSABLE =
  'button:not([disabled]), input:not([disabled]), textarea:not([disabled]), select:not([disabled]), [tabindex]:not([tabindex="-1"])';

/**
 * Sekme durakları: aynı adlı radyo grubu tek duraktır (seçili radyo; seçili yoksa ilki), böylece
 * odak tuzağının ilk/son öğesi tarayıcının Tab sırasıyla örtüşür.
 */
function tabStops(elements: HTMLElement[]): HTMLElement[] {
  return elements.filter((element) => {
    if (!(element instanceof HTMLInputElement) || element.type !== 'radio' || element.name === '')
      return true;
    const group = elements.filter(
      (other): other is HTMLInputElement =>
        other instanceof HTMLInputElement && other.type === 'radio' && other.name === element.name,
    );
    const stop = group.find((radio) => radio.checked) ?? group[0];
    return stop === element;
  });
}

/**
 * Odak tuzağı (Tab tuşunda çağrılır): Tab ve Shift+Tab diyalog içinde döner. Odak bir sekme
 * durağında değilse (diyalog kabı, uyarı, adım başlığı) Shift+Tab son durağa gider. Geçiş
 * diyalogları ve kazanma sihirbazı (spec 0011) ortak kullanır.
 */
export function trapTab(event: KeyboardEvent<HTMLElement>, container: HTMLElement): void {
  const focusable = tabStops([...container.querySelectorAll<HTMLElement>(FOCUSABLE)]);
  const first = focusable[0];
  const last = focusable.at(-1);
  if (first === undefined || last === undefined) return;
  const active = document.activeElement;
  const offStop = !focusable.some((element) => element === active);
  if (event.shiftKey && (active === first || offStop)) {
    event.preventDefault();
    last.focus();
  } else if (!event.shiftKey && active === last) {
    event.preventDefault();
    first.focus();
  }
}

interface TransitionDialogProps {
  target: Target;
  quote: Quote;
  onCancel: () => void;
  onDone: (quote: Quote) => void;
  /** "Teklifi yeniden aç": diyalog kapanır, teklif sunucudan yeniden yüklenir. */
  onReload: () => void;
}

type Alert =
  | { kind: 'none' }
  | { kind: 'error' }
  | { kind: 'conflict' }
  | { kind: 'other'; messages: string[] };

function TransitionDialog({ target, quote, onCancel, onDone, onReload }: TransitionDialogProps) {
  const dialog = dialogText(target, quote);
  const [date, setDate] = useState(() => todayInOrganization());
  const [lossReason, setLossReason] = useState<LossReason | ''>('');
  const [note, setNote] = useState('');
  const [errors, setErrors] = useState<FieldErrors>({});
  const [alert, setAlert] = useState<Alert>({ kind: 'none' });
  const [saving, setSaving] = useState(false);
  const id = useId();
  const dialogRef = useRef<HTMLDivElement>(null);
  const dateRef = useRef<HTMLInputElement>(null);
  const noteRef = useRef<HTMLTextAreaElement>(null);
  const reasonRef = useRef<HTMLInputElement>(null);
  const submitRef = useRef<HTMLButtonElement>(null);
  const pendingFocus = useRef<Field | null>(null);
  const alertRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    // Açılışta odak ilk alana: kayıp nedeni, açıklama ya da gönderim tarihi; alansız revize
    // onayında onay düğmesine.
    (target === 'lost'
      ? reasonRef.current
      : target === 'abandoned'
        ? noteRef.current
        : target === 'revised'
          ? submitRef.current
          : dateRef.current
    )?.focus();
  }, [target]);

  useEffect(() => {
    if (saving || pendingFocus.current === null) return;
    const field = pendingFocus.current;
    pendingFocus.current = null;
    if (field === 'lossReason') reasonRef.current?.focus();
    else if (field === 'note') noteRef.current?.focus();
    else dateRef.current?.focus();
  }, [saving, errors]);

  useEffect(() => {
    // Hata ya da çakışmada odak uyarıya: pasifleşen gönder düğmesinden body'ye düşmez, Esc/Tab
    // diyalogda çalışmaya devam eder.
    if (!saving && (alert.kind === 'error' || alert.kind === 'conflict')) alertRef.current?.focus();
  }, [saving, alert]);

  function onKeyDown(event: KeyboardEvent<HTMLDivElement>) {
    if (event.key === 'Escape') {
      // Panelin Esc'i çalışmaz: yalnız diyalog kapanır.
      event.stopPropagation();
      event.nativeEvent.stopImmediatePropagation();
      if (!saving) onCancel();
      return;
    }
    if (event.key !== 'Tab' || dialogRef.current === null) return;
    if (saving) {
      // Kaydedilirken alanlar pasif: odak diyalog kabında kalır, sayfaya çıkmaz (VERIFY round 1 F-1).
      event.preventDefault();
      return;
    }
    // Odak tuzağı: Tab ve Shift+Tab diyalog içinde döner; uyarı ya da kabın kendisi odaktaysa
    // (kaydetme sonrası, etkileşimsiz alana tıklama) Shift+Tab son öğeye gider.
    trapTab(event, dialogRef.current);
  }

  async function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault();
    // Diyalog portalda ama React ağacında panel formunun içinde: gönderim olayı panel formuna
    // kabarıp onu da kaydetmesin.
    event.stopPropagation();
    if (saving) return;
    if (date === '') {
      // Boş tarih gövdeye yazılamaz: istek gönderilmeden alan altında söylenir.
      setErrors({ date: [DATE_REQUIRED_MESSAGE] });
      setAlert({ kind: 'none' });
      pendingFocus.current = 'date';
      return;
    }
    const body: TransitionQuoteRequest = {
      target,
      date: target === 'revised' ? revisionOpenDate() : date,
      version: quote.version,
    };
    if (target === 'lost' && lossReason !== '') body.lossReason = lossReason;
    const closing = target === 'lost' || target === 'abandoned';
    if (closing && note.trim() !== '') body.note = note;
    // Odaklı gönder düğmesi pasifleşince odak body'ye düşer; önce diyalog kabına taşınır.
    dialogRef.current?.focus();
    setSaving(true);
    setAlert({ kind: 'none' });
    const outcome = await transition(quote.id, body);
    if (outcome.kind === 'done') {
      onDone(outcome.quote);
      return;
    }
    if (outcome.kind === 'invalid' && target === 'revised') {
      // Revize onayında alan yok: her mesaj diyaloğun üstünde gösterilir.
      const messages = [...Object.values(outcome.fields).flat(), ...outcome.other];
      setErrors({});
      setAlert({ kind: 'other', messages });
    } else if (outcome.kind === 'invalid') {
      setErrors(outcome.fields);
      setAlert(
        outcome.other.length > 0 ? { kind: 'other', messages: outcome.other } : { kind: 'none' },
      );
      pendingFocus.current =
        FIELD_ORDER.find((field) => outcome.fields[field] !== undefined) ?? null;
    } else {
      setErrors({});
      setAlert({ kind: outcome.kind });
    }
    setSaving(false);
  }

  function describe(field: Field, hint?: string) {
    const fieldId = `${id}-${field}`;
    const fieldErrors = errors[field];
    const invalid = fieldErrors !== undefined;
    const noteId = `${fieldId}-${invalid ? 'err' : 'hint'}`;
    const text: ReactNode = invalid ? (
      <div className="cs-err" id={noteId}>
        {fieldErrors.join(' ')}
      </div>
    ) : hint !== undefined ? (
      <div className="cs-hint" id={noteId}>
        {hint}
      </div>
    ) : null;
    return {
      id: fieldId,
      invalid,
      text,
      describedBy: invalid || hint !== undefined ? noteId : undefined,
    };
  }

  const titleId = `${id}-title`;
  const reason = describe('lossReason');
  const noteField = describe(
    'note',
    target === 'lost'
      ? '"Diğer" seçilirse zorunlu; en çok 500 karakter.'
      : 'İsteğe bağlı; en çok 500 karakter.',
  );
  const dateField = describe('date');
  const required = <span className="cs-req"> (zorunlu)</span>;

  return createPortal(
    <div className="qt-dialog-back">
      <div
        ref={dialogRef}
        className="qt-dialog"
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        aria-busy={saving}
        tabIndex={-1}
        onKeyDown={onKeyDown}
      >
        <form noValidate onSubmit={(event) => void handleSubmit(event)}>
          <h3 id={titleId}>{dialog.title}</h3>
          {alert.kind === 'error' && (
            <div ref={alertRef} className="cs-alert cs-alert-danger" role="alert" tabIndex={-1}>
              <span>{TRANSITION_ERROR_MESSAGE}</span>
            </div>
          )}
          {alert.kind === 'conflict' && (
            <div ref={alertRef} className="cs-alert cs-alert-warning" role="alert" tabIndex={-1}>
              <span>{TRANSITION_CONFLICT_MESSAGE}</span>
              <button className="sk-btn" type="button" onClick={onReload}>
                Teklifi yeniden aç
              </button>
            </div>
          )}
          {alert.kind === 'other' && (
            <div className="cs-alert cs-alert-danger" role="alert">
              {alert.messages.map((message) => (
                <span key={message}>{message}</span>
              ))}
            </div>
          )}
          {target === 'lost' && (
            <fieldset
              className={reason.invalid ? 'qt-radio is-invalid' : 'qt-radio'}
              aria-describedby={reason.describedBy}
            >
              <legend>
                {/* Boşluk span dışında: legend adı "Kayıp nedeni (zorunlu)" olarak hesaplansın. */}
                Kayıp nedeni <span className="cs-req">(zorunlu)</span>
              </legend>
              {LOSS_REASONS.map((option, index) => (
                <label key={option.value}>
                  <input
                    ref={index === 0 ? reasonRef : undefined}
                    type="radio"
                    name={`${id}-reason`}
                    value={option.value}
                    checked={lossReason === option.value}
                    disabled={saving}
                    aria-invalid={reason.invalid ? true : undefined}
                    onChange={() => {
                      setLossReason(option.value);
                    }}
                  />{' '}
                  {option.label}
                </label>
              ))}
            </fieldset>
          )}
          {target === 'lost' && reason.text}
          {(target === 'lost' || target === 'abandoned') && (
            <div className="fld">
              <label htmlFor={noteField.id}>Açıklama</label>
              <textarea
                ref={noteRef}
                id={noteField.id}
                className={noteField.invalid ? 'is-invalid' : undefined}
                aria-invalid={noteField.invalid ? true : undefined}
                aria-describedby={noteField.describedBy}
                disabled={saving}
                value={note}
                onChange={(event) => {
                  setNote(event.target.value);
                }}
              />
              {noteField.text}
            </div>
          )}
          {dialog.dateLabel !== undefined && (
            <div className="fld">
              <label htmlFor={dateField.id}>
                {dialog.dateLabel}
                {required}
              </label>
              <input
                ref={dateRef}
                id={dateField.id}
                type="date"
                className={dateField.invalid ? 'is-invalid' : undefined}
                aria-invalid={dateField.invalid ? true : undefined}
                aria-describedby={dateField.describedBy}
                disabled={saving}
                value={date}
                onChange={(event) => {
                  setDate(event.target.value);
                }}
              />
              {dateField.text}
            </div>
          )}
          {dialog.notes.map((text) => (
            <p key={text} className="cs-note">
              {text}
            </p>
          ))}
          <div className="cs-actions">
            <button
              ref={submitRef}
              className="sk-btn sk-btn-primary"
              type="submit"
              disabled={saving}
            >
              {saving ? 'Kaydediliyor…' : dialog.submit}
            </button>
            <button className="sk-btn" type="button" disabled={saving} onClick={onCancel}>
              İptal
            </button>
          </div>
        </form>
      </div>
    </div>,
    document.body,
  );
}

interface Action {
  target: Target;
  label: string;
  primary?: boolean;
}

const ACTIONS: Partial<Record<Quote['status'], Action[]>> = {
  draft: [
    { target: 'sent', label: 'Gönder' },
    { target: 'abandoned', label: 'Vazgeçildi' },
  ],
  sent: [
    // Birincil düğme "Kazanıldı"dır (spec 0011 mockup; plan 0011 A-3).
    { target: 'revised', label: 'Revize et' },
    { target: 'lost', label: 'Kaybedildi' },
    { target: 'abandoned', label: 'Vazgeçildi' },
  ],
  // REVİZYONDA: taslak sürüm gönderilir ya da teklif kapatılır; revizyon iptali yok (spec 0008 Req 5).
  revised: [
    { target: 'sent', label: 'Revizyonu gönder' },
    { target: 'lost', label: 'Kaybedildi' },
    { target: 'abandoned', label: 'Vazgeçildi' },
  ],
};

interface QuoteTransitionsProps {
  quote: Quote;
  /** Panel kaydederken ya da kaydedilmemiş değişiklik varken düğmeler pasif. */
  disabled?: boolean;
  /** Düğmelerin neden pasif olduğunu söyleyen ipucunun kimliği. */
  describedBy?: string | undefined;
  /** Diyalog açılıp kapandı (açıkken panelin Esc'i çalışmaz). */
  onOpenChange?: (open: boolean) => void;
  onTransitioned: (quote: Quote) => void;
  onReload: () => void;
}

/**
 * Teklifin durumuna göre geçiş düğmeleri (TASLAK: Gönder · Vazgeçildi; GÖNDERİLDİ: Revize et ·
 * Kaybedildi · Vazgeçildi; REVİZYONDA: Revizyonu gönder · Kaybedildi · Vazgeçildi; kapalı: yok) ve
 * onay/kapanış diyaloğu. Yalnız Sahip ve Satış için gösterilir; yetkinin
 * son sözü sunucuda. Düğmeler çağıranın eylem satırına yerleşir (sarmalayıcı yok).
 */
export function QuoteTransitions({
  quote,
  disabled = false,
  describedBy,
  onOpenChange,
  onTransitioned,
  onReload,
}: QuoteTransitionsProps) {
  const [open, setOpen] = useState<Target | null>(null);
  const trigger = useRef<HTMLButtonElement | null>(null);
  const restoreFocus = useRef(false);

  useEffect(() => {
    onOpenChange?.(open !== null);
  }, [open, onOpenChange]);

  useEffect(() => {
    // Diyalog kapanınca odak onu açan düğmeye döner.
    if (open !== null || !restoreFocus.current) return;
    restoreFocus.current = false;
    if (trigger.current?.isConnected === true) trigger.current.focus();
  }, [open]);

  const actions = ACTIONS[quote.status] ?? [];
  return (
    <>
      {actions.map((action) => (
        <button
          key={action.target}
          className={action.primary === true ? 'sk-btn sk-btn-primary' : 'sk-btn'}
          type="button"
          disabled={disabled}
          aria-describedby={describedBy}
          onClick={(event) => {
            trigger.current = event.currentTarget;
            setOpen(action.target);
          }}
        >
          {action.label}
        </button>
      ))}
      {open !== null && (
        <TransitionDialog
          target={open}
          quote={quote}
          onCancel={() => {
            restoreFocus.current = true;
            setOpen(null);
          }}
          onDone={(updated) => {
            setOpen(null);
            onTransitioned(updated);
          }}
          onReload={() => {
            setOpen(null);
            onReload();
          }}
        />
      )}
    </>
  );
}
