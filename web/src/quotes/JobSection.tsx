// Kazanılmış teklifin "İş" bölümü — spec 0011 Req 13 (satır durumları spec 0012 Req 14), UX (mockup 0011 #teklif-kazanildi,
// #teklif-kazanildi-salt-okunur-rol). Tüm roller görür. Spec 0031 Req 2, 10 (mockup 0031 #is-*): AKTİF
// işte Sahip ve Finans "İşi tamamla" ve "İşi iptal et" düğmelerini görür (Satış, Görüntüleyici ve
// kapalı işte düğme yok); kapalı işte kapanış günü, kapatan ve (İPTAL'de) gerekçe görünür. Tutarlar,
// dönemler ve satır özeti sunucudan gelir, önyüz yalnız biçimlendirir (docs/architecture.md, yasak 7).
import type { ReactNode } from 'react';
import type { Job, Role } from '../api/client';
import { formatAmountFull, formatDate, formatPeriod } from './formatAmount';
import { JobTransitionActions, type JobTransition } from './JobTransitionDialogs';
import { canTransitionJob } from './permissions';
import { useQuoteJob } from './useQuotes';

/** İş durumu rozeti (Badge README; BR-5, spec 0031). */
const JOB_STATUS: Record<Job['status'], { label: string; className: string }> = {
  active: { label: 'AKTİF', className: 'sk-badge sk-badge-info' },
  completed: { label: 'TAMAMLANDI', className: 'sk-badge sk-badge-success' },
  cancelled: { label: 'İPTAL', className: 'sk-badge' },
};

/** İş durumu rozeti (gelir planı satır paneli "İş durumu"; spec 0031 Req 9). */
export function jobBadge(status: Job['status']): { label: string; className: string } {
  return JOB_STATUS[status];
}

/**
 * Gelir planı satırı rozeti (Badge README; spec 0012 Req 2, 14): durum ve gecikme günü sunucudan
 * gelir (GECİKTİ saklanmaz, sunucu hesaplar — yasak 7); önyüz yalnız etiketler.
 */
export function lineBadge(line: Pick<Job['lines'][number], 'status' | 'overdueDays'>): {
  label: string;
  className: string;
} {
  switch (line.status) {
    case 'pending':
      return { label: 'BEKLİYOR', className: 'sk-badge sk-badge-info' };
    case 'overdue':
      return {
        label: `GECİKTİ · ${line.overdueDays ?? 0} g`,
        className: 'sk-badge sk-badge-danger',
      };
    case 'collected':
      return { label: 'TAHSİL EDİLDİ', className: 'sk-badge sk-badge-success' };
    // Spec 0031 Req 6: iptal edilmiş işin tahsil edilmemiş satırı (saklanmaz, sunucu hesaplar).
    case 'cancelled':
      return { label: 'İPTAL', className: 'sk-badge' };
  }
}

/**
 * "Tek seferlik", "6 eşit aylık taksit" (spec 0011 Req 13), "Aylık tekrarlı · 12 ay × ₺45.000,00",
 * "Elle · 2 satır" (spec 0032 Req 11), "Aylık tekrarlı · süresiz × ₺45.000,00" (spec 0033 Req 8) ya
 * da "Aylık tekrarlı · süresiz, sonlandırıldı (son ay Mart 2027) × ₺45.000,00" (spec 0034 Req 8).
 * Ay/satır sayısı, son ay ve aylık bedel sunucudan; önyüz hesaplamaz.
 */
export function templateLabel(
  job: Pick<Job, 'template' | 'installments' | 'monthlyAmount'> & Partial<Pick<Job, 'endedPeriod'>>,
): string {
  switch (job.template) {
    case 'one_time':
      return 'Tek seferlik';
    case 'equal_installments':
      return `${job.installments} eşit aylık taksit`;
    case 'recurring':
      return job.monthlyAmount === undefined
        ? `Aylık tekrarlı · ${job.installments} ay`
        : `Aylık tekrarlı · ${job.installments} ay × ${formatAmountFull(job.monthlyAmount)}`;
    case 'manual':
      return `Elle · ${job.installments} satır`;
    case 'recurring_open_ended': {
      // Süresiz (spec 0033 Req 8): aylık bedel sunucunun saklanan bedelinden; sonlandırılmışsa son ay
      // (spec 0034 Req 8).
      const base =
        job.endedPeriod === undefined
          ? 'Aylık tekrarlı · süresiz'
          : `Aylık tekrarlı · süresiz, sonlandırıldı (son ay ${formatPeriod(job.endedPeriod)})`;
      return job.monthlyAmount === undefined
        ? base
        : `${base} × ${formatAmountFull(job.monthlyAmount)}`;
    }
  }
}

interface JobSectionProps {
  quoteId: string;
  /** Teklifin sürümü: değişince iş yeniden yüklenir. */
  version: number;
  /** Teklifin müşterisi (geçiş diyaloğunun özeti; spec 0031 Req 4, 5). */
  customerTitle: string;
  /** Kullanıcının rolü: geçiş düğmeleri yalnız Sahip ve Finans için (spec 0031 Req 2). */
  role: Role | undefined;
  /** Geçiş diyaloğu açılıp kapandı (açıkken panelin Esc'i çalışmaz). */
  onDialogChange?: (open: boolean) => void;
  /** Geçiş yazıldı (spec 0031 UX "Başarı"): panel durum mesajını gösterir, Geçmiş'i yeniler. */
  onTransitioned?: (job: Job, transition: JobTransition) => void;
  /**
   * Çakışmadan sonra "İşi yeniden aç" seçildi: iş yeniden yüklenir, düğmeler ve diyalog DOM'dan kalkar; panel odağı
   * kalıcı bir öğeye (başlık) verir, odak `<body>`'ye düşmez (review round 1 F-2).
   */
  onReloaded?: () => void;
}

const NO_OP = () => undefined;

export function JobSection({
  quoteId,
  version,
  customerTitle,
  role,
  onDialogChange = NO_OP,
  onTransitioned,
  onReloaded,
}: JobSectionProps) {
  const { state, retry, replace } = useQuoteJob(quoteId, version);
  return (
    <section className="qt-job" aria-label="İş">
      <h4 className="sk-kpi-eyebrow qt-hist-title">İş</h4>
      {state.status === 'loading' && (
        <div aria-busy="true" aria-label="İş yükleniyor">
          <div className="sk-skeleton" data-testid="job-skeleton" />
        </div>
      )}
      {state.status === 'error' && (
        <div className="qt-hist-error">
          <span>İş yüklenemedi.</span>
          {/* Panelde Sürümler ve Geçmiş'in de "Yeniden dene"si olabilir: hangisi olduğu söylenir. */}
          <button className="sk-btn" type="button" aria-label="İşi yeniden dene" onClick={retry}>
            Yeniden dene
          </button>
        </div>
      )}
      {state.status === 'ready' && (
        <JobDetails
          job={state.job}
          actions={
            state.job.status === 'active' && canTransitionJob(role) ? (
              <JobTransitionActions
                job={state.job}
                customerTitle={customerTitle}
                onOpenChange={onDialogChange}
                onTransitioned={(job, transition) => {
                  // Sunucunun döndürdüğü iş: yeni rozet, kapanış bilgisi ve satır rozetleri.
                  replace(job);
                  onTransitioned?.(job, transition);
                }}
                onReload={() => {
                  retry();
                  onReloaded?.();
                }}
              />
            ) : null
          }
        />
      )}
    </section>
  );
}

function JobDetails({ job, actions }: { job: Job; actions: ReactNode }) {
  const status = JOB_STATUS[job.status];
  return (
    <>
      <div className="qt-job-head">
        <b>{job.number}</b>
        <span className={status.className}>{status.label}</span>
      </div>
      <dl className="cs-dl">
        <JobFacts job={job} wonDate />
      </dl>
      <OpenEndedCancelledNote job={job} />
      {actions}
      <JobLinesTable job={job} />
    </>
  );
}

/** "14.12.2026 · Derya Akın" (gün kurum takviminde, sunucudan); kullanıcı yoksa yalnız gün. */
function dayAndUser(day: string | undefined, user: string | undefined): string | undefined {
  if (day === undefined) return undefined;
  return user === undefined ? formatDate(day) : `${formatDate(day)} · ${user}`;
}

/**
 * İşin olgu satırları (`<dl>` içine): sözleşme tutarı, (istenirse) kazanma tarihi, dağıtım,
 * sonlandırma, tamamlanma / iptal ve gerekçe — spec 0031 Req 10, 0033 Req 8, 0034 Req 8. Teklif
 * panelinin İş bölümü ve iş paneli (spec 0037 Req 3) aynı etiket, biçim ve koşulları buradan alır.
 */
export function JobFacts({
  job,
  wonDate = false,
}: {
  job: Pick<
    Job,
    | 'status'
    | 'template'
    | 'installments'
    | 'monthlyAmount'
    | 'contractAmount'
    | 'wonDate'
    | 'endedPeriod'
    | 'endedOn'
    | 'endedBy'
    | 'closedOn'
    | 'closedBy'
    | 'cancelReason'
  >;
  /** "Kazanma tarihi" sözleşme tutarının altında (teklif panelinin İş bölümü). */
  wonDate?: boolean;
}) {
  const openEnded = job.template === 'recurring_open_ended';
  // Sonlandırılmış süresiz iş bitişli bir iş gibi sürer: tutar artık "planlanan" değildir (spec 0034
  // Req 8).
  const growing = openEnded && job.endedPeriod === undefined;
  // Sonlandırma: "14.12.2026 · Derya Akın" (spec 0034 Req 8; gün kurum takviminde, sunucudan).
  const ending = dayAndUser(job.endedOn, job.endedBy);
  // Kapanış: "14.12.2026 · Derya Akın" (spec 0031 Req 10; tarih kurum takviminde, sunucudan).
  const closure = dayAndUser(job.closedOn, job.closedBy);
  return (
    <>
      {/* Süresiz işte sözleşme tutarı o ana kadar planlanan tutardır, plan uzadıkça artar
          (spec 0033 Req 8); tutar sunucudan. */}
      <dt>{growing ? 'Sözleşme tutarı (planlanan)' : 'Sözleşme tutarı'}</dt>
      <dd>
        <span className="sk-amount">{formatAmountFull(job.contractAmount)}</span>
        {growing && <div className="qt-sub">Süresiz; plan her ay bir ay uzar.</div>}
      </dd>
      {wonDate && (
        <>
          <dt>Kazanma tarihi</dt>
          <dd>{formatDate(job.wonDate)}</dd>
        </>
      )}
      <dt>Dağıtım</dt>
      <dd>{templateLabel(job)}</dd>
      {openEnded && ending !== undefined && (
        <>
          <dt>Sonlandırma</dt>
          <dd>{ending}</dd>
        </>
      )}
      {job.status === 'completed' && closure !== undefined && (
        <>
          <dt>Tamamlanma</dt>
          <dd>{closure}</dd>
        </>
      )}
      {job.status === 'cancelled' && closure !== undefined && (
        <>
          <dt>İptal</dt>
          <dd>{closure}</dd>
        </>
      )}
      {job.status === 'cancelled' && job.cancelReason !== undefined && (
        <>
          <dt>Gerekçe</dt>
          <dd>{job.cancelReason}</dd>
        </>
      )}
    </>
  );
}

/** İPTAL süresiz işin planı uzamaz (spec 0033 Req 6; mockup #teklif-kazanildi-suresiz-iptal). */
export function OpenEndedCancelledNote({ job }: { job: Pick<Job, 'template' | 'status'> }) {
  if (job.template !== 'recurring_open_ended' || job.status !== 'cancelled') return null;
  return <p className="cs-note">İş iptal edildi; plan artık uzamaz.</p>;
}

/** Satırın dönem bağlantısı (iş paneli, spec 0037 Req 4): satır paneline gider. */
export interface JobLineLink {
  href: (lineId: string) => string;
  onOpen: (lineId: string) => void;
}

/**
 * İşin gelir planı tablosu: dönem ("Kasım 2026 2026-11", spec 0035), kuruşlu tutar, satır rozeti ve
 * sunucunun sözleşme tutarıyla "Toplam". `lineLink` verilirse her dönem o satırın paneline bağlantıdır.
 */
export function JobLinesTable({
  job,
  lineLink,
}: {
  job: Pick<Job, 'lines' | 'contractAmount'>;
  lineLink?: JobLineLink;
}) {
  return (
    <div className="qt-prev-wrap">
      <table className="qt-prev">
        <caption>Gelir planı</caption>
        <thead>
          <tr>
            <th scope="col">Dönem</th>
            <th scope="col" className="num">
              Tutar
            </th>
            <th scope="col">Durum</th>
          </tr>
        </thead>
        <tbody>
          {job.lines.map((line) => {
            const badge = lineBadge(line);
            const period = formatPeriod(line.period);
            return (
              <tr key={line.id}>
                {/* Spec 0035 CB-1: ay adı + dönem kodu, sihirbaz önizlemesiyle aynı biçem. */}
                <td>
                  {lineLink === undefined ? (
                    period
                  ) : (
                    <a
                      href={lineLink.href(line.id)}
                      aria-label={`${period} satırını aç`}
                      onClick={(event) => {
                        event.preventDefault();
                        lineLink.onOpen(line.id);
                      }}
                    >
                      {period}
                    </a>
                  )}{' '}
                  <span className="qt-sub">{line.period}</span>
                </td>
                <td className="num">{formatAmountFull(line.amount)}</td>
                <td>
                  <span className={badge.className}>{badge.label}</span>
                </td>
              </tr>
            );
          })}
        </tbody>
        {/* Toplam sunucunun sözleşme tutarıdır; önyüz satırları toplamaz (yasak 7, mockup 0012). */}
        <tfoot>
          <tr>
            <td>Toplam</td>
            <td className="num">{formatAmountFull(job.contractAmount)}</td>
            <td />
          </tr>
        </tfoot>
      </table>
    </div>
  );
}
