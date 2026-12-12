// Karne — spec 0016 (mockup 0016 #karne-*): dört kahraman kart, son 6 ay grafiği, ileri 3 ay
// projeksiyonu; boş, yükleniyor ve hata durumları. Karne kısmi gösterilmez: ya tümü ya hata (Req 12).
// Önyüz hesap yapmaz (docs/architecture.md, yasak bağımlılık 7); değerler sunucudan gelir.
import { formatPeriod } from '../quotes/formatAmount';
import { ScorecardChart } from './ScorecardChart';
import { ScorecardKpis } from './ScorecardKpis';
import { ScorecardExpenses } from './ScorecardExpenses';
import { ScorecardProjection } from './ScorecardProjection';
import type { ScorecardState } from './useScorecard';

const VAT_NOTE = 'Tüm tutarlar KDV hariç';
const SKELETON_KPIS = ['target', 'pipeline', 'income', 'overdue'];

interface ScorecardPageProps {
  state: ScorecardState;
  onRetry: () => void;
}

export function ScorecardPage({ state, onRetry }: ScorecardPageProps) {
  return (
    <main className="ct">
      <div>
        <h2>Karne</h2>
        <div className="sk-cell-id">
          {state.status === 'ready'
            ? `${formatPeriod(state.scorecard.month)} · ${VAT_NOTE}`
            : VAT_NOTE}
        </div>
      </div>
      {state.status === 'loading' && (
        <>
          <div className="sk-kpis" aria-busy="true" aria-label="Karne yükleniyor">
            {SKELETON_KPIS.map((key) => (
              <div key={key} className="sk-kpi" data-testid="kpi-skeleton">
                <div className="sk-skeleton" style={{ width: '60%' }} />
                <div className="sk-skeleton" style={{ height: 24 }} />
              </div>
            ))}
          </div>
          <div className="kc-grid" aria-busy="true">
            <div className="kc-box" aria-hidden="true" data-testid="chart-skeleton">
              <div className="sk-skeleton" style={{ width: '40%' }} />
              <div className="sk-skeleton kc-skeleton-chart" />
            </div>
            <div className="kc-box" aria-hidden="true" data-testid="projection-skeleton">
              <div className="sk-skeleton" style={{ width: '40%' }} />
              <div className="sk-skeleton" style={{ height: 120 }} />
            </div>
            <div className="kc-box" aria-hidden="true" data-testid="expenses-skeleton">
              <div className="sk-skeleton" style={{ width: '40%' }} />
              <div className="sk-skeleton" style={{ height: 120 }} />
            </div>
          </div>
        </>
      )}
      {state.status === 'error' && (
        <div className="sk-state sk-state-error" role="alert">
          <h3>Karne yüklenemedi</h3>
          <p>Sunucuya ulaşılamadı. Verileriniz güvende.</p>
          <button className="sk-btn" type="button" onClick={onRetry}>
            Yeniden dene
          </button>
        </div>
      )}
      {state.status === 'ready' && (
        <>
          <ScorecardKpis scorecard={state.scorecard} />
          {state.scorecard.isEmpty && (
            <div className="sk-state">
              <h3>Karne henüz boş</h3>
              <p>Teklifler, işler, tahsilatlar ve hedefler girildikçe karne kendiliğinden dolar.</p>
            </div>
          )}
          <div className="kc-grid">
            <ScorecardChart months={state.scorecard.months} currentMonth={state.scorecard.month} />
            <ScorecardProjection projection={state.scorecard.projection} />
            <ScorecardExpenses expenses={state.scorecard.expenses} month={state.scorecard.month} />
          </div>
        </>
      )}
    </main>
  );
}
