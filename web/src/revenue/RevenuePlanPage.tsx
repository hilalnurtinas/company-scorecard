// İş ve Gelir Planı ekranı — spec 0012 Req 1–4, UX "Liste" durumları (mockup 0012 #gelir-plani-*).
// Süzgeç, arama, sıra, sayfalama, satır durumu (GECİKTİ ve gün sayısı) ve kart toplamları sunucuda;
// tutar yuvarlaması sunucuda (`amountWhole`); önyüz yalnız gösterir ve biçimlendirir
// (docs/architecture.md, yasak 7).
import { useState } from 'react';
import type { RevenueLineItem, RevenueStatusFilter, Role } from '../api/client';
import { formatAmountWhole, formatDate, formatPeriod } from '../quotes/formatAmount';
import { lineBadge } from '../quotes/JobSection';
import { navigate, QUOTES_PATH, revenueLinePath } from '../router';
import { useCollectionSummary, useRevenueLines } from './useRevenueLines';

const SKELETON_ROWS = 6;
const COLUMNS: readonly { label: string; numeric?: boolean }[] = [
  { label: 'İş' },
  { label: 'Dönem' },
  { label: 'Tutar', numeric: true },
  { label: 'Durum' },
  { label: 'Tahsilat tarihi' },
];

interface RevenuePlanPageProps {
  /** Oturumdaki kullanıcının rolü; kurum bilgisi yüklenirken yok. */
  role: Role | undefined;
  /** Paneli açık satır (`/is-ve-gelir-plani/<kimlik>`); yoksa yalnız liste. */
  lineId: string | undefined;
}

export function RevenuePlanPage({ lineId }: RevenuePlanPageProps) {
  const [status] = useState<RevenueStatusFilter>('open');
  const [page] = useState(1);
  const [reloadKey] = useState(0);
  const lines = useRevenueLines({ search: '', status, page, reloadKey });
  const summary = useCollectionSummary(reloadKey);

  function retry() {
    if (lines.state.status === 'error') lines.retry();
    if (summary.state.status === 'error') summary.retry();
  }

  const failed = lines.state.status === 'error' || summary.state.status === 'error';
  const ready = lines.state.status === 'ready' && summary.state.status === 'ready';
  const organizationTotal =
    lines.state.status === 'ready' ? lines.state.data.organizationTotal : undefined;

  return (
    <main className="ct">
      <div className="cs-head">
        <div>
          <div className="sk-kpi-eyebrow">İş ve Gelir Planı</div>
          <h2>Gelir planı</h2>
          <div className="sk-cell-id">
            {ready && organizationTotal !== undefined
              ? `${organizationTotal} satır · Tüm tutarlar KDV hariç`
              : 'Tüm tutarlar KDV hariç'}
          </div>
        </div>
      </div>
      {failed ? (
        <div className="sk-state sk-state-error" role="alert">
          <h3>Gelir planı yüklenemedi</h3>
          <p>Sunucuya ulaşılamadı. Verileriniz güvende.</p>
          <button className="sk-btn" type="button" onClick={retry}>
            Yeniden dene
          </button>
        </div>
      ) : !ready || lines.state.status !== 'ready' ? (
        <PageSkeleton />
      ) : lines.state.data.organizationTotal === 0 ? (
        <EmptyPlan />
      ) : (
        <LineTable items={lines.state.data.items} selectedId={lineId} />
      )}
    </main>
  );
}

/** Yükleniyor: kart ve tablo iskeleti (mockup #gelir-plani-yukleniyor). */
function PageSkeleton() {
  return (
    <>
      <div className="qt-kpis" aria-busy="true" aria-label="Gelir planı yükleniyor">
        {Array.from({ length: 3 }, (_, index) => (
          <div key={index} className="sk-kpi">
            <div className="sk-skeleton" style={{ width: '60%' }} />
            <div className="sk-skeleton" style={{ height: 24 }} />
          </div>
        ))}
      </div>
      <div className="sk-table-wrap sk-pad" aria-hidden="true">
        {Array.from({ length: SKELETON_ROWS }, (_, row) => (
          <div key={row} className="sk-skeleton" data-testid="revenue-skeleton-row" />
        ))}
      </div>
    </>
  );
}

/** Kurumda hiç gelir planı satırı yok (mockup #gelir-plani-bos). */
function EmptyPlan() {
  return (
    <div className="sk-state" role="status">
      <h3>Henüz gelir planı yok</h3>
      <p>Kazanılan teklifler burada gelir planı satırlarıyla görünür.</p>
      <a
        className="sk-btn qt-link rv-link-btn"
        href={QUOTES_PATH}
        onClick={(event) => {
          event.preventDefault();
          navigate(QUOTES_PATH);
        }}
      >
        Teklif Hattı'na git
      </a>
    </div>
  );
}

function LineTable({
  items,
  selectedId,
}: {
  items: RevenueLineItem[];
  selectedId: string | undefined;
}) {
  return (
    <div className="sk-table-wrap">
      <table className="sk-table">
        <caption className="cs-sr">Gelir planı satırları</caption>
        <thead>
          <tr>
            {COLUMNS.map((column) => (
              <th
                key={column.label}
                scope="col"
                className={column.numeric === true ? 'num' : undefined}
              >
                {column.label}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {items.map((line) => (
            <LineRow key={line.id} line={line} selected={line.id === selectedId} />
          ))}
        </tbody>
      </table>
    </div>
  );
}

function LineRow({ line, selected }: { line: RevenueLineItem; selected: boolean }) {
  const open = () => {
    navigate(revenueLinePath(line.id));
  };
  const badge = lineBadge(line);
  return (
    <tr
      tabIndex={0}
      className={selected ? 'is-selected' : undefined}
      aria-current={selected ? 'true' : undefined}
      onClick={open}
      onKeyDown={(event) => {
        if (event.key === 'Enter') {
          event.preventDefault();
          open();
        }
      }}
    >
      <td>
        <span className="sk-cell-title">{line.jobNumber}</span>
        <span className="sk-cell-id">{line.customerTitle}</span>
      </td>
      <td>{formatPeriod(line.period)}</td>
      <td className="num">
        <span className="sk-amount">{formatAmountWhole(line.amountWhole)}</span>
      </td>
      <td>
        <span className={badge.className}>{badge.label}</span>
      </td>
      <td>{line.collectedDate === undefined ? '—' : formatDate(line.collectedDate)}</td>
    </tr>
  );
}
