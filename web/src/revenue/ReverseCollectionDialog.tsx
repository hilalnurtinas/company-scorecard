// Tahsilatı geri al diyaloğu — spec 0013 Req 2, 9, 10, UX "Diyalog" durumları (mockup 0013
// #geri-alma-*). Tek adım: etkiler ve gerekçe. Gerçekleşmenin düşeceği ay, geçmiş ay, geri almadan
// sonraki gecikme günü ve bölünmüş satırın kalanı sunucunun `reversalPreview`'ından gelir; önyüz
// tutarla ya da tarihle hesap yapmaz, yalnız biçimlendirir (docs/architecture.md, yasak 7; plan
// 0013 R8). Gerekçe kurallarının son sözü sunucuda: alan mesajı 400 `errors.reason`'dan gelir.
import {
  useEffect,
  useId,
  useLayoutEffect,
  useRef,
  useState,
  type KeyboardEvent,
  type SubmitEvent,
} from 'react';
import { createPortal } from 'react-dom';
import type { RevenueLineDetail } from '../api/client';
import { formatAmountFull, formatDate, formatPeriod } from '../quotes/formatAmount';
import { trapTab } from '../quotes/QuoteTransitions';
import { reverseCollection } from './useRevenueLines';

export const REVERSE_ERROR_MESSAGE =
  'Tahsilat geri alınamadı. Bağlantınızı kontrol edip tekrar deneyin.';
export const REVERSE_CONFLICT_MESSAGE =
  'Bu satır siz işlem yaparken değişti. Tahsilat geri alınmadı.';
export const REASON_REQUIRED_MESSAGE = 'Geri alma gerekçesini yazın.';
export const RECORD_KEPT_MESSAGE = "Tahsilat kaydı silinmez; geri alma Geçmiş'e eklenir.";
export const REVERSE_PREVIEW_ERROR_MESSAGE = 'Önizleme alınamadı.';

/** Son basamağın okunuşu: bir iki üç dört beş altı yedi sekiz dokuz. */
const ONES_SUFFIX: Partial<Record<string, string>> = {
  '1': 'lik',
  '2': 'lik',
  '3': 'lük',
  '4': 'lük',
  '5': 'lik',
  '6': 'lık',
  '7': 'lik',
  '8': 'lik',
  '9': 'luk',
};
/** Onlar basamağının okunuşu: on yirmi otuz kırk elli altmış yetmiş seksen doksan. */
const TENS_SUFFIX: Partial<Record<string, string>> = {
  '1': 'luk',
  '2': 'lik',
  '3': 'luk',
  '4': 'lık',
  '5': 'lik',
  '6': 'lık',
  '7': 'lik',
  '8': 'lik',
  '9': 'lık',
};
/** Sıfırla biten üçlü grubun ölçeği: bin milyon milyar trilyon. */
const SCALE_SUFFIX = ['lik', 'luk', 'lık', 'luk'];

/**
 * Sayının Türkçe okunuşunun son sözcüğüne göre "-lık/-lik/-luk/-lük" eki ("₺166.666,83'lük",
 * "₺250.000,00'lik"). Yalnız metin uyumu: tutar sayıya çevrilmez, rakam dizisinin son basamakları
 * okunur (Known traps — JS `number`).
 */
export function amountSuffix(amount: string): string {
  const [whole = '', fraction = ''] = amount.split('.');
  const digits = (/[1-9]/.test(fraction) ? fraction : whole).replace(/^0+/, '');
  if (digits === '') return 'lık'; // sıfır
  let rest = digits;
  let scale = 0;
  while (rest.endsWith('000')) {
    rest = rest.slice(0, -3);
    scale += 1;
  }
  if (scale > 0) return SCALE_SUFFIX[Math.min(scale, SCALE_SUFFIX.length) - 1] ?? 'luk';
  const ones = ONES_SUFFIX[rest.at(-1) ?? '0'];
  if (ones !== undefined) return ones;
  const tens = TENS_SUFFIX[rest.at(-2) ?? '0'];
  if (tens !== undefined) return tens;
  return 'lük'; // yüz
}

type Alert =
  | { kind: 'none' }
  | { kind: 'error' }
  | { kind: 'conflict' }
  | { kind: 'other'; messages: string[] };

interface ReverseCollectionDialogProps {
  line: RevenueLineDetail;
  /** Vazgeç ya da Esc: hiçbir şey yazılmaz (Req 9). */
  onCancel: () => void;
  onDone: (line: RevenueLineDetail) => void;
  /** "Satırı yeniden aç": diyalog kapanır, satır sunucudan yeniden yüklenir (Req 10). */
  onReload: () => void;
}

export function ReverseCollectionDialog({
  line,
  onCancel,
  onDone,
  onReload,
}: ReverseCollectionDialogProps) {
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
  const preview = line.reversalPreview;

  // Açılışta odak gerekçede, çakışmada başlıkta (commit içinde; Known traps, React 19).
  useLayoutEffect(() => {
    if (conflict) headingRef.current?.focus();
    else reasonRef.current?.focus();
  }, [conflict]);

  useEffect(() => {
    if (saving) return;
    // Yanıttan sonra (alan yeniden etkinken): doğrulama hatasında odak gerekçeye, bağlantı
    // hatasında uyarıya — pasifleşen düğmeden body'ye düşmez, Esc/Tab çalışır.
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
    if (saving || conflict || preview === undefined) return;
    const trimmed = reason.trim();
    if (trimmed === '') {
      // Boş ya da yalnız boşluk: istek gönderilmeden alan yanında söylenir (sunucu da reddeder).
      setReasonErrors([REASON_REQUIRED_MESSAGE]);
      setAlert({ kind: 'none' });
      focusReason.current = true;
      return;
    }
    // Odaklı düğme pasifleşince odak body'ye düşer; önce diyalog kabına taşınır.
    dialogRef.current?.focus();
    setSaving(true);
    setAlert({ kind: 'none' });
    const outcome = await reverseCollection(line.id, { reason: trimmed, version: line.version });
    if (outcome.kind === 'ok') {
      onDone(outcome.data);
      return;
    }
    setSaving(false);
    if (outcome.kind === 'invalid') {
      setReasonErrors(outcome.reason);
      setAlert(
        outcome.other.length > 0 ? { kind: 'other', messages: outcome.other } : { kind: 'none' },
      );
      focusReason.current = outcome.reason.length > 0;
      return;
    }
    // Bağlantı hatasında gerekçe korunur; yeniden denenebilir.
    setAlert({ kind: outcome.kind });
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
      // Geri alınırken düğmeler ve gerekçe pasif: odak diyalog kabında kalır.
      event.preventDefault();
      return;
    }
    trapTab(event, dialogRef.current);
  }

  const titleId = `${id}-title`;
  const reasonId = `${id}-reason`;
  const hintId = `${reasonId}-hint`;
  const errorId = `${reasonId}-err`;
  const invalid = reasonErrors.length > 0;
  const period = formatPeriod(line.period);
  const amount = formatAmountFull(line.amount);

  let content;
  if (conflict) {
    // Çakışma (mockup #geri-alma-cakisma): hiçbir şey yazılmadı; satır yeniden açılarak görülür.
    content = (
      <>
        <h3 ref={headingRef} id={titleId} tabIndex={-1}>
          Tahsilatı geri al
        </h3>
        <div className="cs-alert cs-alert-warning" role="alert">
          <span>{REVERSE_CONFLICT_MESSAGE}</span>
          <button className="sk-btn" type="button" onClick={onReload}>
            Satırı yeniden aç
          </button>
        </div>
      </>
    );
  } else {
    content = (
      <form noValidate onSubmit={(event) => void handleSubmit(event)}>
        <h3 ref={headingRef} id={titleId} tabIndex={-1}>
          Tahsilatı geri al
        </h3>
        <div className="rv-sum">
          <b>{line.jobNumber}</b> · {line.customerTitle} · {period} · Tahsil edilen <b>{amount}</b>
          {line.collectedDate === undefined ? '' : ` · ${formatDate(line.collectedDate)}`}
        </div>
        {preview !== undefined ? (
          <ul className="rv-confirm">
            <li className="strong">
              Gerçekleşmeden {amount} düşülecek ({formatPeriod(preview.actualMonth)}).
            </li>
            {/* Spec 0013 Req 2 (A-2): durum maddesi her zaman; bölünmüş satırda ayrıca kalan satır maddesi. */}
            {preview.overdueDaysAfter !== undefined ? (
              <li>
                Satır yeniden tahsil bekler; dönemi geçtiği için GECİKTİ ·{' '}
                {preview.overdueDaysAfter} g görünür.
              </li>
            ) : (
              <li>Satır yeniden tahsil bekler.</li>
            )}
            {preview.splitRemainderAmount !== undefined && (
              <li>
                Satır {amount} tutarıyla yeniden tahsil bekler; aynı dönemdeki{' '}
                {formatAmountFull(preview.splitRemainderAmount)}&apos;
                {amountSuffix(preview.splitRemainderAmount)} satır ayrı kalır.
              </li>
            )}
            {preview.pastMonth && (
              <li className="warn">
                Tahsilat geçmiş bir aya ({formatPeriod(preview.actualMonth)}) ait; o ayın
                gerçekleşmesi değişir.
              </li>
            )}
            <li>{RECORD_KEPT_MESSAGE}</li>
          </ul>
        ) : (
          <p className="cs-note">{REVERSE_PREVIEW_ERROR_MESSAGE}</p>
        )}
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
            En çok 500 karakter · Geçmiş&apos;te görünür
          </span>
          {invalid && (
            <span className="cs-err" id={errorId}>
              {reasonErrors.join(' ')}
            </span>
          )}
        </div>
        {alert.kind === 'error' && (
          <div ref={alertRef} className="cs-alert cs-alert-danger" role="alert" tabIndex={-1}>
            <span>{REVERSE_ERROR_MESSAGE}</span>
          </div>
        )}
        {alert.kind === 'other' && (
          <div className="cs-alert cs-alert-danger" role="alert">
            {alert.messages.map((message) => (
              <span key={message}>{message}</span>
            ))}
          </div>
        )}
        <div className="cs-actions">
          <button className="sk-btn" type="button" disabled={saving} onClick={onCancel}>
            Vazgeç
          </button>
          <button
            className="sk-btn sk-btn-primary"
            type="submit"
            disabled={saving}
            aria-disabled={preview === undefined ? true : undefined}
          >
            {saving ? 'Geri alınıyor…' : 'Tahsilatı geri al'}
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

interface ReverseActionProps {
  line: RevenueLineDetail;
  /** Diyalog açılıp kapandı (açıkken panelin Esc'i çalışmaz). */
  onOpenChange: (open: boolean) => void;
  onReversed: (line: RevenueLineDetail) => void;
  onReload: () => void;
}

/**
 * "Tahsilatı geri al" düğmesi ve diyaloğu (TAHSİL EDİLDİ; yalnız Sahip ve Finans için çizilir —
 * yetkinin son sözü sunucuda). Vazgeç/Esc ile kapanınca odak düğmeye döner.
 */
export function ReverseAction({ line, onOpenChange, onReversed, onReload }: ReverseActionProps) {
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
        className="sk-btn"
        type="button"
        onClick={() => {
          setOpen(true);
        }}
      >
        Tahsilatı geri al
      </button>
      {open && (
        <ReverseCollectionDialog
          line={line}
          onCancel={() => {
            restoreFocus.current = true;
            setOpen(false);
          }}
          onDone={(reversed) => {
            setOpen(false);
            onOpenChange(false);
            onReversed(reversed);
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
