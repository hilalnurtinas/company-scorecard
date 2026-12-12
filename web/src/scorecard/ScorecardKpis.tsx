// Karnenin dört kahraman kartı — spec 0016 Req 2–6, mockup 0016 #karne-*.
// Değerler, oran, kalan ve aşılan sunucunun hesabıdır; önyüz yalnız biçimler (yasak 7).
import type { ReactNode } from 'react';
import { navigate, REVENUE_PATH, TARGETS_PATH } from '../router';
import { formatCompact } from './formatCompact';
import { formatMonthName } from './formatMonth';
import type { Scorecard } from './useScorecard';

/** Uygulama içi bağlantı: tam sayfa yüklemesi bellekteki oturumu düşürür, yönlendiricide kal. */
export function KpiLink({ to, children }: { to: string; children: ReactNode }) {
  return (
    <a
      className="kc-link"
      href={to}
      onClick={(event) => {
        event.preventDefault();
        navigate(to);
      }}
    >
      {children}
    </a>
  );
}

function TargetCard({ scorecard }: { scorecard: Scorecard }) {
  const { target, isEmpty } = scorecard;
  const ghost = isEmpty ? ' kpi-ghost' : '';
  const title = 'Hedef → gerçekleşme';
  return (
    <section className={`sk-kpi sk-kpi-hero${ghost}`} aria-label={title}>
      <div className="sk-kpi-eyebrow">
        {title} · {formatMonthName(scorecard.month)}
      </div>
      <div className="sk-kpi-value">{formatCompact(target.actualWhole)}</div>
      {target.targetWhole === undefined ? (
        <>
          <div className="kc-sub">Bu ay için hedef yok</div>
          {!isEmpty && <div className="sk-kpi-meta">Gerçekleşme: tahsil edilen</div>}
          <div className="kc-sub">
            <KpiLink to={TARGETS_PATH}>Hedeflere git</KpiLink>
          </div>
        </>
      ) : (
        <>
          <div className="kc-sub">/ {formatCompact(target.targetWhole)} hedef</div>
          {target.percent !== undefined && (
            <>
              {/* Çubuk %100'de durur (Req 2); oranın kendisi sunucudan. */}
              <div
                className="sk-progress"
                role="progressbar"
                aria-label="Bu ayın hedefine ilerleme"
                aria-valuemin={0}
                aria-valuemax={100}
                aria-valuenow={Math.min(target.percent, 100)}
              >
                <span style={{ width: `${String(Math.min(target.percent, 100))}%` }} />
              </div>
              <div className="sk-kpi-meta">
                %{target.percent}
                {target.exceededWhole !== undefined
                  ? ` · hedef ${formatCompact(target.exceededWhole)} aşıldı`
                  : target.remainingWhole !== undefined
                    ? ` · kalan ${formatCompact(target.remainingWhole)}`
                    : ''}
              </div>
            </>
          )}
        </>
      )}
    </section>
  );
}

function PipelineCard({ scorecard }: { scorecard: Scorecard }) {
  const { pipeline, isEmpty } = scorecard;
  const title = 'Açık teklif hattı';
  return (
    <section className={isEmpty ? 'sk-kpi kpi-ghost' : 'sk-kpi'} aria-label={title}>
      <div className="sk-kpi-eyebrow">{title}</div>
      <div className="sk-kpi-value">{formatCompact(pipeline.openTotalWhole)}</div>
      <div className="sk-kpi-meta">
        {pipeline.openCount === 0
          ? 'Açık teklif yok'
          : `${String(pipeline.openCount)} teklif${
              pipeline.averageAgeDays === undefined
                ? ''
                : ` · ort. ${String(pipeline.averageAgeDays)} gün`
            }`}
      </div>
    </section>
  );
}

function IncomeCard({ scorecard }: { scorecard: Scorecard }) {
  const { income, isEmpty } = scorecard;
  const title = 'Bu ay gelir − gider';
  // Net, gelir ve gider sunucunun hesabıdır (spec 0020 CB-1, yasak 7); negatif net tehlike rengindedir.
  const negative = income.netWhole.startsWith('-');
  // Boş karnede de (yalnız gider girilmiş kurum) negatif net tehlike rengindedir (CB-1).
  const className = `sk-kpi${isEmpty ? ' kpi-ghost' : ''}${negative ? ' kc-kpi-negative' : ''}`;
  return (
    <section className={className} aria-label={title}>
      <div className="sk-kpi-eyebrow">{title}</div>
      <div className="sk-kpi-value">{formatCompact(income.netWhole)}</div>
      <div className="sk-kpi-meta">
        Gelir {formatCompact(income.incomeWhole)} · Gider {formatCompact(income.expenseWhole)}
      </div>
      {!income.hasExpenses && <div className="kc-sub">Bu ay gider girilmedi.</div>}
    </section>
  );
}

function OverdueCard({ scorecard }: { scorecard: Scorecard }) {
  const { overdue, isEmpty } = scorecard;
  const title = 'Geciken tahsilat';
  const none = overdue.overdueCount === 0;
  const className = isEmpty ? 'sk-kpi kpi-ghost' : none ? 'sk-kpi' : 'sk-kpi sk-kpi-danger';
  return (
    <section className={className} aria-label={title}>
      <div className="sk-kpi-eyebrow">{title}</div>
      <div className="sk-kpi-value">{formatCompact(overdue.overdueWhole)}</div>
      <div className="sk-kpi-meta">
        {none ? 'Geciken tahsilat yok' : `${String(overdue.overdueCount)} satır gecikti`}
      </div>
      {!none && (
        <div className="kc-sub">
          <KpiLink to={REVENUE_PATH}>Gelir planında gör</KpiLink>
        </div>
      )}
    </section>
  );
}

export function ScorecardKpis({ scorecard }: { scorecard: Scorecard }) {
  return (
    <div className="sk-kpis">
      <TargetCard scorecard={scorecard} />
      <PipelineCard scorecard={scorecard} />
      <IncomeCard scorecard={scorecard} />
      <OverdueCard scorecard={scorecard} />
    </div>
  );
}
