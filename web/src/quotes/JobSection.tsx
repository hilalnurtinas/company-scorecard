// Kazanılmış teklifin "İş" bölümü — spec 0011 Req 13, UX (mockup 0011 #teklif-kazanildi,
// #teklif-kazanildi-salt-okunur-rol). Salt okunur; tüm roller görür. Tutarlar ve dönemler
// sunucudan gelir, önyüz yalnız biçimlendirir (docs/architecture.md, yasak 7).
import type { Job } from '../api/client';
import { formatAmountFull, formatDate, formatPeriod } from './formatAmount';
import { useQuoteJob } from './useQuotes';

/** İş durumu rozeti (Badge README): v1'de iş yalnız AKTİF açılır. */
const JOB_STATUS: Record<Job['status'], { label: string; className: string }> = {
  active: { label: 'AKTİF', className: 'sk-badge sk-badge-info' },
};

/** Gelir planı satırı rozeti (Badge README): v1'de satır yalnız BEKLİYOR yazılır. */
const LINE_STATUS: Record<Job['lines'][number]['status'], { label: string; className: string }> = {
  pending: { label: 'BEKLİYOR', className: 'sk-badge sk-badge-info' },
};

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
              const badge = LINE_STATUS[line.status];
              return (
                <tr key={line.period}>
                  <td>
                    {formatPeriod(line.period)} <span className="qt-sub">{line.period}</span>
                  </td>
                  <td className="num">{formatAmountFull(line.amount)}</td>
                  <td>
                    <span className={badge.className}>{badge.label}</span>
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
    </>
  );
}
