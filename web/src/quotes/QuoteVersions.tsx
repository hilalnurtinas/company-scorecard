// Teklif paneli "Sürümler" ve eski sürüm görünümü — spec 0008 Req 11, UX (mockup 0008
// #teklif-surumler, #teklif-eski-surum, #teklif-kapali-gonderilmedi). Sürümler R0'dan başlayarak
// sunucunun sırasıyla listelenir; bir sürüm salt okunur açılır, sürümler arası fark gösterilmez.
import { useCallback, useEffect, useRef, useState } from 'react';
import type { Quote, QuoteRevision } from '../api/client';
import { formatAmountFull, formatDate } from './formatAmount';
import type { QuoteRevisionsState } from './useQuotes';
import { QuotePdfButton } from './QuotePdfButton';

const STATE_LABELS: Record<QuoteRevision['state'], string> = {
  sent: 'gönderildi',
  draft: 'taslak',
  unsent: 'gönderilmedi',
};

/**
 * Sürüm rozeti (Badge README): taslak uyarı; açık teklifte geçerli sürüm bilgi; diğer gönderilmiş
 * ve gönderilmemiş sürümler nötr.
 */
function badgeClass(revision: QuoteRevision, quote: Quote): string {
  if (revision.state === 'draft') return 'sk-badge sk-badge-warning';
  const open = quote.status === 'sent' || quote.status === 'revised';
  if (revision.state === 'sent' && open && revision.revision === quote.currentRevision) {
    return 'sk-badge sk-badge-info';
  }
  return 'sk-badge';
}

interface QuoteVersionsProps {
  quote: Quote;
  state: QuoteRevisionsState;
  /** "Yeniden dene": sürümleri sunucudan yeniden ister. */
  onRetry?: () => void;
  /** Bir sürüm açıldı; `trigger` "Sürümlere dön"de odağın döneceği liste düğmesidir. */
  onOpen: (revision: QuoteRevision, trigger: HTMLButtonElement) => void;
}

/** Sürümler listesi: her sürüm bir düğmedir (klavyeyle Enter/Boşluk açar). */
export function QuoteVersions({ quote, state, onRetry, onOpen }: QuoteVersionsProps) {
  return (
    <div className="qt-hist-block">
      <h4 className="sk-kpi-eyebrow qt-hist-title">Sürümler</h4>
      {state.status === 'loading' && (
        <div aria-busy="true" aria-label="Sürümler yükleniyor">
          <div className="sk-skeleton" />
        </div>
      )}
      {state.status === 'error' && (
        <div className="qt-hist-error">
          <span>Sürümler yüklenemedi.</span>
          {onRetry !== undefined && (
            // Panelde Geçmiş'in de "Yeniden dene"si olabilir: ekran okuyucuda hangisi olduğu söylenir.
            <button
              className="sk-btn"
              type="button"
              aria-label="Sürümleri yeniden dene"
              onClick={onRetry}
            >
              Yeniden dene
            </button>
          )}
        </div>
      )}
      {state.status === 'ready' && (
        <ul className="qt-vers" aria-label="Sürümler">
          {state.revisions.map((revision) => (
            <li key={revision.revision}>
              <button
                type="button"
                onClick={(event) => {
                  onOpen(revision, event.currentTarget);
                }}
              >
                <b>{revision.revision}</b>
                <span>
                  {formatAmountFull(revision.amount)}
                  <span className="qt-sub">
                    {' · '}
                    {revision.sentDate !== undefined
                      ? `gönderim ${formatDate(revision.sentDate)}`
                      : '—'}
                  </span>
                </span>
                <span className={badgeClass(revision, quote)}>{STATE_LABELS[revision.state]}</span>
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}

interface VersionViewProps {
  quote: Quote;
  revision: QuoteRevision;
  onBack: () => void;
  onClose: () => void;
}

/** Eski sürümün salt okunur görünümü: açılınca odak başlığa gelir. */
export function VersionView({ quote, revision, onBack, onClose }: VersionViewProps) {
  const headingRef = useRef<HTMLHeadingElement>(null);
  useEffect(() => {
    headingRef.current?.focus();
  }, []);
  const missing = <span className="cs-muted">—</span>;
  return (
    <section className="cs-panel" aria-label={`Sürüm ${revision.revision}`}>
      <div className="cs-panel-head">
        <div className="qt-head-text">
          <h3 ref={headingRef} tabIndex={-1}>
            {revision.revision} · {revision.subject}
          </h3>
          <div className="qt-meta">
            {quote.number} · {STATE_LABELS[revision.state]} · salt okunur
          </div>
        </div>
        <button className="cs-x" type="button" aria-label="Paneli kapat" onClick={onClose}>
          ×
        </button>
      </div>
      <button className="qt-back" type="button" onClick={onBack}>
        ← Sürümlere dön
      </button>
      <dl className="cs-dl">
        <dt>Tutar</dt>
        <dd>
          <span className="sk-amount">{formatAmountFull(revision.amount)}</span>
        </dd>
        <dt>Gönderim tarihi</dt>
        <dd>{revision.sentDate !== undefined ? formatDate(revision.sentDate) : missing}</dd>
        <dt>Geçerlilik</dt>
        <dd>{revision.validUntil !== undefined ? formatDate(revision.validUntil) : missing}</dd>
        <dt>Not</dt>
        <dd>{revision.note !== undefined && revision.note !== '' ? revision.note : missing}</dd>
      </dl>
      {/* Spec 0027 Req 1: o sürümün belgesi; gönderilmemiş sürüm taslaktır (Req 3). */}
      <QuotePdfButton
        quote={quote}
        revision={revision.revision}
        draft={revision.sentDate === undefined}
        label="Bu sürümü PDF indir"
      />
    </section>
  );
}

/**
 * Panelde açık sürüm görünümü. Panel gizlenir ama bağlı kalır (REVİZYONDA'daki kaydedilmemiş
 * değerler kaybolmaz); "Sürümlere dön" odağı sürümü açan liste düğmesine döndürür.
 */
export function useVersionView() {
  const [viewing, setViewing] = useState<QuoteRevision | null>(null);
  const trigger = useRef<HTMLButtonElement | null>(null);
  const restoreFocus = useRef(false);

  useEffect(() => {
    if (viewing !== null || !restoreFocus.current) return;
    restoreFocus.current = false;
    if (trigger.current?.isConnected === true) trigger.current.focus();
  }, [viewing]);

  const open = useCallback((revision: QuoteRevision, button: HTMLButtonElement) => {
    trigger.current = button;
    setViewing(revision);
  }, []);

  const back = useCallback(() => {
    restoreFocus.current = true;
    setViewing(null);
  }, []);

  return { viewing, open, back };
}
