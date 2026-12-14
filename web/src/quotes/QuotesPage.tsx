// Teklifler listesi — spec 0006 Req 6–9, UX "Teklifler listesi" durumları (mockup #teklifler-*).
// Sıralama, arama, süzgeç ve sayfalama sunucuda; tutar yuvarlaması sunucuda (`amountWhole`);
// önyüz yalnız gösterir ve biçimlendirir (docs/architecture.md, yasak 7).
import { useCallback, useEffect, useState } from 'react';
import type { Quote, QuoteStatusFilter, Role } from '../api/client';
import { useCustomer } from '../customers/useCustomers';
import { PipelineTabs } from '../pipeline/PipelineTabs';
import {
  navigate,
  newQuotePath,
  quotePath,
  QUOTES_PATH,
  quotesPath,
  type QuotePanelRoute,
} from '../router';
import { formatAmountWhole, formatDate } from './formatAmount';
import { canWriteQuotes } from './permissions';
import { QuoteImportPanel } from './QuoteImportPanel';
import { QuotePanel } from './QuotePanel';
import { QuoteStatusBadge } from './QuoteStatusBadge';
import { QuoteSummaryCards } from './QuoteSummaryCards';
import { StatusFilter } from './StatusFilter';
import { useQuotes, useQuoteSummary } from './useQuotes';

export const SEARCH_DEBOUNCE_MS = 300;
/** Sunucu sınırı: ListQuotesQueryValidator (0005 ile aynı, 200). */
const SEARCH_MAX_LENGTH = 200;
const SKELETON_ROWS = 6;
const COLUMNS = ['No', 'Müşteri', 'Konu', 'Tutar', 'Durum', 'Yaş', 'Sorumlu', 'Teklif tarihi'];

interface QuotesPageProps {
  /** Oturumdaki kullanıcının rolü ve adı; kurum bilgisi yüklenirken yok. */
  role: Role | undefined;
  userName: string | undefined;
  panel: QuotePanelRoute;
  /**
   * Müşteri süzgeci (`/teklif-hatti/teklifler/musteri/<id>`, panel açıkken de); yoksa tüm teklifler.
   * Satır, "Yeni teklif", kapatma ve (teklif o müşterininse) kayıt sonrası adresler süzgeci korur.
   */
  customerId: string | undefined;
}

export function QuotesPage({ role, userName, panel, customerId }: QuotesPageProps) {
  const canWrite = canWriteQuotes(role);
  const readOnly = role !== undefined && !canWrite;

  const [query, setQuery] = useState('');
  const [search, setSearch] = useState('');
  // Durum süzgeci sayfanın kendi durumudur (adreste değil): panel açılıp kapanınca ve geçişten
  // sonra korunur (spec 0007 Req 10) — panel değişiminde bu bileşen yeniden kurulmaz.
  const [status, setStatus] = useState<QuoteStatusFilter>('all');
  const [page, setPage] = useState(1);
  const [reloadKey, setReloadKey] = useState(0);
  // Aktarım paneli yerel durumdur (adres yok): açıkken teklif paneli kapanır (spec 0022 Req 1).
  const [importing, setImporting] = useState(false);
  const [summaryKey, setSummaryKey] = useState(0);
  const { state, allTotal, retry } = useQuotes({ search, customerId, status, page, reloadKey });
  const summary = useQuoteSummary(customerId, summaryKey);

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

  function clearSearch() {
    setQuery('');
    setSearch('');
    setPage(1);
  }

  function changeStatus(next: QuoteStatusFilter) {
    setStatus(next);
    setPage(1);
  }

  const closePanel = useCallback(() => {
    navigate(quotesPath(customerId));
  }, [customerId]);
  const handleSaved = useCallback(
    (quote: Quote, created: boolean) => {
      // Teklif listede yerini alır (son değişiklik sırası sunucuda): liste yeniden yüklenir;
      // yeni teklifin paneli kendi adresinde açılır. Başka müşteriye kaydedildiyse süzülmüş
      // listede görünmez: süzgeçsiz teklif adresine geçilir.
      setReloadKey((n) => n + 1);
      if (!created) return;
      const filter = quote.customerId === customerId ? customerId : undefined;
      navigate(quotePath(quote.id, filter), { replace: true });
    },
    [customerId],
  );

  const handleTransitioned = useCallback(() => {
    // Durum değişti (kazanma dahil): liste (süzgeçler korunarak) ve özet kartlar yenilenir
    // (spec 0007 Req 10, spec 0011 Req 14).
    setReloadKey((n) => n + 1);
    setSummaryKey((n) => n + 1);
  }, []);

  const selectedId = panel.kind === 'quote' ? panel.id : undefined;
  const noQuotesAtAll =
    state.status === 'ready' &&
    state.data.items.length === 0 &&
    state.search === '' &&
    state.filter === 'all' &&
    customerId === undefined;
  const newButton = canWrite ? (
    <button
      className="sk-btn sk-btn-primary"
      type="button"
      onClick={() => {
        setImporting(false);
        navigate(newQuotePath(customerId));
      }}
    >
      Yeni teklif
    </button>
  ) : null;
  const importButton = canWrite ? (
    <button
      className="sk-btn"
      type="button"
      onClick={() => {
        if (panel.kind !== 'none') navigate(quotesPath(customerId));
        setImporting(true);
      }}
    >
      Excel'den aktar
    </button>
  ) : null;

  const list = (
    <>
      <div className="cs-head">
        <div>
          <div className="sk-kpi-eyebrow">Teklif Hattı</div>
          <h2>Teklifler</h2>
          <div className="sk-cell-id">
            {state.status === 'ready' && allTotal !== undefined
              ? `${allTotal} teklif · Tüm tutarlar KDV hariç`
              : 'Tüm tutarlar KDV hariç'}
          </div>
        </div>
        {canWrite && (
          <span className="sk-row">
            {importButton}
            {newButton}
          </span>
        )}
      </div>
      <QuoteSummaryCards state={summary.state} onRetry={summary.retry} />
      <PipelineTabs active="quotes" />
      <div className="cs-tools">
        <label className="cs-sr" htmlFor="quote-search">
          Teklif ara
        </label>
        <input
          className="cs-search"
          id="quote-search"
          type="search"
          placeholder="Teklif no, müşteri ya da konu ara"
          maxLength={SEARCH_MAX_LENGTH}
          value={query}
          onChange={(event) => {
            setQuery(event.target.value);
          }}
        />
        {customerId !== undefined && <CustomerFilterChip customerId={customerId} />}
      </div>
      {/* Mockup 0007/0008 sırası: arama → bilgi notu → durum süzgeci. */}
      {readOnly && <p className="cs-note">Teklifleri yalnız görüntüleyebilirsiniz.</p>}
      {/* Kurumda hiç teklif yokken süzülecek bir şey yok: süzgeç gösterilmez (plan A-2). */}
      {!noQuotesAtAll && <StatusFilter value={status} onChange={changeStatus} />}
      {state.status === 'loading' && (
        <div className="sk-table-wrap" aria-busy="true" aria-label="Teklifler yükleniyor">
          <table className="sk-table">
            <thead>
              <tr>
                {COLUMNS.map((column) => (
                  <th key={column} scope="col">
                    {column}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {Array.from({ length: SKELETON_ROWS }, (_, row) => (
                <tr key={row} data-testid="quote-skeleton-row">
                  {COLUMNS.map((column) => (
                    <td key={column}>
                      <div className="sk-skeleton" />
                    </td>
                  ))}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {state.status === 'error' && (
        <div className="sk-state sk-state-error" role="alert">
          <h3>Teklifler yüklenemedi</h3>
          <p>Sunucuya ulaşılamadı. Verileriniz güvende.</p>
          <button className="sk-btn" type="button" onClick={retry}>
            Yeniden dene
          </button>
        </div>
      )}
      {noQuotesAtAll && (
        <div className="sk-state">
          <h3>Henüz teklif yok</h3>
          <p>İlk teklifinizi bir müşteri kartına bağlayarak oluşturun.</p>
          {/* Panel açıkken (ör. "müşteri yok") boş durumda ikinci bir "Yeni teklif" gösterilmez. */}
          {panel.kind === 'none' ? newButton : null}
        </div>
      )}
      {state.status === 'ready' &&
        state.data.items.length === 0 &&
        state.search === '' &&
        state.filter === 'all' &&
        customerId !== undefined && (
          <div className="sk-state">
            <h3>Bu müşterinin henüz teklifi yok</h3>
            {panel.kind === 'none' ? newButton : null}
          </div>
        )}
      {state.status === 'ready' && state.data.items.length === 0 && state.search !== '' && (
        <div className="sk-state">
          <h3>“{state.search}” ile eşleşen teklif yok</h3>
          <p>Yazımı kontrol edin ya da aramayı temizleyip tüm listeye dönün.</p>
          <button className="sk-btn" type="button" onClick={clearSearch}>
            Aramayı temizle
          </button>
        </div>
      )}
      {state.status === 'ready' &&
        state.data.items.length === 0 &&
        state.search === '' &&
        state.filter !== 'all' && (
          <div className="sk-state">
            <h3>Bu durumda teklif yok</h3>
            <p>Başka bir durum seçin ya da süzgeci temizleyin.</p>
            <button
              className="sk-btn"
              type="button"
              onClick={() => {
                changeStatus('all');
              }}
            >
              Süzgeci temizle
            </button>
          </div>
        )}
      {state.status === 'ready' && state.data.items.length > 0 && (
        <>
          <div className="sk-table-wrap">
            <table className="sk-table">
              <caption className="cs-sr">Teklifler</caption>
              <thead>
                <tr>
                  {COLUMNS.map((column) => (
                    <th key={column} scope="col">
                      {column}
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {state.data.items.map((quote) => (
                  <QuoteRow
                    key={quote.id}
                    quote={quote}
                    selected={quote.id === selectedId}
                    customerId={customerId}
                  />
                ))}
              </tbody>
            </table>
          </div>
          <Pager
            page={state.data.page}
            pageSize={state.data.pageSize}
            total={state.data.total}
            shown={state.data.items.length}
            onPage={setPage}
          />
        </>
      )}
    </>
  );

  if (importing && panel.kind === 'none') {
    return (
      <main className="ct">
        <div className="cs-split">
          <div className="cs-left">{list}</div>
          <QuoteImportPanel
            onClose={() => {
              setImporting(false);
            }}
            onImported={() => {
              setReloadKey((n) => n + 1);
              setSummaryKey((n) => n + 1);
            }}
          />
        </div>
      </main>
    );
  }
  if (panel.kind === 'none') return <main className="ct">{list}</main>;
  return (
    <main className="ct">
      <div className="cs-split">
        <div className="cs-left">{list}</div>
        <QuotePanel
          key={panel.kind === 'new' ? 'new' : panel.id}
          route={panel}
          role={role}
          userName={userName}
          listPath={quotesPath(customerId)}
          onClose={closePanel}
          onSaved={handleSaved}
          onTransitioned={handleTransitioned}
        />
      </div>
    </main>
  );
}

/** "Müşteri: <unvan> ×" — süzgeç görünür ve tek dokunuşla kaldırılır (Req 7). */
function CustomerFilterChip({ customerId }: { customerId: string }) {
  const { state } = useCustomer(customerId);

  useEffect(() => {
    // Müşteri yok ya da başka kurumun: varlığı söylenmez, süzgeçsiz listeye dönülür (Req 10).
    if (state.status === 'not-found') navigate(QUOTES_PATH, { replace: true });
  }, [state.status]);

  return (
    <span className="pl-chip" aria-busy={state.status === 'loading'}>
      Müşteri: {state.status === 'ready' ? state.customer.title : '…'}
      <button
        type="button"
        aria-label="Müşteri süzgecini kaldır"
        onClick={() => {
          navigate(QUOTES_PATH);
        }}
      >
        ×
      </button>
    </span>
  );
}

function QuoteRow({
  quote,
  selected,
  customerId,
}: {
  quote: Quote;
  selected: boolean;
  customerId: string | undefined;
}) {
  const open = () => {
    navigate(quotePath(quote.id, customerId));
  };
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
        <span className="sk-cell-title">{quote.number}</span>
        {/* Geçerli sürüm: son gönderilmiş sürüm (spec 0008 Req 12); TASLAK'ta R0. */}
        <span className="sk-cell-id">{quote.currentRevision}</span>
      </td>
      <td>{quote.customerTitle}</td>
      <td>{quote.subject}</td>
      <td>
        <span className="sk-amount">{formatAmountWhole(quote.amountWhole)}</span>
        {/* REVİZYONDA: taslak sürümün tutarı ayrıca; hiçbir toplama girmez (spec 0008 Req 7, 12). */}
        {quote.draftRevision !== undefined && (
          <span className="sk-cell-id">
            {quote.draftRevision.revision} taslak:{' '}
            {formatAmountWhole(quote.draftRevision.amountWhole)}
          </span>
        )}
      </td>
      <td>
        {/* Kazanılmış teklif: "KAZANILDI → İŞ-001" (spec 0011 Req 14). */}
        <QuoteStatusBadge quote={quote} />
        {/* Spec 0030 Req 7: açık teklifte müşteri kararı düz metin (Badge eşlemesinde karşılığı yok). */}
        {quote.status === 'sent' && quote.customerDecision !== undefined && (
          <span className="sk-cell-id">
            {quote.customerDecision === 'approved' ? 'Müşteri onayladı' : 'Müşteri reddetti'}
          </span>
        )}
      </td>
      {/* Yaş yalnız açık tekliflerde gelir; kapalı ve kazanılmış teklifte "—" (spec 0011 Req 14). */}
      <td>{quote.ageDays === undefined ? '—' : `${quote.ageDays} g`}</td>
      <td>{quote.assigneeName}</td>
      <td>{formatDate(quote.quoteDate)}</td>
    </tr>
  );
}

interface PagerProps {
  page: number;
  pageSize: number;
  total: number;
  shown: number;
  onPage: (page: number) => void;
}

function Pager({ page, pageSize, total, shown, onPage }: PagerProps) {
  const first = (page - 1) * pageSize + 1;
  const last = first + shown - 1;
  return (
    <div className="cs-pager">
      <span>
        {first}–{last} / {total} teklif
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
          disabled={last >= total}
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
