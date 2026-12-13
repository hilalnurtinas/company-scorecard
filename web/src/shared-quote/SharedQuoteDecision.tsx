// Müşteri kararı — spec 0030 Req 1–4, mockup 0030 #musteri-karar · #musteri-onay-formu · #musteri-red-formu ·
// #musteri-dogrulama-hata · #musteri-gonderiliyor · #musteri-gonderme-hata · #musteri-onaylandi · #musteri-reddedildi ·
// #musteri-zaten-karar. Bağlantı gövdede gönderilir (ADR-0010); kurum, teklif ve sürüm kimliği gönderilmez.
import { useEffect, useLayoutEffect, useRef, useState } from 'react';
import { api, type SharedQuote } from '../api/client';
import type { components } from '../api/schema';
import { formatAmountFull } from '../quotes/formatAmount';
import { formatTimestamp } from '../quotes/QuoteHistory';

type Decision = components['schemas']['SharedQuoteDecision'];
type Kind = 'approve' | 'reject';

export const DECISION_INTRO = (revision: string) =>
  `Bu teklifi (${revision}) onaylayabilir ya da reddedebilirsiniz. Kararınız teklifi gönderen kuruma iletilir ve sonradan değiştirilemez.`;
export const DECISION_NAME_REQUIRED = 'Ad soyadınızı yazın.';
export const DECISION_NAME_INVALID =
  'Ad soyad en çok 100 karakter olabilir ve satır sonu içeremez.';
export const DECISION_CONFIRM_REQUIRED = 'Göndermeden önce kutuyu işaretleyin.';
export const DECISION_REASON_TOO_LONG = 'Gerekçe en çok 500 karakter olabilir.';
export const DECISION_REASON_INVALID = 'Gerekçe izin verilmeyen karakter içeriyor.';
export const DECISION_SEND_ERROR = 'Kararınız gönderilemedi. Tekrar deneyin.';
export const DECISION_ALREADY = 'Bu teklif için karar zaten verilmiş.';
export const DECISION_AFTER =
  'Teklifi gönderen kişi sizinle iletişime geçecek. Kararınızı değiştirmek isterseniz ona yazın.';

const NAME_MAX = 100;
const REASON_MAX = 500;
// Kontrol karakterleri (satır sonu dahil) adda kabul edilmez (Req 2; sunucu da denetler).
// eslint-disable-next-line no-control-regex
const CONTROL = /[\u0000-\u001f\u007f-\u009f]/;
// Gerekçede satır sonu ve sekme serbest, diğer kontrol karakterleri (ör. NUL) değil (review 1 L-2).
// eslint-disable-next-line no-control-regex
const REASON_CONTROL = /[\u0000-\u0008\u000b\u000c\u000e-\u001f\u007f-\u009f]/;

interface Errors {
  name?: string | undefined;
  reason?: string | undefined;
  confirmed?: string | undefined;
}

function validate(kind: Kind, name: string, reason: string, confirmed: boolean): Errors {
  const errors: Errors = {};
  const trimmed = name.trim();
  if (trimmed === '') errors.name = DECISION_NAME_REQUIRED;
  else if (trimmed.length > NAME_MAX || CONTROL.test(trimmed)) errors.name = DECISION_NAME_INVALID;
  if (kind === 'reject') {
    if (reason.trim().length > REASON_MAX) errors.reason = DECISION_REASON_TOO_LONG;
    else if (REASON_CONTROL.test(reason)) errors.reason = DECISION_REASON_INVALID;
  }
  if (!confirmed) errors.confirmed = DECISION_CONFIRM_REQUIRED;
  return errors;
}

interface SharedQuoteDecisionProps {
  quote: SharedQuote;
  token: string;
  /** Sunucunun döndürdüğü güncel sayfa (karar kaydedildi, zaten verilmiş ya da teklif artık açık değil). */
  onPage: (page: SharedQuote, alreadyDecided: boolean) => void;
  /** Bağlantı artık geçerli değil (404). */
  onInvalid: () => void;
  alreadyDecided: boolean;
  /** Bu oturumda gönderim yapıldı: sonuç başlığı odak alır (ilk açılışta odak taşınmaz; review 1 L-1). */
  submitted: boolean;
}

export function SharedQuoteDecision({
  quote,
  token,
  onPage,
  onInvalid,
  alreadyDecided,
  submitted,
}: SharedQuoteDecisionProps) {
  if (quote.decision !== undefined) {
    return (
      <DecisionResult
        decision={quote.decision}
        alreadyDecided={alreadyDecided}
        focusOnMount={submitted}
      />
    );
  }
  return <DecisionForm quote={quote} token={token} onPage={onPage} onInvalid={onInvalid} />;
}

function DecisionResult({
  decision,
  alreadyDecided,
  focusOnMount,
}: {
  decision: Decision;
  alreadyDecided: boolean;
  focusOnMount: boolean;
}) {
  const headingRef = useRef<HTMLHeadingElement>(null);
  // Odak commit içinde verilir (docs/conventions.md Known traps: React 19, async veriden sonra pasif efekt).
  useLayoutEffect(() => {
    if (focusOnMount) headingRef.current?.focus();
  }, [focusOnMount]);
  const approved = decision.kind === 'approved';
  return (
    <section className="mt-dec" aria-labelledby="dec-result">
      {alreadyDecided && (
        <div className="qt-doc-error" role="status">
          <span>{DECISION_ALREADY}</span>
        </div>
      )}
      <div className={approved ? 'mt-result' : 'mt-result is-reject'} role="status">
        <h2 id="dec-result" ref={headingRef} tabIndex={-1}>
          {approved ? 'Onayınız alındı' : 'Reddiniz alındı'}
        </h2>
        <span>
          {formatTimestamp(decision.decidedAt)} · {decision.name} · {decision.revision}
        </span>
      </div>
      {decision.reason !== undefined && (
        <div className="mt-note">
          <h2>Gerekçeniz</h2>
          <p>{decision.reason}</p>
        </div>
      )}
      <p>{DECISION_AFTER}</p>
    </section>
  );
}

function DecisionForm({
  quote,
  token,
  onPage,
  onInvalid,
}: Omit<SharedQuoteDecisionProps, 'alreadyDecided' | 'submitted'>) {
  const [kind, setKind] = useState<Kind | undefined>(undefined);
  const [name, setName] = useState('');
  const [reason, setReason] = useState('');
  const [confirmed, setConfirmed] = useState(false);
  const [errors, setErrors] = useState<Errors>({});
  const [busy, setBusy] = useState(false);
  const [sendError, setSendError] = useState(false);
  const nameRef = useRef<HTMLInputElement>(null);
  const chooserRef = useRef<HTMLButtonElement>(null);
  const submitRef = useRef<HTMLButtonElement>(null);
  const pending = useRef(false);
  const cancelled = useRef(false);

  // Form açılınca odak ilk alana; "Vazgeç" sonrası seçim düğmesine döner.
  useEffect(() => {
    if (kind !== undefined) nameRef.current?.focus();
    else if (cancelled.current) chooserRef.current?.focus();
  }, [kind]);

  // Gönderme hatasından sonra odak, yeniden etkinleşen gönder düğmesine döner (VERIFY 1 F-5); commit içinde.
  useLayoutEffect(() => {
    if (sendError && !busy) submitRef.current?.focus();
  }, [sendError, busy]);

  const revision = quote.revision ?? '';
  if (kind === undefined) {
    return (
      <section className="mt-dec" aria-labelledby="dec-h">
        <h2 id="dec-h">Kararınız</h2>
        <p>{DECISION_INTRO(revision)}</p>
        <div className="mt-actions">
          <button
            ref={chooserRef}
            className="sk-btn sk-btn-primary"
            type="button"
            onClick={() => {
              setKind('approve');
            }}
          >
            Onayla
          </button>
          <button
            className="sk-btn"
            type="button"
            onClick={() => {
              setKind('reject');
            }}
          >
            Reddet
          </button>
        </div>
      </section>
    );
  }

  const current: Kind = kind;
  async function submit() {
    if (pending.current) return;
    const found = validate(current, name, reason, confirmed);
    setErrors(found);
    setSendError(false);
    if (Object.keys(found).length > 0) {
      if (found.name !== undefined) nameRef.current?.focus();
      return;
    }
    pending.current = true;
    setBusy(true);
    try {
      const { data, response, error } = await api.POST('/api/shared-quotes/decision', {
        body: {
          token,
          decision: current,
          name,
          ...(current === 'reject' ? { reason } : {}),
          confirmed,
        },
      });
      if (data !== undefined) {
        onPage(data.page, data.outcome === 'already_decided');
        return;
      }
      if (response.status === 404) {
        onInvalid();
        return;
      }
      if (response.status === 400) {
        const server =
          (error as { errors?: Record<string, string[] | undefined> } | undefined)?.errors ?? {};
        const mapped: Errors = {
          name: server.name?.[0],
          reason: server.reason?.[0],
          confirmed: server.confirmed?.[0],
        };
        if (mapped.name ?? mapped.reason ?? mapped.confirmed) {
          setErrors(mapped);
          return;
        }
      }
      setSendError(true);
    } catch {
      setSendError(true);
    } finally {
      pending.current = false;
      setBusy(false);
    }
  }

  const title = current === 'approve' ? 'Teklifi onaylıyorsunuz' : 'Teklifi reddediyorsunuz';
  const submitLabel = busy
    ? 'Gönderiliyor…'
    : current === 'approve'
      ? 'Onayı gönder'
      : 'Reddi gönder';
  const amount = quote.amount !== undefined ? formatAmountFull(quote.amount) : '';
  return (
    <section className="mt-dec" aria-labelledby="dec-h">
      <h2 id="dec-h">{title}</h2>
      <div className="fld">
        <label htmlFor="dec-name">Ad soyad</label>
        <input
          ref={nameRef}
          id="dec-name"
          type="text"
          maxLength={NAME_MAX}
          autoComplete="name"
          value={name}
          disabled={busy}
          aria-invalid={errors.name !== undefined || undefined}
          aria-describedby={errors.name !== undefined ? 'dec-name-err' : undefined}
          onChange={(e) => {
            setName(e.target.value);
          }}
        />
        {errors.name !== undefined && (
          <span className="mt-err" id="dec-name-err">
            {errors.name}
          </span>
        )}
      </div>
      {current === 'reject' && (
        <div className="fld">
          <label htmlFor="dec-reason">Gerekçe (isteğe bağlı)</label>
          <textarea
            id="dec-reason"
            rows={3}
            maxLength={REASON_MAX}
            value={reason}
            disabled={busy}
            aria-invalid={errors.reason !== undefined || undefined}
            aria-describedby={
              errors.reason !== undefined ? 'dec-reason-c dec-reason-err' : 'dec-reason-c'
            }
            onChange={(e) => {
              setReason(e.target.value);
            }}
          />
          <span className="mt-count" id="dec-reason-c">
            {reason.length} / {REASON_MAX}
          </span>
          {errors.reason !== undefined && (
            <span className="mt-err" id="dec-reason-err">
              {errors.reason}
            </span>
          )}
        </div>
      )}
      <label className="mt-check">
        <input
          type="checkbox"
          checked={confirmed}
          disabled={busy}
          aria-invalid={errors.confirmed !== undefined || undefined}
          aria-describedby={errors.confirmed !== undefined ? 'dec-ok-err' : undefined}
          onChange={(e) => {
            setConfirmed(e.target.checked);
          }}
        />{' '}
        <span>
          Teklifi ({quote.number}, {revision}, {amount} KDV hariç) okudum.
        </span>
      </label>
      {errors.confirmed !== undefined && (
        <span className="mt-err" id="dec-ok-err">
          {errors.confirmed}
        </span>
      )}
      {sendError && (
        <div className="qt-doc-error" role="alert">
          <span>{DECISION_SEND_ERROR}</span>
        </div>
      )}
      <div className="mt-actions">
        <button
          ref={submitRef}
          className="sk-btn sk-btn-primary"
          type="button"
          disabled={busy}
          aria-busy={busy || undefined}
          onClick={() => void submit()}
        >
          {submitLabel}
        </button>
        <button
          className="sk-btn"
          type="button"
          disabled={busy}
          onClick={() => {
            cancelled.current = true;
            setKind(undefined);
            setErrors({});
            setSendError(false);
          }}
        >
          Vazgeç
        </button>
        <span className="qt-sr" role="status" aria-live="polite">
          {busy ? 'Gönderiliyor…' : ''}
        </span>
      </div>
    </section>
  );
}
