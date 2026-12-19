// Gelir planı satırı paneli — spec 0012 Req 5, 6, 15, UX "Satır paneli" durumları (mockup 0012
// #satir-*, #tahsilat-basari). Durum, gün sayısı, tutarlar ve olaylar sunucudan gelir; önyüz yalnız
// biçimlendirir (docs/architecture.md, yasak 7). "Tahsil edildi" yalnız Sahip ve Finans için,
// BEKLİYOR ve GECİKTİ satırda çizilir; "Tahsilatı geri al" (spec 0013 Req 1, 8, mockup 0013
// #satir-*, #geri-alma-basari) yalnız Sahip ve Finans için TAHSİL EDİLDİ satırda. Kapalı işin
// (TAMAMLANDI, İPTAL) satırında iki düğme de yoktur; "İş durumu" ve açıklama görünür (spec 0031
// Req 9, mockup 0031 #gelir-plani-*). Teklifsiz işin satırında "Teklif: Doğrudan sözleşme", konu ve
// sözleşme tarihi görünür (spec 0036 Req 10, mockup 0036 #gelir-plani-dogrudan-is). "İş" alanı
// "İşi göster" ile iş paneline geçer, bütün rollerde (spec 0037 Req 1, mockup 0037
// #satir-paneli-is-baglantisi). Yetkinin son sözü sunucuda.
import { useEffect, useLayoutEffect, useRef, useState } from 'react';
import type { RevenueLineDetail, RevenueLineEvent, Role } from '../api/client';
import { formatAmountFull, formatDate, formatPeriod } from '../quotes/formatAmount';
import { jobBadge, lineBadge } from '../quotes/JobSection';
import { formatTimestamp } from '../quotes/QuoteHistory';
import { navigate, REVENUE_PATH, revenueJobPath } from '../router';
import { CollectAction } from './CollectDialog';
import { canCollect, canReverse } from './permissions';
import { ReverseAction } from './ReverseCollectionDialog';
import { useRevenueLine } from './useRevenueLines';

export const COLLECTED_MESSAGE = 'Tahsilat kaydedildi.';
export const REVERSED_MESSAGE = 'Tahsilat geri alındı.';
export const JOB_CANCELLED_NOTE = 'İş iptal edildi; bu satır tahsil edilmez ve toplamlara girmez.';
export const JOB_COMPLETED_NOTE = 'İş tamamlandı; bu satırın tahsilatı geri alınamaz.';
/** Teklifsiz işin "Teklif" alanı (spec 0036 Req 10). */
export const DIRECT_CONTRACT_LABEL = 'Doğrudan sözleşme';

/** "Tahsil edildi · ₺250.000,00 (kısmi)", "Bölündü · kalan … yeni satıra (Kasım 2026)", "Bölünerek oluştu · … (Kasım 2026 satırından)". */
export function revenueEventLabel(event: RevenueLineEvent): string {
  const amount = event.amount === undefined ? '' : formatAmountFull(event.amount);
  const period = event.period === undefined ? '' : formatPeriod(event.period);
  switch (event.type) {
    case 'collected':
      return `Tahsil edildi · ${amount}${event.partial === true ? ' (kısmi)' : ''}`;
    case 'split':
      return `Bölündü · kalan ${amount} yeni satıra (${period})`;
    case 'split_created':
      return `Bölünerek oluştu · ${amount} (${period} satırından)`;
    case 'collection_reversed':
      return `Tahsilat geri alındı · ${amount}${event.date === undefined ? '' : ` (${formatDate(event.date)})`}`;
    // Spec 0031 Req 11: satırın işi kapandı.
    case 'job_completed':
      return `İş tamamlandı${event.jobNumber === undefined ? '' : ` · ${event.jobNumber}`}`;
    case 'job_cancelled':
      return `İş iptal edildi${event.jobNumber === undefined ? '' : ` · ${event.jobNumber}`}`;
    // Spec 0036 Req 10: satırın işi teklifsiz doğrudan sözleşmeyle açıldı.
    case 'job_opened':
      return 'İş açıldı · doğrudan sözleşme';
  }
}

/** Esc paneli kapatır (`enabled` false iken — diyalog açık — kapatmaz). */
export function useEscapeToClose(enabled: boolean, onClose: () => void) {
  useEffect(() => {
    if (!enabled) return;
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') onClose();
    };
    document.addEventListener('keydown', onKeyDown);
    return () => {
      document.removeEventListener('keydown', onKeyDown);
    };
  }, [enabled, onClose]);
}

interface RevenueLinePanelProps {
  id: string;
  /** Kullanıcının rolü; kurum bilgisi yüklenirken yok (düğme çizilmez). */
  role: Role | undefined;
  onClose: () => void;
  /**
   * Tahsilat kaydedildi ya da geri alındı: liste ve özet kartlar yenilenir (spec 0012 UX "Sonuç",
   * spec 0013 Req 6).
   */
  onCollected: (line: RevenueLineDetail) => void;
}

export function RevenueLinePanel({ id, role, onClose, onCollected }: RevenueLinePanelProps) {
  const { state, reload, replace } = useRevenueLine(id);
  const [dialogOpen, setDialogOpen] = useState(false);
  /** Son işlemin durum mesajı (kayıt ya da geri alma); yeniden yüklemede silinir. */
  const [message, setMessage] = useState<string | null>(null);
  useEscapeToClose(!dialogOpen, onClose);

  useEffect(() => {
    // Satır yok ya da başka kurumun: varlığı söylenmez, liste açık kalır (Req 16).
    if (state.status === 'not-found') navigate(REVENUE_PATH, { replace: true });
  }, [state.status]);

  if (state.status === 'loading' || state.status === 'not-found') {
    return <PanelLoading onClose={onClose} />;
  }
  if (state.status === 'error') {
    return (
      <aside className="cs-panel" aria-label="Satır ayrıntısı">
        <div className="cs-panel-head">
          <h3>Satır</h3>
          <CloseButton onClose={onClose} />
        </div>
        <div className="sk-state sk-state-error" role="alert">
          <h3>Satır yüklenemedi</h3>
          <p>Sunucuya ulaşılamadı. Verileriniz güvende.</p>
          <button className="sk-btn" type="button" onClick={reload}>
            Yeniden dene
          </button>
        </div>
      </aside>
    );
  }
  const { line } = state;
  return (
    <aside className="cs-panel" aria-label="Satır ayrıntısı">
      {/* Canlı bölge her zaman DOM'da: kayıttan sonra mesaj duyurulur (UX "Sonuç"). */}
      <div
        className={message !== null ? 'cs-alert rv-ok' : 'cs-sr'}
        role="status"
        aria-live="polite"
      >
        {message ?? ''}
      </div>
      {/* Kayıt ya da yeniden yükleme sonrası sürüm değişir: ayrıntı yeniden kurulur, odak başlıkta. */}
      <LineDetails
        key={`${line.id}:${String(line.version)}`}
        line={line}
        // Kapalı işin satırında tahsilat ve geri alma yok (spec 0031 Req 9).
        canCollect={canCollect(role) && line.jobStatus === 'active' && line.status !== 'collected'}
        canReverse={canReverse(role) && line.jobStatus === 'active' && line.status === 'collected'}
        onClose={onClose}
        onDialogChange={setDialogOpen}
        onCollected={(collected) => {
          replace(collected);
          setMessage(COLLECTED_MESSAGE);
          onCollected(collected);
        }}
        onReversed={(reversed) => {
          // Sunucunun yanıtı: BEKLİYOR ya da GECİKTİ, "Tahsil edildi" düğmesi, Geçmiş'te geri alma.
          replace(reversed);
          setMessage(REVERSED_MESSAGE);
          onCollected(reversed);
        }}
        onReload={() => {
          setMessage(null);
          reload();
        }}
      />
    </aside>
  );
}

function CloseButton({ onClose }: { onClose: () => void }) {
  return (
    <button className="cs-x" type="button" aria-label="Paneli kapat" onClick={onClose}>
      ×
    </button>
  );
}

/** Satır yükleniyor: başlık iskeleti + etiket/alan iskeletleri. */
function PanelLoading({ onClose }: { onClose: () => void }) {
  return (
    <aside className="cs-panel" aria-label="Satır ayrıntısı" aria-busy="true">
      <div className="cs-panel-head">
        <div className="sk-skeleton" style={{ width: '60%', height: 18, margin: 0 }} />
        <CloseButton onClose={onClose} />
      </div>
      {Array.from({ length: 5 }, (_, index) => (
        <div key={index}>
          <div className="sk-skeleton" style={{ width: '30%' }} />
          <div className="sk-skeleton" style={{ height: 20 }} />
        </div>
      ))}
    </aside>
  );
}

interface LineDetailsProps {
  line: RevenueLineDetail;
  /** "Tahsil edildi" düğmesi: Sahip/Finans ve BEKLİYOR ya da GECİKTİ satır (Req 6, 15). */
  canCollect: boolean;
  /** "Tahsilatı geri al" düğmesi: Sahip/Finans ve TAHSİL EDİLDİ satır (spec 0013 Req 1). */
  canReverse: boolean;
  onClose: () => void;
  onDialogChange: (open: boolean) => void;
  onCollected: (line: RevenueLineDetail) => void;
  onReversed: (line: RevenueLineDetail) => void;
  onReload: () => void;
}

function LineDetails({
  line,
  canCollect: showCollect,
  canReverse: showReverse,
  onClose,
  onDialogChange,
  onCollected,
  onReversed,
  onReload,
}: LineDetailsProps) {
  const headingRef = useRef<HTMLHeadingElement>(null);
  // Commit içinde (layout effect): panel ekrana geldiği anda odak başlıkta (Known traps, React 19).
  useLayoutEffect(() => {
    headingRef.current?.focus();
  }, []);
  const badge = lineBadge(line);
  const missing = <span className="cs-muted">—</span>;
  return (
    <>
      <div className="cs-panel-head">
        <h3 ref={headingRef} tabIndex={-1}>
          {line.jobNumber} · {formatPeriod(line.period)}
        </h3>
        <CloseButton onClose={onClose} />
      </div>
      <dl className="cs-dl">
        <dt>İş</dt>
        <dd>
          {line.jobNumber} · <JobLink jobId={line.jobId} lineId={line.id} />
        </dd>
        <dt>Müşteri</dt>
        <dd>{line.customerTitle}</dd>
        <dt>Teklif</dt>
        {line.quoteNumber === undefined ? (
          <>
            {/* Teklifsiz iş: kaynak teklif yok; konu ve sözleşme tarihi işin kendisinden. */}
            <dd>{DIRECT_CONTRACT_LABEL}</dd>
            <dt>Konu</dt>
            <dd>{line.subject ?? missing}</dd>
            <dt>Sözleşme tarihi</dt>
            <dd>{formatDate(line.wonDate)}</dd>
          </>
        ) : (
          <dd>{line.quoteNumber}</dd>
        )}
        {line.jobStatus !== 'active' && (
          <>
            <dt>İş durumu</dt>
            <dd>
              <span className={jobBadge(line.jobStatus).className}>
                {jobBadge(line.jobStatus).label}
              </span>
            </dd>
          </>
        )}
        <dt>Dönem</dt>
        <dd>{formatPeriod(line.period)}</dd>
        <dt>Tutar</dt>
        <dd>
          <span className="sk-amount">{formatAmountFull(line.amount)}</span>
        </dd>
        <dt>Durum</dt>
        <dd>
          <span className={badge.className}>{badge.label}</span>
        </dd>
        {line.status === 'collected' && (
          <>
            <dt>Tahsilat tarihi</dt>
            <dd>{line.collectedDate === undefined ? missing : formatDate(line.collectedDate)}</dd>
            {/* Kısmide satırın tutarı tahsil edilen tutara iner (Req 9): ikisi aynı değerdir. */}
            <dt>Tahsil edilen</dt>
            <dd>
              <span className="sk-amount">{formatAmountFull(line.amount)}</span>
            </dd>
            <dt>Not</dt>
            <dd>{line.note === undefined || line.note === '' ? missing : line.note}</dd>
            <dt>Kaydeden</dt>
            <dd>{line.collectedBy ?? missing}</dd>
            <dt>Kayıt zamanı</dt>
            <dd>{line.collectedAt === undefined ? missing : formatTimestamp(line.collectedAt)}</dd>
          </>
        )}
      </dl>
      {line.jobStatus === 'cancelled' && <p className="cs-note">{JOB_CANCELLED_NOTE}</p>}
      {line.jobStatus === 'completed' && <p className="cs-note">{JOB_COMPLETED_NOTE}</p>}
      {showCollect && (
        <div className="cs-actions">
          <CollectAction
            line={line}
            onOpenChange={onDialogChange}
            onCollected={onCollected}
            onReload={onReload}
          />
        </div>
      )}
      {showReverse && (
        <div className="cs-actions">
          <ReverseAction
            line={line}
            onOpenChange={onDialogChange}
            onReversed={onReversed}
            onReload={onReload}
          />
        </div>
      )}
      <h4 className="sk-kpi-eyebrow qt-hist-title">Geçmiş</h4>
      {line.events.length === 0 ? (
        <p className="cs-note">Bu satırda henüz tahsilat yok.</p>
      ) : (
        <ul className="qt-hist">
          {line.events.map((event, index) => (
            <li key={`${event.type}:${event.occurredAt}:${String(index)}`}>
              {revenueEventLabel(event)}
              {/* Gerekçe geri alma kaydından gelir (olay kaydında saklanmaz — spec 0013 Req 7, 8). */}
              {event.type === 'collection_reversed' && event.reason !== undefined && (
                <>
                  <br />
                  Gerekçe: {event.reason}
                </>
              )}
              <small>
                {event.userName} · {formatTimestamp(event.occurredAt)}
              </small>
            </li>
          ))}
        </ul>
      )}
    </>
  );
}

/**
 * "İşi göster" (spec 0037 Req 1): panel o işin iş paneline dönüşür; açan satır adreste değil
 * `history.state`'te taşınır ("← Satıra dön"; plan 0037 R3).
 */
function JobLink({ jobId, lineId }: { jobId: string; lineId: string }) {
  const href = revenueJobPath(jobId);
  return (
    <a
      className="qt-link"
      href={href}
      onClick={(event) => {
        event.preventDefault();
        navigate(href, { state: { fromLineId: lineId } });
      }}
    >
      İşi göster
    </a>
  );
}
