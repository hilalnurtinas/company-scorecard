// İş ve Gelir Planı ekranı — spec 0012 Req 1–4, UX "Liste" durumları (mockup 0012 #gelir-plani-*).
// Süzgeç, arama, sıra, sayfalama, satır durumu (GECİKTİ ve gün sayısı) ve kart toplamları sunucuda;
// tutar yuvarlaması sunucuda (`amountWhole`); önyüz yalnız gösterir ve biçimlendirir
// (docs/architecture.md, yasak 7). "Yeni iş" teklifsiz doğrudan sözleşmeyle iş açar (spec 0036 Req 1, 8;
// mockup 0036 #gelir-plani-*). İş paneli (`/is-ve-gelir-plani/isler/<kimlik>`; spec 0037 Req 1, 2, 6):
// satır panelinin "İşi göster"iyle açılır; liste, süzgeç, arama ve sayfa değişmez, açan satır seçili
// kalır.
import { useCallback, useEffect, useLayoutEffect, useRef, useState, type ReactNode } from 'react';
import type { RevenueLineItem, RevenueStatusFilter as Filter, Role } from '../api/client';
import { formatAmountWhole, formatDate, formatPeriod } from '../quotes/formatAmount';
import { lineBadge } from '../quotes/JobSection';
import { canOpenDirectJob } from '../quotes/permissions';
import {
  matchRoute,
  navigate,
  QUOTES_PATH,
  REVENUE_PATH,
  revenueLinePath,
  useFromLineId,
  usePathname,
} from '../router';
import { JobPanel } from './JobPanel';
import { NewJobWizard } from './NewJobWizard';
import { RevenueLinePanel } from './RevenueLinePanel';
import { RevenueStatusFilter } from './RevenueStatusFilter';
import { RevenueSummaryCards } from './RevenueSummaryCards';
import { useCollectionSummary, useRevenueLines } from './useRevenueLines';

export const SEARCH_DEBOUNCE_MS = 300;
/** Sunucu sınırı: liste aramasıyla aynı (0005–0007, 200). */
const SEARCH_MAX_LENGTH = 200;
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

export function RevenuePlanPage({ role, lineId }: RevenuePlanPageProps) {
  // İş paneli rotası (spec 0037 Req 2) adresten okunur; açan satır `history.state`'tedir (plan R3).
  const route = matchRoute(usePathname());
  const jobId = route.name === 'revenue' ? route.jobId : undefined;
  const fromLineId = useFromLineId();
  const openerLineId = jobId === undefined ? undefined : fromLineId;
  /** Listede seçili satır: satır panelinin satırı ya da iş panelini açan satır (Req 1). */
  const selectedId = lineId ?? openerLineId;
  /** İş paneli "×"/Esc ile kapanınca odaklanacak liste satırı (UX "Accessibility"). */
  const focusRowAfterClose = useRef<string | undefined>(undefined);
  const [query, setQuery] = useState('');
  const [search, setSearch] = useState('');
  // Süzgeç sayfanın kendi durumudur (adreste değil): panel açılıp kapanınca korunur. Varsayılan
  // Açık (Req 3).
  const [status, setStatus] = useState<Filter>('open');
  const [page, setPage] = useState(1);
  const [reloadKey, setReloadKey] = useState(0);
  const lines = useRevenueLines({ search, status, page, reloadKey });
  const summary = useCollectionSummary(reloadKey);
  const canOpen = canOpenDirectJob(role);
  const [wizardOpen, setWizardOpen] = useState(false);
  /** "İŞ-NNN açıldı." — ekran okuyucuya duyurulur (Req 8). */
  const [announcement, setAnnouncement] = useState('');
  /** Sihirbazı açan "Yeni iş" düğmesi (başlık ya da boş durum): iptalde odak oraya döner. */
  const opener = useRef<HTMLButtonElement | null>(null);

  // Yazarken her tuşta istek atılmaz: son tuştan SEARCH_DEBOUNCE_MS sonra sunucuda aranır.
  useEffect(() => {
    const next = query.trim();
    if (next === search) return;
    const timer = setTimeout(() => {
      setSearch(next);
      setPage(1);
    }, SEARCH_DEBOUNCE_MS);
    return () => {
      clearTimeout(timer);
    };
  }, [query, search]);

  const closePanel = useCallback(() => {
    navigate(REVENUE_PATH);
  }, []);
  const closeJobPanel = useCallback(() => {
    // Açan satır yoksa (adresle açılış) boş dize: odak liste tablosuna (review round 1 F-3).
    focusRowAfterClose.current = openerLineId ?? '';
    navigate(REVENUE_PATH);
  }, [openerLineId]);

  // Kapatmadan sonra liste tek sütuna döner (tablo yeniden kurulur): odak açan satıra verilir; açan satır
  // listede değilse (süzgeçten düştü ya da adresle açıldı) liste tablosuna, liste boşsa (tablo çizilmez) her durumda
  // çizilen "Gelir planı" başlığına — odak <body>'ye düşmez (review round 1 F-3, round 2 F-1).
  useLayoutEffect(() => {
    const rowId = focusRowAfterClose.current;
    if (rowId === undefined || jobId !== undefined) return;
    focusRowAfterClose.current = undefined;
    const row =
      rowId === '' ? null : document.querySelector<HTMLElement>(`tr[data-line-id="${rowId}"]`);
    (
      row ??
      document.querySelector<HTMLElement>('table[data-revenue-lines]') ??
      document.querySelector<HTMLElement>('h2[data-revenue-heading]')
    )?.focus();
  });
  const handleCollected = useCallback(() => {
    // Tahsilattan sonra liste (süzgeç ve arama korunarak) ve özet kartlar yenilenir; kısmide
    // kalan satır listede görünür (UX "Sonuç", AC-7).
    setReloadKey((n) => n + 1);
  }, []);

  function openWizard(button: HTMLButtonElement) {
    opener.current = button;
    setAnnouncement('');
    setWizardOpen(true);
  }

  const newJobButton = (primary: boolean): ReactNode =>
    canOpen ? (
      <button
        className={primary ? 'sk-btn sk-btn-primary' : 'sk-btn'}
        type="button"
        onClick={(event) => {
          openWizard(event.currentTarget);
        }}
      >
        Yeni iş
      </button>
    ) : null;

  function changeStatus(next: Filter) {
    setStatus(next);
    setPage(1);
  }

  function clearFilter() {
    // "Süzgeci temizle": arama da silinir, tüm satırlar görünür.
    setQuery('');
    setSearch('');
    setStatus('all');
    setPage(1);
  }

  function retry() {
    if (lines.state.status === 'error') lines.retry();
    if (summary.state.status === 'error') summary.retry();
  }

  const failed = lines.state.status === 'error' || summary.state.status === 'error';
  const ready = lines.state.status === 'ready' && summary.state.status === 'ready';
  const organizationTotal =
    lines.state.status === 'ready' ? lines.state.data.organizationTotal : undefined;

  let body;
  if (failed) {
    body = (
      <div className="sk-state sk-state-error" role="alert">
        <h3>Gelir planı yüklenemedi</h3>
        <p>Sunucuya ulaşılamadı. Verileriniz güvende.</p>
        <button className="sk-btn" type="button" onClick={retry}>
          Yeniden dene
        </button>
      </div>
    );
  } else if (lines.state.status !== 'ready' || summary.state.status !== 'ready') {
    body = <PageSkeleton />;
  } else {
    const { data } = lines.state;
    body = (
      <>
        <RevenueSummaryCards summary={summary.state.summary} />
        {data.organizationTotal === 0 ? (
          <EmptyPlan newJob={newJobButton(false)} />
        ) : (
          <>
            <div className="cs-tools">
              <label className="cs-sr" htmlFor="revenue-search">
                Satır ara
              </label>
              <input
                className="cs-search"
                id="revenue-search"
                type="search"
                placeholder="İş no ya da müşteri ara"
                maxLength={SEARCH_MAX_LENGTH}
                value={query}
                onChange={(event) => {
                  setQuery(event.target.value);
                }}
              />
            </div>
            <RevenueStatusFilter value={status} onChange={changeStatus} />
            {data.items.length === 0 ? (
              <div className="sk-state" role="status">
                <h3>Bu durumda satır yok</h3>
                <p>Seçili süzgeç ve aramayla eşleşen satır bulunamadı.</p>
                <button className="sk-btn" type="button" onClick={clearFilter}>
                  Süzgeci temizle
                </button>
              </div>
            ) : (
              <>
                <LineTable items={data.items} selectedId={selectedId} />
                <Pager
                  page={data.page}
                  pageSize={data.pageSize}
                  total={data.total}
                  onPage={setPage}
                />
              </>
            )}
          </>
        )}
      </>
    );
  }

  const list = (
    <>
      <div className="cs-head">
        <div>
          <div className="sk-kpi-eyebrow">İş ve Gelir Planı</div>
          <h2 data-revenue-heading tabIndex={-1}>
            Gelir planı
          </h2>
          <div className="sk-cell-id">
            {ready && organizationTotal !== undefined
              ? `${organizationTotal} satır · Tüm tutarlar KDV hariç`
              : 'Tüm tutarlar KDV hariç'}
          </div>
        </div>
        {canOpen && <span className="sk-row">{newJobButton(true)}</span>}
      </div>
      {body}
    </>
  );

  // Canlı bölge ve sihirbaz ana kabın sabit yerinde: panel açılınca liste yeniden kurulsa da
  // duyuru kaybolmaz.
  const shared = (
    <>
      <div className="cs-sr" aria-live="polite">
        {announcement}
      </div>
      {wizardOpen && (
        <NewJobWizard
          onCancel={() => {
            // İptal ya da Esc: hiçbir şey yazılmaz, odak "Yeni iş" düğmesine döner (Req 2).
            setWizardOpen(false);
            if (opener.current?.isConnected === true) opener.current.focus();
          }}
          onDone={(job) => {
            // Liste (süzgeç ve arama korunarak) ve kartlar yenilenir; yeni işin ilk satırının paneli
            // süzgece uymasa da açılır, odak panelin başlığına gider (Req 8, öz-eleştiri G3).
            setWizardOpen(false);
            setReloadKey((n) => n + 1);
            setAnnouncement(`${job.number} açıldı.`);
            navigate(revenueLinePath(job.firstLineId));
          }}
        />
      )}
    </>
  );

  if (jobId !== undefined) {
    return (
      <main className="ct">
        {shared}
        <div className="cs-split">
          <div className="cs-left">{list}</div>
          <JobPanel
            key={jobId}
            id={jobId}
            role={role}
            fromLineId={openerLineId}
            onClose={closeJobPanel}
            // Geçişten sonra liste (süzgeç ve arama korunarak) ve kartlar yenilenir; panel açık kalır
            // (Req 6, öz-eleştiri G2).
            onTransitioned={handleCollected}
          />
        </div>
      </main>
    );
  }
  if (lineId === undefined) {
    return (
      <main className="ct">
        {shared}
        {list}
      </main>
    );
  }
  return (
    <main className="ct">
      {shared}
      <div className="cs-split">
        <div className="cs-left">{list}</div>
        <RevenueLinePanel
          key={lineId}
          id={lineId}
          role={role}
          onClose={closePanel}
          onCollected={handleCollected}
        />
      </div>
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

/**
 * Kurumda hiç gelir planı satırı yok (mockup 0036 #gelir-plani-bos): yetkili rolde "Yeni iş" ve
 * "Teklif Hattı'na git", Görüntüleyicide yalnız "Teklif Hattı'na git" (spec 0036 Req 1).
 */
function EmptyPlan({ newJob }: { newJob: ReactNode }) {
  return (
    <div className="sk-state" role="status">
      <h3>Henüz gelir planı yok</h3>
      <p>Kazanılan teklifler ve doğrudan sözleşmeler burada gelir planı satırlarıyla görünür.</p>
      <div className="sk-row rv-empty-actions">
        {newJob}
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
      <table className="sk-table" data-revenue-lines tabIndex={-1}>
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
      data-line-id={line.id}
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

interface PagerProps {
  page: number;
  pageSize: number;
  /** Süzgeç ve aramayla eşleşen satır sayısı (başlıktaki sayı kurumun tümüdür; Req 3). */
  total: number;
  onPage: (page: number) => void;
}

function Pager({ page, pageSize, total, onPage }: PagerProps) {
  // Sayfa sayısı yalnız gezinme içindir; tutar hesabı değildir.
  const pages = Math.max(1, Math.ceil(total / pageSize));
  return (
    <div className="cs-pager">
      <span>
        {total} satır · sayfa {page}/{pages}
      </span>
      <span className="sk-row">
        <button
          className="sk-btn"
          type="button"
          disabled={page <= 1}
          onClick={() => {
            onPage(page - 1);
          }}
        >
          Önceki
        </button>
        <button
          className="sk-btn"
          type="button"
          disabled={page >= pages}
          onClick={() => {
            onPage(page + 1);
          }}
        >
          Sonraki
        </button>
      </span>
    </div>
  );
}
