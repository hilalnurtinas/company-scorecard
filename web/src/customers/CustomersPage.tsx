// Müşteriler listesi — spec 0005 Req 7–9, UX durumları (mockup #musteriler-*).
// Sıralama, arama ve sayfalama sunucuda; önyüz yalnız gösterir (docs/architecture.md, yasak 7).
import { useCallback, useEffect, useState, type ReactNode } from 'react';
import type { Customer, Role } from '../api/client';
import { PipelineTabs } from '../pipeline/PipelineTabs';
import {
  customerPath,
  CUSTOMERS_PATH,
  NEW_CUSTOMER_PATH,
  navigate,
  type CustomerPanelRoute,
} from '../router';
import { CustomerImportPanel } from './CustomerImportPanel';
import { CustomerPanel } from './CustomerPanel';
import { canWriteCustomers } from './permissions';
import { useCustomers } from './useCustomers';

export const SEARCH_DEBOUNCE_MS = 300;
/** Sunucu sınırı: ListCustomersQueryValidator.SearchMaxLength. */
const SEARCH_MAX_LENGTH = 200;
const SKELETON_ROWS = 6;
const COLUMNS = ['Unvan', 'Yetkili kişi', 'E-posta', 'Telefon', 'Etiketler'];

function Missing() {
  return <span className="cs-muted">—</span>;
}

function orMissing(value: string | undefined): ReactNode {
  return value === undefined || value === '' ? <Missing /> : value;
}

interface CustomersPageProps {
  /** Oturumdaki kullanıcının rolü; kurum bilgisi yüklenirken yok. */
  role: Role | undefined;
  panel: CustomerPanelRoute;
}

export function CustomersPage({ role, panel }: CustomersPageProps) {
  const canWrite = canWriteCustomers(role);
  const readOnly = role !== undefined && !canWrite;

  const [query, setQuery] = useState('');
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const [reloadKey, setReloadKey] = useState(0);
  // Aktarım paneli yerel durumdur (adres yok): açıkken kart paneli kapanır (spec 0021 Req 1).
  const [importing, setImporting] = useState(false);
  const { state, allTotal, retry } = useCustomers({ search, page, reloadKey });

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

  const closePanel = useCallback(() => {
    navigate(CUSTOMERS_PATH);
  }, []);
  const handleSaved = useCallback((customer: Customer, created: boolean) => {
    // Kart listede yerini alır: liste sunucudan yeniden yüklenir; yeni kartın paneli açılır.
    setReloadKey((n) => n + 1);
    if (created) navigate(customerPath(customer.id), { replace: true });
  }, []);

  const selectedId = panel.kind === 'card' ? panel.id : undefined;
  const newButton = canWrite ? (
    <button
      className="sk-btn sk-btn-primary"
      type="button"
      onClick={() => {
        setImporting(false);
        navigate(NEW_CUSTOMER_PATH);
      }}
    >
      Yeni müşteri
    </button>
  ) : null;
  const importButton = canWrite ? (
    <button
      className="sk-btn"
      type="button"
      onClick={() => {
        if (panel.kind !== 'none') navigate(CUSTOMERS_PATH);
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
          <h2>Müşteriler</h2>
          <div className="sk-cell-id">
            {state.status === 'ready' && allTotal !== undefined ? `${allTotal} müşteri` : '\u00a0'}
          </div>
        </div>
        {canWrite && (
          <span className="sk-row">
            {importButton}
            {newButton}
          </span>
        )}
      </div>
      <PipelineTabs active="customers" />
      <div className="cs-tools">
        <label className="cs-sr" htmlFor="customer-search">
          Müşteri ara
        </label>
        <input
          className="cs-search"
          id="customer-search"
          type="search"
          placeholder="Unvan, yetkili kişi ya da etiket ara"
          maxLength={SEARCH_MAX_LENGTH}
          value={query}
          onChange={(event) => {
            setQuery(event.target.value);
          }}
        />
      </div>
      {readOnly && <p className="cs-note">Müşterileri yalnız görüntüleyebilirsiniz.</p>}
      {state.status === 'loading' && (
        <div className="sk-table-wrap" aria-busy="true" aria-label="Müşteriler yükleniyor">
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
                <tr key={row} data-testid="customer-skeleton-row">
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
          <h3>Müşteriler yüklenemedi</h3>
          <p>Sunucuya ulaşılamadı. Verileriniz güvende.</p>
          <button className="sk-btn" type="button" onClick={retry}>
            Yeniden dene
          </button>
        </div>
      )}
      {state.status === 'ready' && state.data.items.length === 0 && state.search === '' && (
        <div className="sk-state">
          <h3>Henüz müşteri yok</h3>
          <p>Teklif hazırlamak için önce müşteri kartı açın.</p>
          {newButton}
        </div>
      )}
      {state.status === 'ready' && state.data.items.length === 0 && state.search !== '' && (
        <div className="sk-state">
          <h3>“{state.search}” ile eşleşen müşteri yok</h3>
          <p>Yazımı kontrol edin ya da aramayı temizleyip tüm listeye dönün.</p>
          <button className="sk-btn" type="button" onClick={clearSearch}>
            Aramayı temizle
          </button>
        </div>
      )}
      {state.status === 'ready' && state.data.items.length > 0 && (
        <>
          <div className="sk-table-wrap">
            <table className="sk-table">
              <caption className="cs-sr">Müşteriler</caption>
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
                {state.data.items.map((customer) => (
                  <CustomerRow
                    key={customer.id}
                    customer={customer}
                    selected={customer.id === selectedId}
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
          <CustomerImportPanel
            onClose={() => {
              setImporting(false);
            }}
            onImported={() => {
              setReloadKey((n) => n + 1);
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
        <CustomerPanel
          key={panel.kind === 'new' ? 'new' : panel.id}
          route={panel}
          role={role}
          onClose={closePanel}
          onSaved={handleSaved}
        />
      </div>
    </main>
  );
}

function CustomerRow({ customer, selected }: { customer: Customer; selected: boolean }) {
  const open = () => {
    navigate(customerPath(customer.id));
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
        <span className="sk-cell-title">{customer.title}</span>
      </td>
      <td>{orMissing(customer.contactName)}</td>
      <td>{orMissing(customer.email)}</td>
      <td>{orMissing(customer.phone)}</td>
      <td className="cs-tags">
        {customer.tags.length > 0 ? customer.tags.join(', ') : <Missing />}
      </td>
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
        {first}–{last} / {total} müşteri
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
