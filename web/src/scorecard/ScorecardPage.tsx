// Karne — bu dilimde veri yok: boş / yükleniyor / hata (spec 0004 Req 6–7, mockup #karne-*).
// Önyüz hesap yapmaz (docs/architecture.md, yasak bağımlılık 7); değerler sunucudan gelecek.

const EMPTY_KPIS = [
  { eyebrow: 'Hedef → gerçekleşme', meta: 'Henüz hedef yok', hero: true },
  { eyebrow: 'Açık teklif hattı', meta: 'Henüz teklif yok', hero: false },
  { eyebrow: 'Bu ay gelir − gider', meta: 'Henüz kayıt yok', hero: false },
  { eyebrow: 'Geciken tahsilat', meta: 'Henüz kayıt yok', hero: false },
];

interface ScorecardPageProps {
  status: 'loading' | 'error' | 'ready';
  onRetry: () => void;
}

export function ScorecardPage({ status, onRetry }: ScorecardPageProps) {
  return (
    <main className="ct">
      <div>
        <h2>Karne</h2>
        <div className="sk-cell-id">Tüm tutarlar KDV hariç</div>
      </div>
      {status === 'loading' && (
        <div className="sk-kpis" aria-busy="true" aria-label="Karne yükleniyor">
          {EMPTY_KPIS.map(({ eyebrow }) => (
            <div key={eyebrow} className="sk-kpi" data-testid="kpi-skeleton">
              <div className="sk-skeleton" style={{ width: '60%' }} />
              <div className="sk-skeleton" style={{ height: 24 }} />
            </div>
          ))}
        </div>
      )}
      {status === 'error' && (
        <div className="sk-state sk-state-error" role="alert">
          <h3>Karne yüklenemedi</h3>
          <p>Sunucuya ulaşılamadı. Verileriniz güvende.</p>
          <button className="sk-btn" type="button" onClick={onRetry}>
            Yeniden dene
          </button>
        </div>
      )}
      {status === 'ready' && (
        <>
          <div className="sk-kpis">
            {EMPTY_KPIS.map(({ eyebrow, meta, hero }) => (
              <section
                key={eyebrow}
                className={hero ? 'sk-kpi sk-kpi-hero kpi-ghost' : 'sk-kpi kpi-ghost'}
                aria-label={eyebrow}
              >
                <div className="sk-kpi-eyebrow">{eyebrow}</div>
                <div className="sk-kpi-value">—</div>
                <div className="sk-kpi-meta">{meta}</div>
              </section>
            ))}
          </div>
          <div className="sk-state">
            <h3>Henüz veri yok</h3>
            <p>
              Karne, teklifler, işler ve tahsilatlar girildikçe dolar. Bu sürümde veri girişi henüz
              yok.
            </p>
          </div>
        </>
      )}
    </main>
  );
}
