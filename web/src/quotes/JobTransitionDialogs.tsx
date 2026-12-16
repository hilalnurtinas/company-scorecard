// İş geçiş diyalogları — spec 0031 Req 4, 5, 12, 13, UX "Tamamlama diyaloğu" ve "İptal diyaloğu"
// durumları (mockup 0031 #tamamla-*, #iptal-*). Tek adım: etkiler ve (iptalde) gerekçe. Satır
// sayıları ve tutarlar sunucunun `lineSummary`'sinden gelir; önyüz saymaz, toplamaz, yalnız
// biçimlendirir (docs/architecture.md, yasak 7; plan 0031 R8). Gerekçe kurallarının son sözü
// sunucuda: alan mesajı 400 `errors.reason`'dan da gelir.
import {
  useCallback,
  useEffect,
  useId,
  useLayoutEffect,
  useRef,
  useState,
  type KeyboardEvent,
  type ReactNode,
  type RefObject,
  type SubmitEvent,
} from 'react';
import { createPortal } from 'react-dom';
import type { Job, JobEndPreview } from '../api/client';
import { formatAmountFull, formatPeriod, todayInOrganization } from './formatAmount';
import { trapTab } from './QuoteTransitions';
import {
  cancelJob,
  completeJob,
  endJob,
  previewJobEnd,
  type JobEndPreviewOutcome,
  type JobTransitionOutcome,
} from './useQuotes';

export const COMPLETE_ERROR_MESSAGE = 'İş tamamlanamadı. Bağlantınızı kontrol edip tekrar deneyin.';
export const CANCEL_ERROR_MESSAGE = 'İş iptal edilemedi. Bağlantınızı kontrol edip tekrar deneyin.';
export const COMPLETE_CONFLICT_MESSAGE = 'Bu iş siz işlem yaparken değişti. İş tamamlanmadı.';
export const CANCEL_CONFLICT_MESSAGE = 'Bu iş siz işlem yaparken değişti. İş iptal edilmedi.';
export const JOB_COMPLETED_MESSAGE = 'İş tamamlandı.';
export const JOB_CANCELLED_MESSAGE = 'İş iptal edildi.';
export const END_ERROR_MESSAGE = 'İş sonlandırılamadı. Bağlantınızı kontrol edip tekrar deneyin.';
export const END_CONFLICT_MESSAGE = 'Bu iş siz işlem yaparken değişti. İş sonlandırılmadı.';
export const JOB_ENDED_MESSAGE = 'İş sonlandırıldı.';
export const END_PREVIEW_HIDDEN_MESSAGE = 'Hatayı düzeltince önizleme görünür.';
export const END_PREVIEW_ERROR_MESSAGE = 'Önizleme alınamadı.';
export const END_PREVIEW_WAITING_MESSAGE = 'Önizleme bekleniyor.';
/** Son ay değişince önizleme bu kadar sonra istenir (kazanma sihirbazı deseni). */
export const END_PREVIEW_DEBOUNCE_MS = 250;
export const REASON_REQUIRED_MESSAGE = 'İptal gerekçesini yazın.';
export const REASON_TOO_LONG_MESSAGE = 'Gerekçe en fazla 500 karakter olabilir.';
/** Gerekçe üst sınırı (kırpılmış; spec 0031 Req 5) — sunucu da aynı kuralı uygular. */
export const REASON_MAX_LENGTH = 500;

type Alert =
  | { kind: 'none' }
  | { kind: 'error' }
  | { kind: 'conflict' }
  | { kind: 'other'; messages: string[] };

interface JobDialogProps {
  job: Job;
  /** Teklifin müşterisi (işin özeti; spec 0031 Req 4, 5). */
  customerTitle: string;
  /** Vazgeç, Esc ya da çakışmada "Kapat": hiçbir şey yazılmaz (Req 12). */
  onCancel: () => void;
  /** Geçiş yazıldı: sunucunun döndürdüğü iş. */
  onDone: (job: Job) => void;
  /** "İşi yeniden aç": diyalog kapanır, iş sunucudan yeniden yüklenir (Req 13). */
  onReload: () => void;
}

/** Diyalog kabı: portal, odak tuzağı, Esc (kayıt sürerken kapanmaz). */
function DialogFrame({
  dialogRef,
  titleId,
  wide,
  saving,
  onEscape,
  children,
}: {
  dialogRef: RefObject<HTMLDivElement | null>;
  titleId: string;
  wide: boolean;
  saving: boolean;
  onEscape: () => void;
  children: ReactNode;
}) {
  function onKeyDown(event: KeyboardEvent<HTMLDivElement>) {
    if (event.key === 'Escape') {
      // Panelin Esc'i çalışmaz: yalnız diyalog kapanır (hiçbir şey yazılmaz).
      event.stopPropagation();
      event.nativeEvent.stopImmediatePropagation();
      if (!saving) onEscape();
      return;
    }
    if (event.key !== 'Tab' || dialogRef.current === null) return;
    if (saving) {
      // Kaydedilirken düğmeler (ve gerekçe) pasif: odak diyalog kabında kalır.
      event.preventDefault();
      return;
    }
    trapTab(event, dialogRef.current);
  }

  return createPortal(
    <div className="qt-dialog-back">
      <div
        ref={dialogRef}
        className={wide ? 'qt-dialog qt-dialog-wide' : 'qt-dialog'}
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        aria-busy={saving}
        tabIndex={-1}
        onKeyDown={onKeyDown}
      >
        {children}
      </div>
    </div>,
    document.body,
  );
}

/** Çakışma görünümü (mockup #tamamla-cakisma, #iptal-cakisma): hiçbir şey yazılmadı. */
function ConflictView({
  headingRef,
  titleId,
  message,
  onCancel,
  onReload,
}: {
  headingRef: RefObject<HTMLHeadingElement | null>;
  titleId: string;
  message: string;
  onCancel: () => void;
  onReload: () => void;
}) {
  return (
    <>
      <h3 ref={headingRef} id={titleId} tabIndex={-1}>
        İş değişti
      </h3>
      <div className="cs-alert cs-alert-warning" role="alert">
        <span>{message}</span>
      </div>
      <div className="cs-actions">
        <button className="sk-btn" type="button" onClick={onCancel}>
          Kapat
        </button>
        <button className="sk-btn" type="button" onClick={onReload}>
          İşi yeniden aç
        </button>
      </div>
    </>
  );
}

/**
 * "İŞ-007 · Kartal Makine Ltd. · Sözleşme ₺360.000,00 · 4 satır" (Req 4, 5); sonlandırmada
 * "Planlanan" (spec 0034, mockup #sonlandir-onay).
 */
function JobSummary({
  job,
  customerTitle,
  amountLabel = 'Sözleşme',
}: {
  job: Job;
  customerTitle: string;
  amountLabel?: string;
}) {
  return (
    <div className="rv-sum">
      <b>{job.number}</b> · {customerTitle} · {amountLabel}{' '}
      <b>{formatAmountFull(job.contractAmount)}</b> · {job.lines.length} satır
    </div>
  );
}

function OtherAlert({ alert }: { alert: Alert }) {
  if (alert.kind !== 'other') return null;
  return (
    <div className="cs-alert cs-alert-danger" role="alert">
      {alert.messages.map((message) => (
        <span key={message}>{message}</span>
      ))}
    </div>
  );
}

/** "İşi tamamla" diyaloğu (spec 0031 Req 4; mockup #tamamla-onay, -kaydediliyor, -hata, -cakisma). */
export function CompleteJobDialog({
  job,
  customerTitle,
  onCancel,
  onDone,
  onReload,
}: JobDialogProps) {
  const [alert, setAlert] = useState<Alert>({ kind: 'none' });
  const [saving, setSaving] = useState(false);
  const id = useId();
  const dialogRef = useRef<HTMLDivElement>(null);
  const headingRef = useRef<HTMLHeadingElement>(null);
  const alertRef = useRef<HTMLDivElement>(null);
  const conflict = alert.kind === 'conflict';

  // Açılışta ve çakışmada odak başlıkta (commit içinde; Known traps, React 19).
  useLayoutEffect(() => {
    headingRef.current?.focus();
  }, [conflict]);

  useEffect(() => {
    // Bağlantı hatasında odak uyarıya: pasifleşen düğmeden body'ye düşmez, Esc/Tab çalışır.
    if (!saving && alert.kind === 'error') alertRef.current?.focus();
  }, [saving, alert]);

  async function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault();
    event.stopPropagation();
    if (saving || conflict) return;
    // Odaklı düğme pasifleşince odak body'ye düşer; önce diyalog kabına taşınır.
    dialogRef.current?.focus();
    setSaving(true);
    setAlert({ kind: 'none' });
    const outcome = await completeJob(job.id, job.version);
    if (outcome.kind === 'ok') {
      onDone(outcome.job);
      return;
    }
    setSaving(false);
    setAlert(alertOf(outcome));
  }

  const titleId = `${id}-title`;
  return (
    <DialogFrame
      dialogRef={dialogRef}
      titleId={titleId}
      wide={!conflict}
      saving={saving}
      onEscape={onCancel}
    >
      {conflict ? (
        <ConflictView
          headingRef={headingRef}
          titleId={titleId}
          message={COMPLETE_CONFLICT_MESSAGE}
          onCancel={onCancel}
          onReload={onReload}
        />
      ) : (
        <form noValidate onSubmit={(event) => void handleSubmit(event)}>
          <h3 ref={headingRef} id={titleId} tabIndex={-1}>
            İşi tamamla
          </h3>
          <JobSummary job={job} customerTitle={customerTitle} />
          <ul className="rv-confirm">
            <li className="strong">
              Tüm satırlar tahsil edildi: {formatAmountFull(job.lineSummary.collectedAmount)}.
            </li>
            <li>İş TAMAMLANDI olur; satırlarında tahsilat ve tahsilat geri alma yapılamaz.</li>
            <li className="warn">
              Bu işlem geri alınamaz. Yanlış girilmiş bir tahsilat varsa önce onu düzeltin.
            </li>
          </ul>
          {alert.kind === 'error' && (
            <div ref={alertRef} className="cs-alert cs-alert-danger" role="alert" tabIndex={-1}>
              <span>{COMPLETE_ERROR_MESSAGE}</span>
            </div>
          )}
          <OtherAlert alert={alert} />
          <div className="cs-actions">
            <button className="sk-btn" type="button" disabled={saving} onClick={onCancel}>
              Vazgeç
            </button>
            <button className="sk-btn sk-btn-primary" type="submit" disabled={saving}>
              {saving ? 'Tamamlanıyor…' : 'İşi tamamla'}
            </button>
          </div>
        </form>
      )}
    </DialogFrame>
  );
}

/**
 * Gerekçenin istemci denetimi (spec 0031 Req 5, AC-5): kırpılmış, boş değil, en çok 500 karakter;
 * yalnız boşluk boş sayılır. Sunucu aynı kuralı yeniden uygular.
 */
export function validateCancelReason(reason: string): string | null {
  const trimmed = reason.trim();
  if (trimmed === '') return REASON_REQUIRED_MESSAGE;
  if (trimmed.length > REASON_MAX_LENGTH) return REASON_TOO_LONG_MESSAGE;
  return null;
}

/** "İşi iptal et" diyaloğu (spec 0031 Req 5; mockup #iptal-onay, -dogrulama-hatasi, -kaydediliyor, -hata, -cakisma). */
export function CancelJobDialog({
  job,
  customerTitle,
  onCancel,
  onDone,
  onReload,
}: JobDialogProps) {
  const [reason, setReason] = useState('');
  const [reasonErrors, setReasonErrors] = useState<string[]>([]);
  const [alert, setAlert] = useState<Alert>({ kind: 'none' });
  const [saving, setSaving] = useState(false);
  const id = useId();
  const dialogRef = useRef<HTMLDivElement>(null);
  const headingRef = useRef<HTMLHeadingElement>(null);
  const reasonRef = useRef<HTMLTextAreaElement>(null);
  const alertRef = useRef<HTMLDivElement>(null);
  const focusReason = useRef(false);
  const conflict = alert.kind === 'conflict';
  const summary = job.lineSummary;

  // Açılışta odak gerekçede, çakışmada başlıkta (commit içinde; Known traps, React 19).
  useLayoutEffect(() => {
    if (conflict) headingRef.current?.focus();
    else reasonRef.current?.focus();
  }, [conflict]);

  useEffect(() => {
    if (saving) return;
    // Yanıttan sonra (alan yeniden etkinken): doğrulama hatasında odak gerekçeye, bağlantı
    // hatasında uyarıya.
    if (focusReason.current) {
      focusReason.current = false;
      reasonRef.current?.focus();
    } else if (alert.kind === 'error') {
      alertRef.current?.focus();
    }
  }, [saving, alert, reasonErrors]);

  async function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault();
    event.stopPropagation();
    if (saving || conflict) return;
    const invalidMessage = validateCancelReason(reason);
    if (invalidMessage !== null) {
      // İstek gönderilmeden alan yanında söylenir; hiçbir şey yazılmaz (AC-5).
      setReasonErrors([invalidMessage]);
      setAlert({ kind: 'none' });
      focusReason.current = true;
      return;
    }
    dialogRef.current?.focus();
    setSaving(true);
    setAlert({ kind: 'none' });
    const outcome = await cancelJob(job.id, reason.trim(), job.version);
    if (outcome.kind === 'ok') {
      onDone(outcome.job);
      return;
    }
    setSaving(false);
    if (outcome.kind === 'invalid') {
      setReasonErrors(outcome.field);
      focusReason.current = outcome.field.length > 0;
    }
    // Bağlantı hatasında gerekçe korunur; yeniden denenebilir.
    setAlert(alertOf(outcome));
  }

  const titleId = `${id}-title`;
  const reasonId = `${id}-reason`;
  const hintId = `${reasonId}-hint`;
  const errorId = `${reasonId}-err`;
  const invalid = reasonErrors.length > 0;

  return (
    <DialogFrame
      dialogRef={dialogRef}
      titleId={titleId}
      wide={!conflict}
      saving={saving}
      onEscape={onCancel}
    >
      {conflict ? (
        <ConflictView
          headingRef={headingRef}
          titleId={titleId}
          message={CANCEL_CONFLICT_MESSAGE}
          onCancel={onCancel}
          onReload={onReload}
        />
      ) : (
        <form noValidate onSubmit={(event) => void handleSubmit(event)}>
          <h3 ref={headingRef} id={titleId} tabIndex={-1}>
            İşi iptal et
          </h3>
          <JobSummary job={job} customerTitle={customerTitle} />
          <ul className="rv-confirm">
            <li className="strong">
              Tahsil edilmemiş {summary.openCount} satır ({formatAmountFull(summary.openAmount)})
              planlı gelirden, projeksiyondan ve geciken tahsilattan düşer; satırlar silinmez, İPTAL
              görünür.
            </li>
            {summary.collectedCount > 0 && (
              <li>
                Tahsil edilmiş {summary.collectedCount} satır (
                {formatAmountFull(summary.collectedAmount)}) gerçekleşmede kalır.
              </li>
            )}
            <li>İş İPTAL olur; satırlarında tahsilat ve tahsilat geri alma yapılamaz.</li>
            <li className="warn">Bu işlem geri alınamaz.</li>
          </ul>
          <div className="fld">
            <label htmlFor={reasonId}>
              Gerekçe <span className="cs-req">(zorunlu)</span>
            </label>
            <textarea
              ref={reasonRef}
              id={reasonId}
              disabled={saving}
              className={invalid ? 'is-invalid' : undefined}
              aria-invalid={invalid ? true : undefined}
              aria-describedby={invalid ? `${hintId} ${errorId}` : hintId}
              value={reason}
              onChange={(event) => {
                setReason(event.target.value);
                setReasonErrors([]);
              }}
            />
            <span className="cs-hint" id={hintId}>
              En çok 500 karakter · İş bölümünde görünür
            </span>
            {invalid && (
              <span className="cs-err" id={errorId}>
                {reasonErrors.join(' ')}
              </span>
            )}
          </div>
          {alert.kind === 'error' && (
            <div ref={alertRef} className="cs-alert cs-alert-danger" role="alert" tabIndex={-1}>
              <span>{CANCEL_ERROR_MESSAGE}</span>
            </div>
          )}
          <OtherAlert alert={alert} />
          <div className="cs-actions">
            <button className="sk-btn" type="button" disabled={saving} onClick={onCancel}>
              Vazgeç
            </button>
            <button className="sk-btn sk-btn-primary" type="submit" disabled={saving}>
              {saving ? 'İptal ediliyor…' : 'İşi iptal et'}
            </button>
          </div>
        </form>
      )}
    </DialogFrame>
  );
}

/** Türkçe çıkma hâli eki yılın okunuşunun son sözcüğüne göre: 2026 (altı) → 'dan, 2027 (yedi) → 'den. */
const ABLATIVE_ONES = ['', 'den', 'den', 'ten', 'ten', 'ten', 'dan', 'den', 'den', 'dan'];
const ABLATIVE_TENS = ['den', 'dan', 'den', 'dan', 'tan', 'den', 'tan', 'ten', 'den', 'dan'];

/** "Mart 2027'den" — yalnız gösterim (dönem aritmetiği yok). */
export function periodAblative(period: string): string {
  const label = formatPeriod(period);
  const match = /(\d)(\d)$/.exec(label);
  if (match === null) return label;
  const ones = Number(match[2]);
  const suffix = ones === 0 ? ABLATIVE_TENS[Number(match[1])] : ABLATIVE_ONES[ones];
  return `${label}'${suffix ?? 'den'}`;
}

/**
 * Son ay alanının ipucu (spec 0034 Req 2): sınırlar sunucunun önizlemesinden. Tahsil edilmiş satır
 * varsa en erken sınır tahsilat geçmişidir; yoksa ve en erken sınır başlangıç dönemiyse başlangıç
 * dönemidir; önizleme ayrımı vermediğinde genel ifade.
 */
export function endBoundsHint(preview: JobEndPreview, startPeriod: string): string {
  const earliest = formatPeriod(preview.earliestPeriod);
  const latest = formatPeriod(preview.latestPeriod);
  if (preview.collectedCount > 0) return `Tahsil edilmiş son ay (${earliest}) ile ${latest} arası.`;
  if (preview.earliestPeriod === startPeriod) {
    return `Başlangıç dönemi (${earliest}) ile ${latest} arası.`;
  }
  return `${earliest} ile ${latest} arası.`;
}

type EndPreviewState =
  | { status: 'loading'; period: string; previous: JobEndPreview | undefined }
  | { status: 'ready'; period: string; data: JobEndPreview }
  | { status: 'invalid'; period: string; messages: string[] }
  | { status: 'error'; period: string };

/** Önizleme listesi (mockup #sonlandir-onay): bütün sayılar ve tutarlar sunucudan. */
function EndPreviewList({ preview, busy }: { preview: JobEndPreview; busy: boolean }) {
  return (
    <ul className="rv-confirm" aria-busy={busy ? true : undefined}>
      <li className="strong">
        {periodAblative(preview.endPeriod)} sonraki {preview.removedCount} satır (
        {formatAmountFull(preview.removedAmount)}) plandan çıkar; yeni sözleşme tutarı{' '}
        {formatAmountFull(preview.newContractAmount)} ({preview.remainingCount} satır).
      </li>
      <li>Plan artık uzamaz; kalan satırlar tahsil edilince iş tamamlanabilir.</li>
      {preview.collectedCount > 0 && (
        <li>
          Tahsil edilmiş {preview.collectedCount} satır ({formatAmountFull(preview.collectedAmount)}
          ) değişmez.
        </li>
      )}
      <li className="warn">Bu işlem geri alınamaz.</li>
    </ul>
  );
}

/**
 * "Süresiz işi sonlandır" diyaloğu (spec 0034 Req 2–4, 9; mockup #sonlandir-onay,
 * -dogrulama-hatasi, -kaydediliyor, -hata, -cakisma). Son ay varsayılanı kurumun bu ayıdır; son ay
 * kuralları, sınırlar ve önizlemenin bütün sayıları sunucudan (yasak 7). Önizleme son ay değiştikçe
 * END_PREVIEW_DEBOUNCE_MS sonra istenir, eski yanıtlar atılır (son istek kazanır); "Sonlandır" yalnız
 * seçili ayın önizlemesi hazırken gönderir.
 */
export function EndJobDialog({ job, customerTitle, onCancel, onDone, onReload }: JobDialogProps) {
  const [endPeriod, setEndPeriod] = useState(() => todayInOrganization().slice(0, 7));
  const [preview, setPreview] = useState<EndPreviewState>(() => ({
    status: 'loading',
    period: endPeriod,
    previous: undefined,
  }));
  // İpucunun sınırları: son başarılı önizlemeden (hata varken de görünür; mockup).
  const [bounds, setBounds] = useState<JobEndPreview | undefined>(undefined);
  const [attempt, setAttempt] = useState(0);
  const [alert, setAlert] = useState<Alert>({ kind: 'none' });
  const [saving, setSaving] = useState(false);
  const id = useId();
  const dialogRef = useRef<HTMLDivElement>(null);
  const headingRef = useRef<HTMLHeadingElement>(null);
  const inputRef = useRef<HTMLInputElement>(null);
  const alertRef = useRef<HTMLDivElement>(null);
  const focusInput = useRef(false);
  const focusAlert = useRef(false);
  const sequence = useRef(0);
  const conflict = alert.kind === 'conflict';

  // Açılışta ve çakışmada odak başlıkta (commit içinde; Known traps, React 19).
  useLayoutEffect(() => {
    headingRef.current?.focus();
  }, [conflict]);

  useEffect(() => {
    if (saving) return;
    // Yanıttan sonra (alan yeniden etkinken): son ay hatasında odak alana, bağlantı hatasında uyarıya.
    // Yalnız gönderimin yanıtında: önizleme yanıtları odağı taşımaz.
    if (focusInput.current) {
      focusInput.current = false;
      inputRef.current?.focus();
    } else if (focusAlert.current && alert.kind === 'error') {
      focusAlert.current = false;
      alertRef.current?.focus();
    }
  }, [saving, alert, preview]);

  const applyPreview = useCallback((outcome: JobEndPreviewOutcome, period: string) => {
    switch (outcome.kind) {
      case 'ok':
        setPreview({ status: 'ready', period, data: outcome.data });
        setBounds(outcome.data);
        return;
      case 'invalid':
        // Alan hatası yoksa (403, başka alanın 400'ü) önizleme hata durumuna düşer; "Hatayı düzeltince
        // önizleme görünür." yalnız son ay hatasında (review 0034 round 1 L-3).
        setPreview(
          outcome.field.length > 0
            ? { status: 'invalid', period, messages: outcome.field }
            : { status: 'error', period },
        );
        if (outcome.other.length > 0) setAlert({ kind: 'other', messages: outcome.other });
        return;
      case 'conflict':
        setAlert({ kind: 'conflict' });
        return;
      case 'error':
        setPreview({ status: 'error', period });
    }
  }, []);

  useEffect(() => {
    sequence.current += 1;
    const mine = sequence.current;
    const timer = setTimeout(() => {
      void previewJobEnd(job.id, endPeriod).then((outcome) => {
        // Bu arada son ay değiştiyse (ya da diyalog kapandıysa) yanıt atılır.
        if (mine === sequence.current) applyPreview(outcome, endPeriod);
      });
    }, END_PREVIEW_DEBOUNCE_MS);
    return () => {
      clearTimeout(timer);
      sequence.current += 1;
    };
  }, [job.id, endPeriod, attempt, applyPreview]);

  function changePeriod(value: string) {
    setEndPeriod(value);
    setPreview((current) => ({
      status: 'loading',
      period: value,
      previous:
        current.status === 'ready'
          ? current.data
          : current.status === 'loading'
            ? current.previous
            : undefined,
    }));
    setAlert((current) => (current.kind === 'other' ? { kind: 'none' } : current));
  }

  const previewCurrent = preview.period === endPeriod && preview.status === 'ready';

  async function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault();
    event.stopPropagation();
    if (saving || conflict) return;
    if (!previewCurrent) {
      // Önizleme seçili ay için hazır değil: istek gitmez; hata varsa odak alana.
      if (preview.status === 'invalid') inputRef.current?.focus();
      return;
    }
    dialogRef.current?.focus();
    setSaving(true);
    setAlert({ kind: 'none' });
    const outcome = await endJob(job.id, endPeriod, job.version);
    if (outcome.kind === 'ok') {
      onDone(outcome.job);
      return;
    }
    setSaving(false);
    if (outcome.kind === 'invalid' && outcome.field.length > 0) {
      setPreview({ status: 'invalid', period: endPeriod, messages: outcome.field });
      focusInput.current = true;
    }
    focusAlert.current = outcome.kind === 'error';
    // Bağlantı hatasında son ay korunur; yeniden denenebilir.
    setAlert(alertOf(outcome));
  }

  const titleId = `${id}-title`;
  const inputId = `${id}-end`;
  const hintId = `${inputId}-hint`;
  const errorId = `${inputId}-err`;
  const waitingId = `${id}-waiting`;
  const previewErrorId = `${id}-preview-err`;
  const fieldErrors = preview.status === 'invalid' ? preview.messages : [];
  const invalid = fieldErrors.length > 0;
  // Önizleme seçili ay için hazır değilken (yükleniyor, bekleme, hata) "Sonlandır" pasif ve açıklamalı
  // (review 0034 round 1 L-2; 0031 deseni); alan hatasında açıklama alanın hatasıdır.
  // Önizleme hatasında bekleme metni gösterilmez; açıklama "Önizleme alınamadı." olur (VERIFY 0034 round 1 Info-3).
  const previewFailed = preview.status === 'error';
  const waiting = !previewCurrent && !invalid && !previewFailed;
  const hint = bounds === undefined ? undefined : endBoundsHint(bounds, job.startPeriod);
  const describedBy =
    [hint === undefined ? '' : hintId, invalid ? errorId : ''].filter((x) => x !== '').join(' ') ||
    undefined;
  const shown =
    preview.status === 'ready'
      ? preview.data
      : preview.status === 'loading'
        ? preview.previous
        : undefined;

  return (
    <DialogFrame
      dialogRef={dialogRef}
      titleId={titleId}
      wide={!conflict}
      saving={saving}
      onEscape={onCancel}
    >
      {conflict ? (
        <ConflictView
          headingRef={headingRef}
          titleId={titleId}
          message={END_CONFLICT_MESSAGE}
          onCancel={onCancel}
          onReload={onReload}
        />
      ) : (
        <form noValidate onSubmit={(event) => void handleSubmit(event)}>
          <h3 ref={headingRef} id={titleId} tabIndex={-1}>
            Süresiz işi sonlandır
          </h3>
          <JobSummary job={job} customerTitle={customerTitle} amountLabel="Planlanan" />
          <div className="fld">
            <label htmlFor={inputId}>Son ay</label>
            <input
              ref={inputRef}
              id={inputId}
              type="month"
              disabled={saving}
              className={invalid ? 'is-invalid' : undefined}
              aria-invalid={invalid ? true : undefined}
              aria-describedby={describedBy}
              value={endPeriod}
              onChange={(event) => {
                changePeriod(event.target.value);
              }}
            />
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
          </div>
          <div aria-live="polite">
            {preview.status === 'invalid' ? (
              <p className="cs-hint">{END_PREVIEW_HIDDEN_MESSAGE}</p>
            ) : preview.status === 'error' ? (
              <div className="qt-hist-error">
                <span id={previewErrorId}>{END_PREVIEW_ERROR_MESSAGE}</span>
                <button
                  className="sk-btn"
                  type="button"
                  aria-label="Önizlemeyi yeniden dene"
                  disabled={saving}
                  onClick={() => {
                    changePeriod(endPeriod);
                    setAttempt((n) => n + 1);
                  }}
                >
                  Yeniden dene
                </button>
              </div>
            ) : shown !== undefined ? (
              <EndPreviewList preview={shown} busy={preview.status === 'loading'} />
            ) : (
              <div aria-busy="true" aria-label="Önizleme yükleniyor">
                <div className="sk-skeleton" data-testid="end-preview-skeleton" />
              </div>
            )}
          </div>
          {alert.kind === 'error' && (
            <div ref={alertRef} className="cs-alert cs-alert-danger" role="alert" tabIndex={-1}>
              <span>{END_ERROR_MESSAGE}</span>
            </div>
          )}
          <OtherAlert alert={alert} />
          {waiting && (
            <p className="cs-hint" id={waitingId}>
              {END_PREVIEW_WAITING_MESSAGE}
            </p>
          )}
          <div className="cs-actions">
            <button className="sk-btn" type="button" disabled={saving} onClick={onCancel}>
              Vazgeç
            </button>
            <button
              className="sk-btn sk-btn-primary"
              type="submit"
              disabled={saving}
              aria-disabled={previewCurrent ? undefined : true}
              aria-describedby={waiting ? waitingId : previewFailed ? previewErrorId : undefined}
            >
              {saving ? 'Sonlandırılıyor…' : 'Sonlandır'}
            </button>
          </div>
        </form>
      )}
    </DialogFrame>
  );
}

/** Başarısız sonuç → diyalog uyarısı (alan hatası alanın yanında, gerisi uyarıda). */
function alertOf(outcome: Exclude<JobTransitionOutcome, { kind: 'ok' }>): Alert {
  if (outcome.kind === 'invalid') {
    return outcome.other.length > 0 ? { kind: 'other', messages: outcome.other } : { kind: 'none' };
  }
  return { kind: outcome.kind };
}

export type JobTransition = 'completed' | 'cancelled' | 'ended';

interface JobTransitionActionsProps {
  job: Job;
  customerTitle: string;
  /** Diyalog açılıp kapandı (açıkken panelin Esc'i çalışmaz). */
  onOpenChange: (open: boolean) => void;
  /** Geçiş yazıldı: sunucunun döndürdüğü iş ve geçişin türü. */
  onTransitioned: (job: Job, transition: JobTransition) => void;
  /** Çakışmada "İşi yeniden aç". */
  onReload: () => void;
}

/**
 * "İşi tamamla" ve "İşi iptal et" düğmeleri ve diyalogları (AKTİF iş; yalnız Sahip ve Finans için
 * çizilir — yetkinin son sözü sunucuda; spec 0031 Req 2). Tahsil bekleyen satır varken "İşi
 * tamamla" pasif ve açıklamalıdır (Req 3; sayı sunucunun `lineSummary.openCount`'u). Sonlandırılmamış
 * süresiz işte "İşi tamamla" yerine "Sonlandır" (spec 0033 A-3, 0034 Req 1); sonlandırılmış süresiz
 * işte "Sonlandır" yok, "İşi tamamla" 0031 kuralıyla (0034 Req 5, 8). Vazgeç/Esc ile kapanınca odak
 * açan düğmeye döner.
 */
export function JobTransitionActions({
  job,
  customerTitle,
  onOpenChange,
  onTransitioned,
  onReload,
}: JobTransitionActionsProps) {
  const [open, setOpen] = useState<JobTransition | null>(null);
  const completeRef = useRef<HTMLButtonElement>(null);
  const cancelRef = useRef<HTMLButtonElement>(null);
  const endRef = useRef<HTMLButtonElement>(null);
  const restoreFocus = useRef<JobTransition | null>(null);
  const hintId = useId();
  // Sonlandırılmamış süresiz iş tamamlanamaz (spec 0033 Req 6, plan A-3; 0034 Req 5): "İşi tamamla"
  // ve açıklaması hiç çizilmez, yerine "Sonlandır".
  const canEnd = job.template === 'recurring_open_ended' && job.endedPeriod === undefined;
  const canComplete = job.lineSummary.openCount === 0;

  useEffect(() => {
    onOpenChange(open !== null);
  }, [open, onOpenChange]);

  useEffect(() => {
    if (open !== null || restoreFocus.current === null) return;
    const trigger =
      restoreFocus.current === 'completed'
        ? completeRef
        : restoreFocus.current === 'ended'
          ? endRef
          : cancelRef;
    restoreFocus.current = null;
    if (trigger.current?.isConnected === true) trigger.current.focus();
  }, [open]);

  const dialogProps = {
    job,
    customerTitle,
    onCancel: () => {
      restoreFocus.current = open;
      setOpen(null);
    },
    onReload: () => {
      setOpen(null);
      onOpenChange(false);
      onReload();
    },
  };

  function doneWith(transition: JobTransition) {
    return (done: Job) => {
      setOpen(null);
      onOpenChange(false);
      onTransitioned(done, transition);
    };
  }

  return (
    <>
      <div className="cs-actions">
        {canEnd ? (
          <button
            ref={endRef}
            className="sk-btn"
            type="button"
            onClick={() => {
              setOpen('ended');
            }}
          >
            Sonlandır
          </button>
        ) : (
          <button
            ref={completeRef}
            className={canComplete ? 'sk-btn sk-btn-primary' : 'sk-btn'}
            type="button"
            disabled={!canComplete}
            aria-describedby={canComplete ? undefined : hintId}
            onClick={() => {
              setOpen('completed');
            }}
          >
            İşi tamamla
          </button>
        )}
        <button
          ref={cancelRef}
          className="sk-btn"
          type="button"
          onClick={() => {
            setOpen('cancelled');
          }}
        >
          İşi iptal et
        </button>
      </div>
      {!canEnd && !canComplete && (
        <span className="cs-hint" id={hintId}>
          Tüm satırlar tahsil edilince tamamlanabilir · {job.lineSummary.openCount} satır tahsil
          bekliyor
        </span>
      )}
      {open === 'completed' && (
        <CompleteJobDialog {...dialogProps} onDone={doneWith('completed')} />
      )}
      {open === 'cancelled' && <CancelJobDialog {...dialogProps} onDone={doneWith('cancelled')} />}
      {open === 'ended' && <EndJobDialog {...dialogProps} onDone={doneWith('ended')} />}
    </>
  );
}
