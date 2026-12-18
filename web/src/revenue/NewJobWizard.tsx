// Yeni iş · doğrudan sözleşme sihirbazı — spec 0036 Req 2–3, 5–6, 8, UX ve mockup 0036 (#yeni-is-*).
// Adım 1 sözleşme bilgileri (müşteri, konu, sözleşme tarihi, tutar), adım 2 kazanma sihirbazıyla
// paylaşılan dağıtım adımı ("sözleşme ayı" metinleriyle; plan R4). Önizleme satırları, toplam ve
// sözleşme tutarı sunucudan gelir; önyüz tutarla hesap yapmaz, yalnız biçimlendirir (yasak 7).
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
import type { AllocationPreview } from '../api/client';
import { CustomerPicker, type PickedCustomer } from '../quotes/CustomerPicker';
import { formatAmountFull, formatDate, todayInOrganization } from '../quotes/formatAmount';
import { trapTab } from '../quotes/QuoteTransitions';
import { CONTRACT_ANCHOR, describeField, useAllocationStep, type Alert } from '../quotes/WinWizard';
import {
  contractDateFloor,
  createDirectJob,
  previewDirectJob,
  validateStepOne,
  type CreatedDirectJob,
  type NewJobFieldErrors,
  type NewJobPreviewParams,
  type NewJobStepOneField,
} from './useNewJob';

export const NEW_JOB_TITLE = 'Yeni iş · doğrudan sözleşme';
export const NEW_JOB_ERROR_MESSAGE = 'İş açılamadı. Bağlantınızı kontrol edip tekrar deneyin.';
export const NEW_JOB_CONFIRM_MESSAGE =
  'Yeni bir iş açılır ve gelir planı yazılır. Açılan iş silinemez.';
export const CUSTOMER_EMPTY_MESSAGE =
  "Müşteri bulunamadı. Önce Teklif Hattı › Müşteriler'den ekleyin.";
export const CUSTOMER_HINT = 'Yazdıkça arar; en çok 50 sonuç.';
export const AMOUNT_HINT =
  'Sözleşme tutarı 2. adımda şablona göre gösterilir; aylık tekrarlıda bu tutar aylık bedeldir.';

/** Adım 1 alanlarının sırası: ilk hatalı alana odak. */
const STEP_ONE_FIELDS: readonly NewJobStepOneField[] = ['customerId', 'subject', 'date', 'amount'];

type Busy = 'none' | 'continuing' | 'saving';

/** Alan haritasının adım 1 alanları (diğerleri adım 2'nin). */
function stepOneErrors(fields: Partial<Record<string, string[]>>): NewJobFieldErrors {
  const errors: NewJobFieldErrors = {};
  for (const field of STEP_ONE_FIELDS) {
    const messages = fields[field];
    if (messages !== undefined) errors[field] = messages;
  }
  return errors;
}

function firstField(errors: NewJobFieldErrors): NewJobStepOneField | undefined {
  return STEP_ONE_FIELDS.find((field) => errors[field] !== undefined);
}

interface NewJobWizardProps {
  /** İptal, kapatma ya da Esc: hiçbir şey yazılmaz (Req 2). */
  onCancel: () => void;
  onDone: (job: CreatedDirectJob) => void;
}

export function NewJobWizard({ onCancel, onDone }: NewJobWizardProps) {
  const [today] = useState(() => todayInOrganization());
  const [step, setStep] = useState<1 | 2>(1);
  const [customer, setCustomer] = useState<PickedCustomer | undefined>(undefined);
  const [subject, setSubject] = useState('');
  const [date, setDate] = useState(today);
  const [amount, setAmount] = useState('');
  const [fieldErrors, setFieldErrors] = useState<NewJobFieldErrors>({});
  const [alert, setAlert] = useState<Alert>({ kind: 'none' });
  const [busy, setBusy] = useState<Busy>('none');
  const id = useId();
  const dialogRef = useRef<HTMLDivElement>(null);
  const headingRef = useRef<HTMLHeadingElement>(null);
  const alertRef = useRef<HTMLDivElement>(null);
  const customerRef = useRef<HTMLInputElement>(null);
  const subjectRef = useRef<HTMLInputElement>(null);
  const dateRef = useRef<HTMLInputElement>(null);
  const amountRef = useRef<HTMLInputElement>(null);
  /** Hatadan sonra odaklanacak alan: adım 1 alanı ya da adım 2 alanının kimliği. */
  const pendingFocus = useRef<string | null>(null);
  const saving = busy === 'saving';
  const request = useCallback((params: NewJobPreviewParams) => previewDirectJob(params), []);
  const monthly = useCallback((current: AllocationPreview | undefined) => {
    // Aylık tekrarlıda her satır aylık bedeldir: sunucunun okuduğu tutar gösterilir (Known traps);
    // güncel önizleme yoksa boş: kullanıcının yazdığı metin geri yansıtılmaz (review 1 L-1), bilgi kutusu
    // tutar cümlesini yer tutucusuz kurar (VERIFY 1 V-4).
    const first = current?.lines[0];
    return first !== undefined ? formatAmountFull(first.amount) : '';
  }, []);
  const plan = useAllocationStep({
    id,
    step,
    saving,
    base: { date, amount },
    request,
    anchor: CONTRACT_ANCHOR,
    monthly,
    monthlySource: 'girilen tutar',
    onAlert: setAlert,
  });
  const { fieldElement } = plan;

  // Açılışta ve adım değişince odak adım başlığına (commit içinde; Known traps, React 19).
  useLayoutEffect(() => {
    headingRef.current?.focus();
  }, [step]);

  useEffect(() => {
    // Hatadan sonra ilk hatalı alana odak (alanlar yeniden etkinleştikten sonra).
    if (busy !== 'none' || pendingFocus.current === null) return;
    const field = pendingFocus.current;
    pendingFocus.current = null;
    const refs: Partial<Record<string, HTMLInputElement | null>> = {
      customerId: customerRef.current,
      subject: subjectRef.current,
      date: dateRef.current,
      amount: amountRef.current,
    };
    const input = field in refs ? refs[field] : fieldElement(field);
    input?.focus();
  }, [busy, fieldErrors, plan.errors, step, fieldElement]);

  useEffect(() => {
    // Kayıt hatasında odak uyarıya: pasifleşen düğmeden body'ye düşmez, Esc/Tab çalışır.
    if (busy === 'none' && alert.kind === 'error') alertRef.current?.focus();
  }, [busy, alert]);

  /** Adım 1 alanı değişince o alanın hatası silinir (ötekiler kalır). */
  function clearField(field: NewJobStepOneField) {
    setFieldErrors((current) => {
      if (current[field] === undefined) return current;
      return Object.fromEntries(Object.entries(current).filter(([key]) => key !== field));
    });
  }

  async function handleContinue() {
    if (busy !== 'none') return;
    const errors = validateStepOne({ customerId: customer?.id, subject, date, amount }, today);
    const invalid = firstField(errors);
    if (invalid !== undefined) {
      // İstemci denetimi: istek gitmez, mesajlar alanların yanında (Req 3).
      setFieldErrors(errors);
      setAlert({ kind: 'none' });
      pendingFocus.current = invalid;
      return;
    }
    setBusy('continuing');
    setAlert({ kind: 'none' });
    // "Devam" önizlemeyi girdilerle ister: tarih ve tutar kuralları sunucuda (Req 7).
    const outcome = await plan.loadPreview(plan.params);
    setBusy('none');
    if (outcome === undefined) return;
    if (outcome.kind === 'invalid') {
      const rejected = stepOneErrors(outcome.fields);
      const first = firstField(rejected);
      if (first !== undefined) {
        setFieldErrors(rejected);
        plan.rejectStepOne(outcome.fields);
        setAlert(
          outcome.other.length > 0 ? { kind: 'other', messages: outcome.other } : { kind: 'none' },
        );
        pendingFocus.current = first;
        return;
      }
    }
    setFieldErrors({});
    plan.applyPreview(outcome, plan.paramsKey, plan.rowKeys);
    setStep(2);
  }

  async function handleOpen() {
    // Çift gönderimi istemci önler: kayıt sürerken ikinci istek gitmez (Req 6, öz-eleştiri G1).
    if (busy !== 'none' || customer === undefined) return;
    if (!plan.readyToSave()) return;
    // Odaklı düğme pasifleşince odak body'ye düşer; önce diyalog kabına taşınır.
    dialogRef.current?.focus();
    setBusy('saving');
    setAlert({ kind: 'none' });
    const outcome = await createDirectJob({ ...plan.params, customerId: customer.id, subject });
    if (outcome.kind === 'ok') {
      onDone(outcome.data);
      return;
    }
    setBusy('none');
    if (outcome.kind === 'invalid') {
      const rejected = stepOneErrors(outcome.fields);
      const first = firstField(rejected);
      setFieldErrors(rejected);
      setAlert(
        outcome.other.length > 0 ? { kind: 'other', messages: outcome.other } : { kind: 'none' },
      );
      pendingFocus.current = plan.rejectSave(outcome.fields, first !== undefined);
      if (first !== undefined) {
        // Adım 1 alanı reddedildi: oraya dönülür, hata alanın yanında (girdiler korunur).
        pendingFocus.current = first;
        setStep(1);
      }
      return;
    }
    // Bağlantı ya da sunucu hatası: girdiler korunur, sihirbaz açık kalır (Req 8).
    setAlert({ kind: 'error' });
  }

  function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault();
    event.stopPropagation();
    if (step === 1) void handleContinue();
    else void handleOpen();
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

  const describe = (field: NewJobStepOneField, hint?: string) =>
    describeField(`${id}-${field}`, fieldErrors[field], hint, saving);
  const customerField = describe('customerId', CUSTOMER_HINT);
  const subjectField = describe('subject');
  const dateField = describe('date', `${formatDate(contractDateFloor(today))} ile bugün arası.`);
  const amountField = describe('amount', AMOUNT_HINT);
  const titleId = `${id}-title`;
  const stepId = `${id}-step`;
  const required = <span className="cs-req">(zorunlu)</span>;
  const busyNow = busy !== 'none';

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
            {NEW_JOB_TITLE}
          </h3>
          {step === 1 ? (
            <>
              <div className="fld">
                <label htmlFor={customerField.attrs.id}>Müşteri {required}</label>
                <CustomerPicker
                  id={customerField.attrs.id}
                  inputRef={customerRef}
                  value={customer}
                  onChange={(next) => {
                    setCustomer(next);
                    clearField('customerId');
                  }}
                  disabled={saving}
                  invalid={fieldErrors.customerId !== undefined}
                  describedBy={customerField.attrs['aria-describedby']}
                  emptyMessage={CUSTOMER_EMPTY_MESSAGE}
                />
                {customerField.text}
              </div>
              <div className="fld">
                <label htmlFor={subjectField.attrs.id}>Konu {required}</label>
                <input
                  ref={subjectRef}
                  type="text"
                  autoComplete="off"
                  {...subjectField.attrs}
                  value={subject}
                  onChange={(event) => {
                    setSubject(event.target.value);
                    clearField('subject');
                  }}
                />
                {subjectField.text}
              </div>
              <div className="fld">
                <label htmlFor={dateField.attrs.id}>Sözleşme tarihi {required}</label>
                <input
                  ref={dateRef}
                  type="date"
                  {...dateField.attrs}
                  value={date}
                  onChange={(event) => {
                    setDate(event.target.value);
                    clearField('date');
                  }}
                />
                {dateField.text}
              </div>
              <div className="fld">
                <label htmlFor={amountField.attrs.id}>Tutar (₺, KDV hariç) {required}</label>
                <input
                  ref={amountRef}
                  type="text"
                  inputMode="decimal"
                  autoComplete="off"
                  placeholder="45.000,00"
                  {...amountField.attrs}
                  className={
                    amountField.attrs.className === undefined
                      ? 'num'
                      : `num ${amountField.attrs.className}`
                  }
                  value={amount}
                  onChange={(event) => {
                    setAmount(event.target.value);
                    clearField('amount');
                  }}
                />
                {amountField.text}
              </div>
            </>
          ) : (
            plan.content
          )}
          {alert.kind === 'error' && (
            <div ref={alertRef} className="cs-alert cs-alert-danger" role="alert" tabIndex={-1}>
              <span>{NEW_JOB_ERROR_MESSAGE}</span>
            </div>
          )}
          {alert.kind === 'other' && (
            <div className="cs-alert cs-alert-danger" role="alert">
              {alert.messages.map((message) => (
                <span key={message}>{message}</span>
              ))}
            </div>
          )}
          {step === 2 && <p className="cs-note">{NEW_JOB_CONFIRM_MESSAGE}</p>}
          <div className="cs-actions">
            {step === 1 ? (
              <>
                <button className="sk-btn sk-btn-primary" type="submit" disabled={busyNow}>
                  Devam
                </button>
                <button className="sk-btn" type="button" disabled={busyNow} onClick={onCancel}>
                  İptal
                </button>
              </>
            ) : (
              <>
                <button
                  className="sk-btn sk-btn-primary"
                  type="submit"
                  disabled={saving}
                  aria-disabled={plan.blocked ? true : undefined}
                >
                  {saving ? 'Kaydediliyor…' : 'İş aç'}
                </button>
                <button
                  className="sk-btn"
                  type="button"
                  disabled={saving}
                  onClick={() => {
                    // Adım 1'e dönülür; girdiler korunur.
                    setAlert((current) => (current.kind === 'other' ? { kind: 'none' } : current));
                    setStep(1);
                  }}
                >
                  Geri
                </button>
                <button className="sk-btn" type="button" disabled={saving} onClick={onCancel}>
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
