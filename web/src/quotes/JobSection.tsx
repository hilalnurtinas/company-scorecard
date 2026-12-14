// Kazanılmış teklifin "İş" bölümü — spec 0011 Req 13 (satır durumları spec 0012 Req 14), UX (mockup 0011 #teklif-kazanildi,
// #teklif-kazanildi-salt-okunur-rol). Salt okunur; tüm roller görür. Tutarlar ve dönemler
// sunucudan gelir, önyüz yalnız biçimlendirir (docs/architecture.md, yasak 7).
import type { Job } from '../api/client';
import { formatAmountFull, formatDate, formatPeriod } from './formatAmount';
import { useQuoteJob } from './useQuotes';

/** İş durumu rozeti (Badge README; BR-5, spec 0031). */
const JOB_STATUS: Record<Job['status'], { label: string; className: string }> = {
  active: { label: 'AKTİF', className: 'sk-badge sk-badge-info' },
  completed: { label: 'TAMAMLANDI', className: 'sk-badge sk-badge-success' },
  cancelled: { label: 'İPTAL', className: 'sk-badge' },
};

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

/** "Tek seferlik" ya da "6 eşit aylık taksit" (Req 13). */
export function templateLabel(job: Pick<Job, 'template' | 'installments'>): string {
  return job.template === 'one_time' ? 'Tek seferlik' : `${job.installments} eşit aylık taksit`;
}

interface JobSectionProps {
  quoteId: string;
  /** Teklifin sürümü: değişince iş yeniden yüklenir. */
  version: number;
}

export function JobSection({ quoteId, version }: JobSectionProps) {
  const { state, retry } = useQuoteJob(quoteId, version);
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
      {state.status === 'ready' && <JobDetails job={state.job} />}
    </section>
  );
}

function JobDetails({ job }: { job: Job }) {
  const status = JOB_STATUS[job.status];
  return (
    <>
      <div className="qt-job-head">
        <b>{job.number}</b>
        <span className={status.className}>{status.label}</span>
      </div>
      <dl className="cs-dl">
        <dt>Sözleşme tutarı</dt>
        <dd>
          <span className="sk-amount">{formatAmountFull(job.contractAmount)}</span>
        </dd>
        <dt>Kazanma tarihi</dt>
        <dd>{formatDate(job.wonDate)}</dd>
        <dt>Dağıtım</dt>
        <dd>{templateLabel(job)}</dd>
      </dl>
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
              return (
                <tr key={line.id}>
                  <td>{formatPeriod(line.period)}</td>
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
    </>
  );
}
