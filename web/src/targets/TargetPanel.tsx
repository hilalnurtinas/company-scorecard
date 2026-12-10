// Hedef paneli — spec 0015 Req 6–9, 11–12, UX "Panel" durumları (mockup 0015 #hedef-*). Dönem,
// gerçekleşmeler, mevcut hedef, çeyrekte ay toplamı ve fark uyarısı, geçmiş dönem bilgisi ve
// tarihçe sunucudan gelir; önyüz yalnız biçimlendirir (docs/architecture.md, yasak 7). Hedef
// alanını sunucu ayrıştırır ve doğrular (plan 0015 R8): yazılan metin olduğu gibi gönderilir.
// Alan ve düğmeler yalnız Sahip için çizilir; yetkinin son sözü sunucuda.
import {
  useEffect,
  useId,
  useLayoutEffect,
  useRef,
  useState,
  type Ref,
  type SubmitEvent,
} from 'react';
import type { Role, TargetDetail, TargetHistoryEntry, TargetScope } from '../api/client';
import { formatTimestamp } from '../quotes/QuoteHistory';
import { navigate, targetsYearPath } from '../router';
import { formatTargetAmount, monthLabel, quarterLabel, toTargetInput } from './format';
import { canSetTargets } from './permissions';
import {
  removeTarget,
  saveTarget,
  useTargetDetail,
  type TargetOutcome,
  type TargetPeriod,
} from './useTargets';

export const SAVED_MESSAGE = 'Hedef kaydedildi.';
export const SAVE_ERROR_MESSAGE = 'Hedef kaydedilemedi. Bağlantınızı kontrol edip tekrar deneyin.';
export const CONFLICT_MESSAGE = 'Bu hedef siz düzenlerken değişti. Hedef kaydedilmedi.';
export const READ_ONLY_MESSAGE = 'Hedefleri yalnız şirket sahibi değiştirebilir.';
export const PAST_PERIOD_WARNING =
  'Geçmiş bir ayın hedefini değiştiriyorsunuz. Değişiklik geçmiş ay düzeltmesi olarak kaydedilir ve tarihçede görünür.';
export const EMPTY_HISTORY_MESSAGE = 'Bu dönemin hedefi hiç değişmedi.';
export const PAST_CORRECTION_TAG = 'Geçmiş ay düzeltmesi';

/** Panel başlığı: "Aralık 2026", "4. Çeyrek 2026". */
export function periodTitle({ year, scope, index }: TargetPeriod): string {
  return scope === 'month' ? monthLabel(year, index) : `${quarterLabel(index)} ${String(year)}`;
}

/**
 * Tarihçe satırı (Req 8): "Hedef konuldu · ₺450.000", "₺450.000 → ₺400.000", "Hedef kaldırıldı ·
 * ₺400.000 idi"; çeyrekte "Elle çeyrek hedefi konuldu · …", "Elle çeyrek hedefi ₺X → ₺Y", "Elle
 * çeyrek hedefi kaldırıldı · … idi".
 */
export function targetHistoryLabel(entry: TargetHistoryEntry, scope: TargetScope): string {
  const amount = (value: string | undefined) =>
    value === undefined ? '—' : formatTargetAmount(value);
  const subject = scope === 'month' ? 'Hedef' : 'Elle çeyrek hedefi';
  switch (entry.kind) {
    case 'set':
      return `${subject} konuldu · ${amount(entry.value)}`;
    case 'changed': {
      const change = `${amount(entry.previous)} → ${amount(entry.value)}`;
      return scope === 'month' ? change : `${subject} ${change}`;
    }
    case 'removed':
      return `${subject} kaldırıldı · ${amount(entry.previous)} idi`;
  }
}

/** Esc paneli kapatır. */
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

interface TargetPanelProps {
  period: TargetPeriod;
  /** Kullanıcının rolü; kurum bilgisi yüklenirken yok (alan çizilmez). */
  role: Role | undefined;
  onClose: () => void;
  /** Hedef kaydedildi ya da kaldırıldı: tablo ve toplamlar yenilenir (UX "Flow"). */
  onChanged: () => void;
}

export function TargetPanel({ period, role, onClose, onChanged }: TargetPanelProps) {
  const { state, reload, replace } = useTargetDetail(period);
  /** Son işlemin durum mesajı; yeniden yüklemede ve yeni işlemde silinir. */
  const [message, setMessage] = useState<string | null>(null);
  const title = periodTitle(period);
  useEscapeToClose(onClose);

  useEffect(() => {
    // Dönem aralık dışında (Req 1): panel kapanır, yılın tablosu açık kalır.
    if (state.status === 'not-found') navigate(targetsYearPath(period.year), { replace: true });
  }, [state.status, period.year]);

  if (state.status === 'loading' || state.status === 'not-found') {
    return (
      <aside className="cs-panel" aria-label="Hedef ayrıntısı" aria-busy="true">
        <PanelHead title={title} onClose={onClose} />
        {Array.from({ length: 4 }, (_, index) => (
          <div key={index}>
            <div className="sk-skeleton" style={{ width: '30%' }} />
            <div className="sk-skeleton" style={{ height: 20 }} />
          </div>
        ))}
      </aside>
    );
  }
  if (state.status === 'error') {
    return (
      <aside className="cs-panel" aria-label="Hedef ayrıntısı">
        <PanelHead title={title} onClose={onClose} />
        <div className="cs-alert cs-alert-danger" role="alert">
          <span>Hedef yüklenemedi.</span>
          <button className="sk-btn" type="button" onClick={reload}>
            Yeniden dene
          </button>
        </div>
      </aside>
    );
  }
  const { detail } = state;
  const canSet = canSetTargets(role);
  return (
    <aside className="cs-panel" aria-label="Hedef ayrıntısı">
      {/* Canlı bölge her zaman DOM'da: kayıttan sonra mesaj duyurulur. */}
      <div
        className={message !== null ? 'cs-alert rv-ok' : 'cs-sr'}
        role="status"
        aria-live="polite"
      >
        {message ?? ''}
      </div>
      {/* Kayıt sonrası sürüm ya da hedef değişir: ayrıntı yeniden kurulur, alan sunucunun değerini
          gösterir. Rol sonradan gelirse odak kuralı yeniden uygulanır. */}
      <TargetDetails
        key={`${String(detail.version)}:${detail.target ?? ''}:${String(canSet)}`}
        period={period}
        title={title}
        detail={detail}
        canSet={canSet}
        onClose={onClose}
        onStart={() => {
          setMessage(null);
        }}
        onSaved={(saved) => {
          replace(saved);
          setMessage(SAVED_MESSAGE);
          onChanged();
        }}
        onReload={() => {
          setMessage(null);
          reload();
        }}
      />
    </aside>
  );
}

function PanelHead({
  title,
  onClose,
  headingRef,
}: {
  title: string;
  onClose: () => void;
  headingRef?: Ref<HTMLHeadingElement>;
}) {
  return (
    <div className="cs-panel-head">
      <h3 ref={headingRef} tabIndex={-1}>
        {title}
      </h3>
      <button className="cs-x" type="button" aria-label="Paneli kapat" onClick={onClose}>
        ×
      </button>
    </div>
  );
}

type Alert = { kind: 'none' } | { kind: 'error'; messages: string[] } | { kind: 'conflict' };

interface TargetDetailsProps {
  period: TargetPeriod;
  title: string;
  detail: TargetDetail;
  canSet: boolean;
  onClose: () => void;
  onStart: () => void;
  onSaved: (detail: TargetDetail) => void;
  onReload: () => void;
}

function TargetDetails({
  period,
  title,
  detail,
  canSet,
  onClose,
  onStart,
  onSaved,
  onReload,
}: TargetDetailsProps) {
  const headingRef = useRef<HTMLHeadingElement>(null);
  const inputRef = useRef<HTMLInputElement>(null);
  const inputId = useId();
  const hintId = useId();
  const errorId = useId();
  const [value, setValue] = useState(
    detail.target === undefined ? '' : toTargetInput(detail.target),
  );
  const [busy, setBusy] = useState(false);
  const [fieldErrors, setFieldErrors] = useState<string[]>([]);
  const [alert, setAlert] = useState<Alert>({ kind: 'none' });

  // Commit içinde (layout effect): panel açılınca odak Sahip için hedef alanında, diğer rollerde
  // başlıkta (Known traps, React 19).
  useLayoutEffect(() => {
    if (canSet) inputRef.current?.focus();
    else headingRef.current?.focus();
  }, [canSet]);

  // İşlem bitince (hata, doğrulama) alan yeniden açılır: odak alana döner. Kapalı alan odak
  // alamadığı için commit içinde, alan açıldıktan sonra verilir. Çakışmada alan yoktur.
  const wasBusy = useRef(false);
  useLayoutEffect(() => {
    if (wasBusy.current && !busy) inputRef.current?.focus();
    wasBusy.current = busy;
  }, [busy]);

  const quarter = detail.scope === 'quarter';
  const missing = <span className="cs-muted">—</span>;
  const amount = (raw: string | undefined) =>
    raw === undefined ? missing : <span className="sk-amount">{formatTargetAmount(raw)}</span>;

  async function run(request: () => Promise<TargetOutcome>) {
    onStart();
    setBusy(true);
    setAlert({ kind: 'none' });
    const result = await request();
    setBusy(false);
    switch (result.kind) {
      case 'ok':
        setFieldErrors([]);
        onSaved(result.detail);
        return;
      case 'invalid':
        setFieldErrors(result.amount);
        setAlert(
          result.other.length > 0 ? { kind: 'error', messages: result.other } : { kind: 'none' },
        );
        return;
      case 'conflict':
        setFieldErrors([]);
        setAlert({ kind: 'conflict' });
        return;
      case 'error':
        // Girilen değer korunur (UX "hata").
        setAlert({ kind: 'error', messages: [SAVE_ERROR_MESSAGE] });
        return;
    }
  }

  function submit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault();
    if (busy) return;
    void run(() => saveTarget(period, value, detail.version));
  }

  function remove() {
    const version = detail.version;
    if (busy || version === undefined) return;
    void run(() => removeTarget(period, version));
  }

  const invalid = fieldErrors.length > 0;
  const hasTarget = detail.target !== undefined && detail.version !== undefined;
  return (
    <>
      <PanelHead title={title} onClose={onClose} headingRef={headingRef} />
      {/* Sıra mockup @28144ed: gerçekleşmeler, mevcut (elle) hedef, çeyrekte ay toplamı (VERIFY F-2). */}
      <dl className="cs-dl">
        <dt>Gerçekleşme {detail.year}</dt>
        <dd>{amount(detail.actual)}</dd>
        <dt>Gerçekleşme {detail.year - 1}</dt>
        <dd>{amount(detail.previousYearActual)}</dd>
        <dt>{quarter ? 'Elle çeyrek hedefi' : 'Mevcut hedef'}</dt>
        <dd>{amount(detail.target)}</dd>
        {quarter && (
          <>
            <dt>Ay hedefleri toplamı</dt>
            <dd>{amount(detail.monthsTotal)}</dd>
          </>
        )}
      </dl>
      {quarter && detail.difference !== undefined && detail.differenceDirection !== undefined && (
        <div className="cs-alert cs-alert-warning" role="note" aria-live="polite">
          {/* Tek satır içi öğe: .cs-alert sütun düzeninde parçalar ayrı satırlara bölünmesin (VERIFY F-1). */}
          <span>
            {`Ay hedefleri toplamı ${formatTargetAmount(detail.monthsTotal ?? '0')}; elle girilen çeyrek hedefinden ${formatTargetAmount(detail.difference)} ${detail.differenceDirection === 'lower' ? 'düşük' : 'yüksek'}.`}
          </span>
        </div>
      )}
      {alert.kind === 'conflict' ? (
        <div className="cs-alert cs-alert-warning" role="alert">
          <span>{CONFLICT_MESSAGE}</span>
          {/* Alan kalktı: odak "Hedefi yeniden aç"a geçer (commit içinde, Known traps). */}
          <button className="sk-btn" type="button" autoFocus onClick={onReload}>
            Hedefi yeniden aç
          </button>
        </div>
      ) : canSet ? (
        <form className="tg-form" noValidate onSubmit={submit}>
          {detail.pastPeriod && (
            <div className="cs-alert cs-alert-warning" role="note">
              {PAST_PERIOD_WARNING}
            </div>
          )}
          <div className="fld">
            <label htmlFor={inputId}>
              {quarter ? 'Elle çeyrek hedefi (₺, kuruşsuz)' : 'Hedef (₺, kuruşsuz)'}
            </label>
            <input
              ref={inputRef}
              id={inputId}
              inputMode="numeric"
              autoComplete="off"
              value={value}
              disabled={busy}
              className={invalid ? 'is-invalid' : undefined}
              aria-invalid={invalid ? 'true' : undefined}
              aria-describedby={invalid ? `${hintId} ${errorId}` : hintId}
              onChange={(event) => {
                setValue(event.target.value);
              }}
            />
            <span className="cs-hint" id={hintId}>
              {quarter
                ? 'İsteğe bağlı · kaldırılırsa çeyrek hedefi ay toplamıdır · yıl toplamı her zaman ay hedeflerinden'
                : 'Tahsil edilen gelir hedefi · boş bırakılamaz; kaldırmak için "Hedefi kaldır"'}
            </span>
            {invalid && (
              <span className="cs-err" id={errorId}>
                {fieldErrors.join(' ')}
              </span>
            )}
          </div>
          {alert.kind === 'error' && (
            <div className="cs-alert cs-alert-danger" role="alert">
              {alert.messages.join(' ')}
            </div>
          )}
          <div className="cs-actions">
            {hasTarget && (
              <button className="sk-btn" type="button" disabled={busy} onClick={remove}>
                {quarter ? 'Elle hedefi kaldır' : 'Hedefi kaldır'}
              </button>
            )}
            <button className="sk-btn sk-btn-primary" type="submit" disabled={busy}>
              {busy ? 'Kaydediliyor…' : 'Kaydet'}
            </button>
          </div>
        </form>
      ) : (
        <p className="cs-note">{READ_ONLY_MESSAGE}</p>
      )}
      <h4 className="sk-kpi-eyebrow qt-hist-title">Tarihçe</h4>
      {detail.history.length === 0 ? (
        <p className="cs-note">{EMPTY_HISTORY_MESSAGE}</p>
      ) : (
        <ul className="qt-hist">
          {detail.history.map((entry, index) => (
            <li key={`${entry.occurredAt}:${String(index)}`}>
              <span>
                {targetHistoryLabel(entry, detail.scope)}
                {entry.pastMonthCorrection && <span className="tg-tag">{PAST_CORRECTION_TAG}</span>}
              </span>
              <small>
                {entry.userName} · {formatTimestamp(entry.occurredAt)}
              </small>
            </li>
          ))}
        </ul>
      )}
    </>
  );
}
