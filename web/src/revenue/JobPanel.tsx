// İş paneli — spec 0037 Req 2–11, UX "İş paneli" durumları (mockup 0037 #is-paneli-*). İş ve Gelir
// Planı'nda satır panelinin "İşi göster"iyle açılır. Özet, satır özeti (Tahsil edilen / Açık),
// satırlar ve olaylar sunucudan gelir; önyüz yalnız biçimlendirir (docs/architecture.md, yasak 7).
// Olgu satırları, gelir planı tablosu, rozetler ve geçiş düğmeleri/diyalogları teklif panelinin İş
// bölümüyle ortaktır (`JobFacts`, `JobLinesTable`, `JobTransitionActions`; plan 0037 R4): kural tek
// yerde. Tahsilat ve tahsilatı geri alma burada yoktur (satır panelinde kalır; Req 4).
import { useEffect, useLayoutEffect, useRef, useState, type ReactNode } from 'react';
import type { Role } from '../api/client';
import { formatAmountFull, formatDate, formatPeriod } from '../quotes/formatAmount';
import {
  JobFacts,
  JobLinesTable,
  jobBadge,
  OpenEndedCancelledNote,
  type JobLineLink,
} from '../quotes/JobSection';
import {
  JOB_CANCELLED_MESSAGE,
  JOB_COMPLETED_MESSAGE,
  JOB_ENDED_MESSAGE,
  JobTransitionActions,
  type JobTransition,
} from '../quotes/JobTransitionDialogs';
import { formatTimestamp } from '../quotes/QuoteHistory';
import { canTransitionJob } from '../quotes/permissions';
import { navigate, quotePath, REVENUE_PATH, revenueLinePath } from '../router';
import { DIRECT_CONTRACT_LABEL, useEscapeToClose } from './RevenueLinePanel';
import { useJob, type JobDetail, type JobEvent } from './useJob';

const TRANSITION_MESSAGE: Record<JobTransition, string> = {
  completed: JOB_COMPLETED_MESSAGE,
  cancelled: JOB_CANCELLED_MESSAGE,
  ended: JOB_ENDED_MESSAGE,
};

/**
 * Geçmiş etiketi (Req 7): "Teklif kazanıldı · TKF-2026-021", "İş açıldı · doğrudan sözleşme",
 * "Sonlandırıldı · son ay Mart 2027", "İş tamamlandı", "İş iptal edildi".
 */
export function jobEventLabel(event: JobEvent): string {
  switch (event.type) {
    case 'won':
      return event.quoteNumber === undefined
        ? 'Teklif kazanıldı'
        : `Teklif kazanıldı · ${event.quoteNumber}`;
    case 'job_opened':
      return 'İş açıldı · doğrudan sözleşme';
    case 'job_ended':
      return event.endPeriod === undefined
        ? 'Sonlandırıldı'
        : `Sonlandırıldı · son ay ${formatPeriod(event.endPeriod)}`;
    case 'job_completed':
      return 'İş tamamlandı';
    case 'job_cancelled':
      return 'İş iptal edildi';
  }
}

/** "₺105.000,00 · 1 satır" — tutar ve sayı sunucunun `lineSummary`'sinden (Req 3). */
function amountAndCount(amount: string, count: number): string {
  return `${formatAmountFull(amount)} · ${String(count)} satır`;
}

const LINE_LINK: JobLineLink = {
  href: revenueLinePath,
  // Satır paneli açılır, listede o satır seçilir (süzgece uymasa da; Req 4).
  onOpen: (lineId) => {
    navigate(revenueLinePath(lineId));
  },
};

interface JobPanelProps {
  id: string;
  /** Kullanıcının rolü; kurum bilgisi yüklenirken yok (düğme çizilmez). */
  role: Role | undefined;
  /** Paneli açan satır (`history.state`; Req 2): yoksa adresle açılmıştır, "← Satıra dön" yok. */
  fromLineId: string | undefined;
  /** "×" ya da Esc: panel kapanır, liste açık kalır. */
  onClose: () => void;
  /** Geçiş yazıldı: liste ve özet kartlar yenilenir (Req 6). */
  onTransitioned: () => void;
}

export function JobPanel({ id, role, fromLineId, onClose, onTransitioned }: JobPanelProps) {
  const { state, reload } = useJob(id);
  const [dialogOpen, setDialogOpen] = useState(false);
  /** Son geçişin durum mesajı; yeniden yüklemede (çakışma, "Yeniden dene") silinir. */
  const [message, setMessage] = useState<string | null>(null);
  useEscapeToClose(!dialogOpen, onClose);

  useEffect(() => {
    // Yok ya da başka kurumun: varlığı söylenmez, panel kapanır, liste açık kalır (Req 9).
    if (state.status === 'not-found') navigate(REVENUE_PATH, { replace: true });
  }, [state.status]);

  const loading = state.status === 'loading' || state.status === 'not-found';
  const backPeriod =
    state.status === 'ready'
      ? state.job.lines.find((line) => line.id === fromLineId)?.period
      : undefined;

  let body;
  if (loading) {
    body = <PanelSkeleton onClose={onClose} />;
  } else if (state.status === 'error') {
    body = (
      <>
        <div className="cs-panel-head">
          <h3>İş</h3>
          <CloseButton onClose={onClose} />
        </div>
        <div className="sk-state sk-state-error" role="alert">
          <h3>İş yüklenemedi</h3>
          <p>Sunucuya ulaşılamadı. Verileriniz güvende.</p>
          <button
            className="sk-btn"
            type="button"
            onClick={() => {
              setMessage(null);
              reload();
            }}
          >
            Yeniden dene
          </button>
        </div>
      </>
    );
  } else {
    const { job } = state;
    body = (
      // Yeniden yüklemeden sonra sürüm değişir: özet yeniden kurulur, odak başlıkta (Req 6, AC-11).
      <JobSummary
        key={`${job.id}:${String(job.version)}`}
        job={job}
        onClose={onClose}
        actions={
          job.status === 'active' && canTransitionJob(role) ? (
            <JobTransitionActions
              job={job}
              customerTitle={job.customerTitle}
              onOpenChange={setDialogOpen}
              onTransitioned={(_job, transition) => {
                // Panel sunucunun işiyle yenilenir (Geçmiş dahil; plan R5); mesaj korunur.
                setMessage(TRANSITION_MESSAGE[transition]);
                reload();
                onTransitioned();
              }}
              onReload={() => {
                // Çakışma: "İşi yeniden aç" son hâli yükler (Req 10).
                setMessage(null);
                reload();
              }}
            />
          ) : null
        }
      />
    );
  }

  return (
    <aside className="cs-panel" aria-label="İş ayrıntısı" aria-busy={loading ? 'true' : undefined}>
      {/* Canlı bölge her zaman DOM'da: geçişten sonra mesaj duyurulur (Req 6). */}
      <div
        className={message !== null ? 'cs-alert rv-ok' : 'cs-sr'}
        role="status"
        aria-live="polite"
      >
        {message ?? ''}
      </div>
      {fromLineId !== undefined && (
        <a
          className="qt-link jp-back"
          href={revenueLinePath(fromLineId)}
          onClick={(event) => {
            event.preventDefault();
            // Yığın yok: her zaman iş panelini açan satıra döner (Req 2, öz-eleştiri G3).
            navigate(revenueLinePath(fromLineId));
          }}
        >
          ← Satıra dön{backPeriod === undefined ? '' : ` (${formatPeriod(backPeriod)})`}
        </a>
      )}
      {body}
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

/** Yükleniyor (mockup #is-paneli-yukleniyor): başlık, alan ve tablo iskeleti. */
function PanelSkeleton({ onClose }: { onClose: () => void }) {
  return (
    <>
      <div className="cs-panel-head">
        <div className="sk-skeleton" style={{ width: '40%', height: 18, margin: 0 }} />
        <CloseButton onClose={onClose} />
      </div>
      {Array.from({ length: 6 }, (_, index) => (
        <div key={index} data-testid="job-panel-skeleton-field">
          <div className="sk-skeleton" style={{ width: '30%' }} />
          <div className="sk-skeleton" style={{ height: 20 }} />
        </div>
      ))}
      {Array.from({ length: 4 }, (_, index) => (
        <div
          key={index}
          className="sk-skeleton"
          style={{ height: 28 }}
          data-testid="job-panel-skeleton-row"
        />
      ))}
    </>
  );
}

function JobSummary({
  job,
  actions,
  onClose,
}: {
  job: JobDetail;
  actions: ReactNode;
  onClose: () => void;
}) {
  const headingRef = useRef<HTMLHeadingElement>(null);
  // Commit içinde (layout effect): panel ekrana geldiği anda odak başlıkta (Known traps, React 19).
  useLayoutEffect(() => {
    headingRef.current?.focus();
  }, []);
  const badge = jobBadge(job.status);
  const direct = job.quoteNumber === undefined;
  const summary = job.lineSummary;
  return (
    <>
      <div className="cs-panel-head">
        <h3 ref={headingRef} tabIndex={-1}>
          {job.number} <span className={`${badge.className} jp-head-badge`}>{badge.label}</span>
        </h3>
        <CloseButton onClose={onClose} />
      </div>
      <dl className="cs-dl">
        <dt>Müşteri</dt>
        <dd>{job.customerTitle}</dd>
        <dt>Teklif</dt>
        {direct ? (
          <>
            {/* Teklifsiz iş (spec 0036 Req 10): kaynak teklif yok; konu ve sözleşme tarihi işten. */}
            <dd>{DIRECT_CONTRACT_LABEL}</dd>
            <dt>Konu</dt>
            <dd>{job.subject ?? <span className="cs-muted">—</span>}</dd>
            <dt>Sözleşme tarihi</dt>
            <dd>{formatDate(job.wonDate)}</dd>
          </>
        ) : (
          <>
            <dd>
              {job.quoteId === undefined ? (
                job.quoteNumber
              ) : (
                <QuoteLink id={job.quoteId} number={job.quoteNumber} />
              )}
            </dd>
            <dt>Kazanma tarihi</dt>
            <dd>{formatDate(job.wonDate)}</dd>
          </>
        )}
        <JobFacts job={job} />
        <dt>Tahsil edilen</dt>
        <dd>{amountAndCount(summary.collectedAmount, summary.collectedCount)}</dd>
        {/* TAMAMLANDI işte gösterilmez; İPTAL işte tahsil edilmemiş satırlar "İptal edilen" (Req 3). */}
        {job.status !== 'completed' && (
          <>
            <dt>{job.status === 'cancelled' ? 'İptal edilen' : 'Açık'}</dt>
            <dd>{amountAndCount(summary.openAmount, summary.openCount)}</dd>
          </>
        )}
      </dl>
      <OpenEndedCancelledNote job={job} />
      {actions}
      <JobLinesTable job={job} lineLink={LINE_LINK} />
      <h4 className="sk-kpi-eyebrow qt-hist-title">Geçmiş</h4>
      <ul className="qt-hist" aria-label="Geçmiş">
        {job.events.map((event, index) => (
          <li key={`${event.type}:${event.occurredAt}:${String(index)}`}>
            {jobEventLabel(event)}
            <small>
              {event.userName} · {formatTimestamp(event.occurredAt)}
            </small>
          </li>
        ))}
      </ul>
    </>
  );
}

/** "Teklif: TKF-2026-021" — Teklif Hattı'nda o teklifin paneli (Req 3). */
function QuoteLink({ id, number }: { id: string; number: string | undefined }) {
  const href = quotePath(id);
  return (
    <a
      className="qt-link"
      href={href}
      onClick={(event) => {
        event.preventDefault();
        navigate(href);
      }}
    >
      {number}
    </a>
  );
}
