// Teklifi kazan sihirbazı — spec 0011 Req 1–6, 10–11, UX "Kazan" akışı (mockup 0011 #kazan-*).
// İki adım: kazanma tarihi, sonra dağıtım şablonu ve gelir planı önizlemesi. Önizleme satırları,
// toplam ve sözleşme tutarı sunucudan gelir; önyüz tutarla hesap yapmaz, yalnız biçimlendirir
// (docs/architecture.md, yasak 7). Doğrulamanın son sözü sunucuda: alan mesajları 400 yanıtının
// `errors` haritasından gelir (tarih, taksit sayısı, başlangıç dönemi).
import {
  useCallback,
  useEffect,
  useId,
  useLayoutEffect,
  useRef,
  useState,
  type KeyboardEvent,
  type ReactNode,
  type Ref,
  type SubmitEvent,
} from 'react';
import { createPortal } from 'react-dom';
import type { AllocationPreview, Quote } from '../api/client';
import { formatAmountFull, formatDate, formatPeriod, todayInOrganization } from './formatAmount';
import { genitive, TRANSITION_CONFLICT_MESSAGE, trapTab } from './QuoteTransitions';
import {
  previewWin,
  winQuote,
  type WinField,
  type WinFieldErrors,
  type WinOutcome,
  type WinParams,
  type WinTemplate,
} from './useQuotes';

export const WIN_ERROR_MESSAGE = 'Teklif kazanılamadı. Bağlantınızı kontrol edip tekrar deneyin.';
export const WIN_CONFIRM_MESSAGE =
  'Kazanma geri alınamaz. Yeni bir iş açılır ve gelir planı yazılır.';
export const PREVIEW_INVALID_MESSAGE = 'Önizleme için hataları düzeltin.';
export const REMAINDER_NOTE = 'Bölünemeyen kuruş farkı son taksitte.';
/** Girdi değişikliğinden sonra önizleme bu kadar bekleyip istenir (plan 0011 R7). */
export const PREVIEW_DEBOUNCE_MS = 250;
const DATE_REQUIRED_MESSAGE = 'Kazanma tarihi zorunludur.';
export const PREVIEW_ERROR_MESSAGE = 'Önizleme alınamadı.';
/** Eşit taksite geçildiğinde önerilen taksit sayısı (mockup #kazan-esit-taksit). */
const DEFAULT_INSTALLMENTS = '3';
/** Aylık tekrarlının varsayılan ay sayısı (spec 0032 Req 3). */
const DEFAULT_MONTHS = '12';
/** Aylık tekrarlıda girdi hatalıyken önizlemenin yerinde (spec 0032 Req 7, mockup #kazan-aylik-tekrarli-hata). */
export const RECURRING_INVALID_MESSAGE = 'Hataları düzeltince önizleme görünür.';

const TEMPLATES: readonly { value: WinTemplate; label: string }[] = [
  { value: 'one_time', label: 'Tek seferlik' },
  { value: 'equal_installments', label: 'Eşit aylık taksit' },
  { value: 'recurring', label: 'Aylık tekrarlı' },
  { value: 'manual', label: 'Elle' },
];

/** Adım 2'de alan altında gösterilen hatalar (tarih alanı adım 1'dedir). */
const STEP2_FIELDS: readonly WinField[] = ['template', 'installments', 'startPeriod'];

/** `key`: önizlemenin istendiği girdiler (`paramsKey`); kayıt yalnız güncel önizlemeyle yapılır. */
type PreviewState =
  | { status: 'none' }
  | { status: 'ready'; preview: AllocationPreview; key: string }
  | { status: 'error' };

type Alert =
  | { kind: 'none' }
  | { kind: 'error' }
  | { kind: 'conflict' }
  | { kind: 'other'; messages: string[] };

type Busy = 'none' | 'continuing' | 'saving';

interface WinWizardProps {
  quote: Quote;
  /** İptal, kapatma ya da Esc: hiçbir şey yazılmaz (Req 10). */
  onCancel: () => void;
  onDone: (quote: Quote) => void;
  /** "Teklifi yeniden aç": sihirbaz kapanır, teklif sunucudan yeniden yüklenir. */
  onReload: () => void;
}

export function WinWizard({ quote, onCancel, onDone, onReload }: WinWizardProps) {
  const [step, setStep] = useState<1 | 2>(1);
  const [date, setDate] = useState(() => todayInOrganization());
  const [template, setTemplate] = useState<WinTemplate>('one_time');
  const [installments, setInstallments] = useState(DEFAULT_INSTALLMENTS);
  // Aylık tekrarlının ay sayısı eşit taksitten ayrı tutulur: şablon değişince girdiler korunur (Req 8).
  const [months, setMonths] = useState(DEFAULT_MONTHS);
  // null: başlangıç dönemi kazanma tarihinin ayını izler; kullanıcı seçince seçimi korunur (Req 5).
  const [chosenPeriod, setChosenPeriod] = useState<string | null>(null);
  const [errors, setErrors] = useState<WinFieldErrors>({});
  const [preview, setPreview] = useState<PreviewState>({ status: 'none' });
  const [pending, setPending] = useState(false);
  const [alert, setAlert] = useState<Alert>({ kind: 'none' });
  const [busy, setBusy] = useState<Busy>('none');
  const id = useId();
  const dialogRef = useRef<HTMLDivElement>(null);
  const headingRef = useRef<HTMLHeadingElement>(null);
  const alertRef = useRef<HTMLDivElement>(null);
  const dateRef = useRef<HTMLInputElement>(null);
  const installmentsRef = useRef<HTMLInputElement>(null);
  const periodRef = useRef<HTMLInputElement>(null);
  const pendingFocus = useRef<WinField | null>(null);
  /** Son önizleme isteğinin sırası: eski yanıtlar atılır (plan 0011 R7). */
  const sequence = useRef(0);
  /** Son istenen önizlemenin girdileri; aynı girdiler yeniden istenmez. */
  const requestedKey = useRef<string | null>(null);

  // Dönem, tarihin ilk yedi karakteri (YYYY-AA); tutar hesabı değil, yalnız varsayılan seçim.
  const startPeriod = chosenPeriod ?? date.slice(0, 7);
  const params: WinParams = {
    date,
    template,
    startPeriod,
    ...(template === 'equal_installments' && installments.trim() !== ''
      ? { installments: Number(installments) }
      : {}),
    // Aylık tekrarlıda `installments` ay sayısıdır (spec 0032 plan R5).
    ...(template === 'recurring' && months.trim() !== '' ? { installments: Number(months) } : {}),
  };
  const paramsKey = JSON.stringify(params);
  const saving = busy === 'saving';
  const conflict = alert.kind === 'conflict';
  const step2Invalid = STEP2_FIELDS.some((field) => errors[field] !== undefined);
  // Kullanıcının onayladığı plan ekrandaki plandır (Req 6): önizleme bu girdilerle gelmiş olmalı,
  // yolda yeni bir istek olmamalı (review round 1 F-1).
  const previewCurrent = preview.status === 'ready' && preview.key === paramsKey && !pending;

  // Açılışta ve adım değişince odak adım başlığına (commit içinde; Known traps, React 19).
  useLayoutEffect(() => {
    headingRef.current?.focus();
  }, [step]);

  useEffect(() => {
    // Hata yanıtından sonra ilk hatalı alana odak (alanlar yeniden etkinleştikten sonra).
    if (busy !== 'none' || pendingFocus.current === null) return;
    const field = pendingFocus.current;
    pendingFocus.current = null;
    const input =
      field === 'date'
        ? dateRef.current
        : field === 'installments'
          ? installmentsRef.current
          : field === 'startPeriod'
            ? periodRef.current
            : null;
    input?.focus();
  }, [busy, errors, step]);

  useEffect(() => {
    // Hata ya da çakışmada odak uyarıya: pasifleşen düğmeden body'ye düşmez, Esc/Tab çalışır.
    if (busy === 'none' && (alert.kind === 'error' || alert.kind === 'conflict')) {
      alertRef.current?.focus();
    }
  }, [busy, alert]);

  const loadPreview = useCallback(
    async (next: WinParams): Promise<WinOutcome<AllocationPreview> | undefined> => {
      sequence.current += 1;
      const mine = sequence.current;
      requestedKey.current = JSON.stringify(next);
      const outcome = await previewWin(quote.id, next);
      // Bu arada yeni bir istek başladıysa (ya da girdiler değiştiyse) yanıt atılır.
      if (mine !== sequence.current) return undefined;
      return outcome;
    },
    [quote.id],
  );

  /** Adım 2'deki önizleme yanıtı: tablo, alan hataları, çakışma ya da bağlantı hatası. */
  const applyPreview = useCallback((outcome: WinOutcome<AllocationPreview>, key: string) => {
    setPending(false);
    if (outcome.kind === 'ok') {
      setErrors({});
      setPreview({ status: 'ready', preview: outcome.data, key });
      setAlert((current) => (current.kind === 'other' ? { kind: 'none' } : current));
      return;
    }
    if (outcome.kind === 'invalid') {
      // Tarih alanı adım 1'de: adım 2'de tarih mesajı alanların üstünde söylenir.
      const { date: dateErrors, ...fields } = outcome.fields;
      const other = [...(dateErrors ?? []), ...outcome.other];
      setErrors(fields);
      setPreview({ status: 'none' });
      setAlert(other.length > 0 ? { kind: 'other', messages: other } : { kind: 'none' });
      return;
    }
    if (outcome.kind === 'conflict') {
      setAlert({ kind: 'conflict' });
      return;
    }
    setPreview({ status: 'error' });
  }, []);

  useEffect(() => {
    // Adım 2'de girdiler değişince önizleme PREVIEW_DEBOUNCE_MS sonra yeniden istenir; arada
    // dönen eski yanıtlar atılır (son istek kazanır).
    if (step !== 2 || busy === 'saving' || paramsKey === requestedKey.current) return;
    sequence.current += 1;
    requestedKey.current = null;
    const next = JSON.parse(paramsKey) as WinParams;
    const timer = setTimeout(() => {
      setPending(true);
      void loadPreview(next).then((outcome) => {
        if (outcome !== undefined) applyPreview(outcome, paramsKey);
      });
    }, PREVIEW_DEBOUNCE_MS);
    return () => {
      clearTimeout(timer);
    };
  }, [step, busy, paramsKey, loadPreview, applyPreview]);

  function retryPreview() {
    setPending(true);
    const key = paramsKey;
    void loadPreview(params).then((outcome) => {
      if (outcome !== undefined) applyPreview(outcome, key);
    });
  }

  async function handleContinue() {
    if (busy !== 'none') return;
    if (date === '') {
      // Boş tarih sorguya yazılamaz: istek gönderilmeden alan altında söylenir.
      setErrors({ date: [DATE_REQUIRED_MESSAGE] });
      setAlert({ kind: 'none' });
      pendingFocus.current = 'date';
      return;
    }
    setBusy('continuing');
    setAlert({ kind: 'none' });
    // "Devam" önizlemeyi girdilerle (ilk geçişte varsayılanlarla) ister: tarih kuralları sunucuda.
    const outcome = await loadPreview(params);
    setBusy('none');
    if (outcome === undefined) return;
    if (outcome.kind === 'invalid' && outcome.fields.date !== undefined) {
      setErrors(outcome.fields);
      setPreview({ status: 'none' });
      setAlert(
        outcome.other.length > 0 ? { kind: 'other', messages: outcome.other } : { kind: 'none' },
      );
      pendingFocus.current = 'date';
      return;
    }
    if (outcome.kind === 'conflict') {
      setAlert({ kind: 'conflict' });
      return;
    }
    applyPreview(outcome, paramsKey);
    setStep(2);
  }

  async function handleWin() {
    if (busy !== 'none' || conflict || step2Invalid || !previewCurrent) return;
    // Odaklı düğme pasifleşince odak body'ye düşer; önce diyalog kabına taşınır.
    dialogRef.current?.focus();
    // Yolda önizleme isteği olamaz: `previewCurrent` `!pending` ister (review round 2 F-2).
    setBusy('saving');
    setAlert({ kind: 'none' });
    const outcome = await winQuote(quote.id, { ...params, version: quote.version });
    if (outcome.kind === 'ok') {
      onDone(outcome.data);
      return;
    }
    setBusy('none');
    if (outcome.kind === 'invalid') {
      setErrors(outcome.fields);
      setAlert(
        outcome.other.length > 0 ? { kind: 'other', messages: outcome.other } : { kind: 'none' },
      );
      if (outcome.fields.date !== undefined) {
        // Tarih adım 1'de: oraya dönülür, hata alanın altında (girdiler korunur).
        pendingFocus.current = 'date';
        setStep(1);
      } else {
        setPreview({ status: 'none' });
        pendingFocus.current =
          STEP2_FIELDS.find((field) => outcome.fields[field] !== undefined) ?? null;
      }
      return;
    }
    setAlert({ kind: outcome.kind });
  }

  function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault();
    // Diyalog portalda ama React ağacında panel formunun içinde: gönderim panel formuna kabarmasın.
    event.stopPropagation();
    if (step === 1) void handleContinue();
    else void handleWin();
  }

  function onKeyDown(event: KeyboardEvent<HTMLDivElement>) {
    if (event.key === 'Escape') {
      // Panelin Esc'i çalışmaz: yalnız sihirbaz kapanır (hiçbir şey yazılmaz).
      event.stopPropagation();
      event.nativeEvent.stopImmediatePropagation();
      if (!saving) onCancel();
      return;
    }
    if (event.key !== 'Tab' || dialogRef.current === null) return;
    if (saving) {
      // Kaydedilirken alanlar pasif: odak diyalog kabında kalır, sayfaya çıkmaz.
      event.preventDefault();
      return;
    }
    trapTab(event, dialogRef.current);
  }

  function describe(field: WinField, hint?: string) {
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
      text,
      attrs: {
        id: fieldId,
        disabled: saving,
        className: invalid ? 'is-invalid' : undefined,
        'aria-invalid': invalid ? true : undefined,
        'aria-describedby': invalid || hint !== undefined ? noteId : undefined,
      },
    };
  }

  const titleId = `${id}-title`;
  const stepId = `${id}-step`;
  const required = <span className="cs-req">(zorunlu)</span>;
  const alerts = (
    <>
      {alert.kind === 'error' && (
        <div ref={alertRef} className="cs-alert cs-alert-danger" role="alert" tabIndex={-1}>
          <span>{WIN_ERROR_MESSAGE}</span>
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
    </>
  );

  return createPortal(
    <div className="qt-dialog-back">
      <div
        ref={dialogRef}
        className="qt-dialog qt-dialog-wide"
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        aria-busy={saving}
        tabIndex={-1}
        onKeyDown={onKeyDown}
      >
        <form noValidate onSubmit={handleSubmit}>
          <div className="qt-step" id={stepId}>
            Adım {step}/2
          </div>
          <h3 ref={headingRef} id={titleId} tabIndex={-1} aria-describedby={stepId}>
            Teklifi kazan · {quote.number}
          </h3>
          {step === 1 ? (
            <StepOne
              quote={quote}
              date={date}
              dateRef={dateRef}
              dateField={describe(
                'date',
                quote.sentDate !== undefined
                  ? `Bugün ya da ${formatDate(quote.sentDate)} ile bugün arası.`
                  : undefined,
              )}
              required={required}
              onDate={setDate}
            />
          ) : (
            <StepTwo
              name={`${id}-template`}
              template={template}
              installments={template === 'recurring' ? months : installments}
              monthly={formatAmountFull(quote.amount)}
              revision={quote.currentRevision}
              startPeriod={startPeriod}
              installmentsRef={installmentsRef}
              periodRef={periodRef}
              installmentsField={describe('installments')}
              periodField={describe(
                'startPeriod',
                `Kazanma ayı (${formatPeriod(date.slice(0, 7))}) ile en fazla 12 ay ilerisi.`,
              )}
              templateErrors={errors.template}
              saving={saving}
              invalid={step2Invalid}
              preview={preview}
              pending={pending}
              onTemplate={(next) => {
                setTemplate(next);
                if (next === 'equal_installments' && installments.trim() === '') {
                  setInstallments(DEFAULT_INSTALLMENTS);
                }
              }}
              onInstallments={template === 'recurring' ? setMonths : setInstallments}
              onPeriod={setChosenPeriod}
              onRetry={retryPreview}
            />
          )}
          {alerts}
          {step === 2 && <p className="cs-note">{WIN_CONFIRM_MESSAGE}</p>}
          <div className="cs-actions">
            {step === 1 ? (
              <>
                <button
                  className="sk-btn sk-btn-primary"
                  type="submit"
                  disabled={busy !== 'none' || conflict}
                >
                  Devam
                </button>
                <button
                  className="sk-btn"
                  type="button"
                  disabled={busy !== 'none' || conflict}
                  onClick={onCancel}
                >
                  İptal
                </button>
              </>
            ) : (
              <>
                <button
                  className="sk-btn sk-btn-primary"
                  type="submit"
                  disabled={saving || conflict}
                  aria-disabled={step2Invalid || !previewCurrent ? true : undefined}
                >
                  {saving ? 'Kaydediliyor…' : 'Kazan ve iş aç'}
                </button>
                <button
                  className="sk-btn"
                  type="button"
                  disabled={saving || conflict}
                  onClick={() => {
                    // Adım 1'e dönülür; girdiler korunur.
                    setAlert((current) => (current.kind === 'other' ? { kind: 'none' } : current));
                    setStep(1);
                  }}
                >
                  Geri
                </button>
                <button
                  className="sk-btn"
                  type="button"
                  disabled={saving || conflict}
                  onClick={onCancel}
                >
                  İptal
                </button>
              </>
            )}
          </div>
        </form>
      </div>
    </div>,
    document.body,
  );
}

interface FieldDescription {
  text: ReactNode;
  attrs: {
    id: string;
    disabled: boolean;
    className: string | undefined;
    'aria-invalid': boolean | undefined;
    'aria-describedby': string | undefined;
  };
}

/**
 * Adım 1 — Kazanma: müşteri, teklif tutarı (salt okunur; sözleşme tutarı 2. adımda şablona göre —
 * spec 0032 Req 1), REVİZYONDA uyarısı, kazanma tarihi.
 */
function StepOne({
  quote,
  date,
  dateRef,
  dateField,
  required,
  onDate,
}: {
  quote: Quote;
  date: string;
  dateRef: Ref<HTMLInputElement>;
  dateField: FieldDescription;
  required: ReactNode;
  onDate: (date: string) => void;
}) {
  const draft = quote.status === 'revised' ? quote.draftRevision?.revision : undefined;
  const current = quote.currentRevision;
  return (
    <>
      <dl className="cs-dl">
        <dt>Müşteri</dt>
        <dd>{quote.customerTitle}</dd>
        <dt>Teklif tutarı</dt>
        <dd>
          {/* Geçerli (son gönderilmiş) sürümün tutarı; değiştirilemez (0011 Req 3). Aylık tekrarlıda
              aylık bedeldir, sözleşme tutarını 2. adımda sunucu verir (spec 0032 Req 1–2). */}
          <span className="sk-amount">{formatAmountFull(quote.amount)}</span>
          <div className="qt-sub">
            Geçerli tutar ({current}
            {quote.sentDate !== undefined && `, gönderim ${formatDate(quote.sentDate)}`}). Sözleşme
            tutarı 2. adımda şablona göre gösterilir; aylık tekrarlıda bu tutar aylık bedeldir.
          </div>
        </dd>
      </dl>
      {draft !== undefined && (
        <div className="cs-alert cs-alert-warning" role="note">
          {`${draft} gönderilmedi; sözleşme tutarı ${genitive(current)} tutarıdır. Kazanınca ${draft} "gönderilmedi" olarak kalır.`}
        </div>
      )}
      <div className="fld">
        <label htmlFor={dateField.attrs.id}>Kazanma tarihi {required}</label>
        <input
          ref={dateRef}
          type="date"
          {...dateField.attrs}
          value={date}
          onChange={(event) => {
            onDate(event.target.value);
          }}
        />
        {dateField.text}
      </div>
    </>
  );
}

/** Adım 2 — Gelir planı: şablon, taksit sayısı, başlangıç dönemi ve sunucunun önizlemesi. */
function StepTwo({
  name,
  template,
  installments,
  monthly,
  revision,
  startPeriod,
  installmentsRef,
  periodRef,
  installmentsField,
  periodField,
  templateErrors,
  saving,
  invalid,
  preview,
  pending,
  onTemplate,
  onInstallments,
  onPeriod,
  onRetry,
}: {
  name: string;
  template: WinTemplate;
  /** Eşit taksitte taksit, aylık tekrarlıda ay sayısı (girdi metni). */
  installments: string;
  /** Aylık tekrarlıda aylık bedel: teklifin geçerli tutarı, biçimlenmiş (Req 2). */
  monthly: string;
  revision: string;
  startPeriod: string;
  installmentsRef: Ref<HTMLInputElement>;
  periodRef: Ref<HTMLInputElement>;
  installmentsField: FieldDescription;
  periodField: FieldDescription;
  templateErrors: string[] | undefined;
  saving: boolean;
  invalid: boolean;
  preview: PreviewState;
  pending: boolean;
  onTemplate: (template: WinTemplate) => void;
  onInstallments: (value: string) => void;
  onPeriod: (period: string) => void;
  onRetry: () => void;
}) {
  const equal = template === 'equal_installments';
  const recurring = template === 'recurring';
  const period = (
    <div className="fld">
      <label htmlFor={periodField.attrs.id}>Başlangıç dönemi</label>
      <input
        ref={periodRef}
        type="month"
        {...periodField.attrs}
        value={startPeriod}
        onChange={(event) => {
          onPeriod(event.target.value);
        }}
      />
      {periodField.text}
    </div>
  );
  return (
    <>
      <fieldset className={templateErrors !== undefined ? 'qt-radio is-invalid' : 'qt-radio'}>
        <legend>Dağıtım şablonu</legend>
        {TEMPLATES.map((option) => (
          <label key={option.value}>
            <input
              type="radio"
              name={name}
              value={option.value}
              checked={template === option.value}
              disabled={saving}
              onChange={() => {
                onTemplate(option.value);
              }}
            />{' '}
            {option.label}
          </label>
        ))}
      </fieldset>
      {templateErrors !== undefined && <div className="cs-err">{templateErrors.join(' ')}</div>}
      {recurring && (
        <div className="qt-info">
          Aylık bedel <b>{monthly}</b> — teklifin geçerli tutarı ({revision}). Sözleşme tutarı =
          aylık bedel × ay sayısı.
        </div>
      )}
      {equal || recurring ? (
        <div className="qt-row2">
          <div className="fld">
            <label htmlFor={installmentsField.attrs.id}>
              {recurring ? 'Ay sayısı' : 'Taksit sayısı'}{' '}
              <span className="cs-req">{recurring ? '(2–24)' : '(2–12)'}</span>
            </label>
            <input
              ref={installmentsRef}
              type="number"
              min={2}
              max={recurring ? 24 : 12}
              step={1}
              inputMode="numeric"
              {...installmentsField.attrs}
              value={installments}
              onChange={(event) => {
                onInstallments(event.target.value);
              }}
            />
            {installmentsField.text}
          </div>
          {period}
        </div>
      ) : (
        period
      )}
      {/* Toplamın canlı bölgesi her durumda DOM'da: hata/geçersizden dönüşte de duyurulur (F-6). */}
      <p className="cs-sr" aria-live="polite">
        {!invalid && preview.status === 'ready'
          ? `Toplam ${formatAmountFull(preview.preview.total)}`
          : ''}
      </p>
      {invalid && recurring ? (
        <div className="qt-prev-wrap">
          <table className="qt-prev">
            <caption>Gelir planı önizlemesi</caption>
            <thead>
              <tr>
                <th scope="col">Dönem</th>
                <th scope="col" className="num">
                  Tutar
                </th>
              </tr>
            </thead>
            <tbody>
              <tr>
                <td colSpan={2} className="cs-muted">
                  {RECURRING_INVALID_MESSAGE}
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      ) : invalid ? (
        <p className="cs-note">{PREVIEW_INVALID_MESSAGE}</p>
      ) : preview.status === 'ready' ? (
        <>
          <div className="qt-prev-wrap" aria-busy={pending}>
            <table className="qt-prev">
              <caption>Gelir planı önizlemesi</caption>
              <thead>
                <tr>
                  <th scope="col">Dönem</th>
                  <th scope="col" className="num">
                    Tutar
                  </th>
                </tr>
              </thead>
              <tbody>
                {preview.preview.lines.map((line) => (
                  <tr key={line.period}>
                    <td>
                      {formatPeriod(line.period)} <span className="qt-sub">{line.period}</span>
                    </td>
                    <td className="num">{formatAmountFull(line.amount)}</td>
                  </tr>
                ))}
              </tbody>
              <tfoot>
                {recurring ? (
                  <tr>
                    <th scope="row">Toplam · sözleşme tutarı</th>
                    <td className="num">{formatAmountFull(preview.preview.contractAmount)}</td>
                  </tr>
                ) : (
                  <tr>
                    <th scope="row">Toplam</th>
                    <td className="num">{formatAmountFull(preview.preview.total)}</td>
                  </tr>
                )}
              </tfoot>
            </table>
          </div>
          {recurring ? (
            <div className="qt-sub">
              {/* Ay sayısı önizlemenin istendiği girdiden, aylık bedel teklif tutarından, sözleşme
                  tutarı sunucudan: önyüz çarpmaz (yasak 7). */}
              {`${previewMonths(preview.key)} ay × ${monthly} = ${formatAmountFull(preview.preview.contractAmount)}`}
            </div>
          ) : (
            <div className="qt-sub">
              Sözleşme tutarı {formatAmountFull(preview.preview.contractAmount)}
              {/* Eşitlik sunucunun iki değerinin aynı olmasıdır; önyüz toplama yapmaz. */}
              {preview.preview.total === preview.preview.contractAmount && ' · toplam eşit'}
            </div>
          )}
          {equal && <p className="cs-note">{REMAINDER_NOTE}</p>}
        </>
      ) : preview.status === 'error' ? (
        <div className="qt-hist-error" aria-busy={pending}>
          <span>{PREVIEW_ERROR_MESSAGE}</span>
          <button
            className="sk-btn"
            type="button"
            aria-label="Önizlemeyi yeniden dene"
            disabled={saving}
            onClick={onRetry}
          >
            Yeniden dene
          </button>
        </div>
      ) : null}
    </>
  );
}

/** Önizlemenin istendiği girdilerdeki ay sayısı (`PreviewState.key` = istek girdilerinin JSON'u). */
function previewMonths(key: string): string {
  const params = JSON.parse(key) as WinParams;
  return params.installments === undefined ? '' : String(params.installments);
}

interface WinActionProps {
  quote: Quote;
  /** Birincil düğme olarak çiz (GÖNDERİLDİ paneli; plan 0011 A-3). */
  primary?: boolean;
  /** Panel kaydederken ya da kaydedilmemiş değişiklik varken düğme pasif. */
  disabled?: boolean;
  describedBy?: string | undefined;
  /** Sihirbaz açılıp kapandı (açıkken panelin Esc'i çalışmaz). */
  onOpenChange?: (open: boolean) => void;
  onWon: (quote: Quote) => void;
  onReload: () => void;
}

/**
 * "Kazanıldı" düğmesi ve sihirbaz (GÖNDERİLDİ ve REVİZYONDA; yalnız Sahip ve Satış için çizilir —
 * yetkinin son sözü sunucuda). Sihirbaz kapanınca odak düğmeye döner.
 */
export function WinAction({
  quote,
  primary = false,
  disabled = false,
  describedBy,
  onOpenChange,
  onWon,
  onReload,
}: WinActionProps) {
  const [open, setOpen] = useState(false);
  const trigger = useRef<HTMLButtonElement>(null);
  const restoreFocus = useRef(false);

  useEffect(() => {
    onOpenChange?.(open);
  }, [open, onOpenChange]);

  useEffect(() => {
    if (open || !restoreFocus.current) return;
    restoreFocus.current = false;
    if (trigger.current?.isConnected === true) trigger.current.focus();
  }, [open]);

  if (quote.status !== 'sent' && quote.status !== 'revised') return null;
  return (
    <>
      <button
        ref={trigger}
        className={primary ? 'sk-btn sk-btn-primary' : 'sk-btn'}
        type="button"
        disabled={disabled}
        aria-describedby={describedBy}
        onClick={() => {
          setOpen(true);
        }}
      >
        Kazanıldı
      </button>
      {open && (
        <WinWizard
          quote={quote}
          onCancel={() => {
            restoreFocus.current = true;
            setOpen(false);
          }}
          onDone={(won) => {
            setOpen(false);
            onWon(won);
          }}
          onReload={() => {
            setOpen(false);
            onReload();
          }}
        />
      )}
    </>
  );
}
