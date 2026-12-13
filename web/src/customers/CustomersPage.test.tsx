import { act, fireEvent, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { CINAR, customerPage, MAVIKENT, SELVI, withOrganization } from '../test/customers';
import { deferred, json, mockFetch, problem } from '../test/fetch';
import { freezeClock, NOW, renderAt, signIn } from '../test/render';
import { SEARCH_DEBOUNCE_MS } from './CustomersPage';

const LIST_PATH = '/teklif-hatti/musteriler';

/** 50 kartlık ilk sayfa (62 müşteri): üç bilinen kart + uydurma doldurma kartları. */
function firstPage() {
  const filler = Array.from({ length: 47 }, (_, i) => ({
    id: `00000000-0000-4000-8000-${String(i).padStart(12, '0')}`,
    title: `Zeytin Kooperatifi ${i + 1}`,
    tags: [],
    version: 1,
  }));
  return customerPage([CINAR, MAVIKENT, SELVI, ...filler], 62);
}

/** İkinci sayfa: kalan 12 kart. */
function secondPage() {
  return Array.from({ length: 12 }, (_, i) => ({
    id: `00000000-0000-4000-9000-${String(i).padStart(12, '0')}`,
    title: `Zümrüt Tekstil ${i + 1}`,
    tags: [],
    version: 1,
  }));
}

function listRequests(spy: ReturnType<typeof mockFetch>) {
  return spy.mock.calls
    .map(([request]) => new URL(request.url))
    .filter((url) => url.pathname === '/api/customers');
}

/** Arama kutusuna yazar ve bekleme süresini sahte saatle ilerletir (docs/testing.md, Determinism). */
function typeSearch(input: HTMLElement, value: string) {
  vi.useFakeTimers({ toFake: ['Date', 'setTimeout', 'clearTimeout'] });
  vi.setSystemTime(NOW);
  fireEvent.change(input, { target: { value } });
  act(() => {
    vi.advanceTimersByTime(SEARCH_DEBOUNCE_MS - 1);
  });
  const beforeDebounce = vi.mocked(fetch).mock.calls.length;
  act(() => {
    vi.advanceTimersByTime(1);
  });
  vi.useRealTimers();
  freezeClock();
  return beforeDebounce;
}

describe('CustomersPage', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('müşteriler geldiğinde iken başlığı, sayıyı, tabloyu ve sayfalamayı gösterir', async () => {
    mockFetch(withOrganization('sales', () => json(200, firstPage())));
    renderAt(LIST_PATH);

    const table = await screen.findByRole('table', { name: 'Müşteriler' });
    expect(screen.getByText('Teklif Hattı', { selector: '.sk-kpi-eyebrow' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 2, name: 'Müşteriler' })).toBeInTheDocument();
    expect(screen.getByText('62 müşteri')).toBeInTheDocument();
    expect(await screen.findByRole('button', { name: 'Yeni müşteri' })).toBeEnabled();
    const search = screen.getByRole('searchbox', { name: 'Müşteri ara' });
    expect(search).toHaveAttribute('placeholder', 'Unvan, yetkili kişi ya da etiket ara');
    // Sunucu sınırı (ListCustomersQueryValidator): 200 karakter (review round 1 L-3).
    expect(search).toHaveAttribute('maxlength', '200');

    expect(
      within(table)
        .getAllByRole('columnheader')
        .map((th) => th.textContent),
    ).toEqual(['Unvan', 'Yetkili kişi', 'E-posta', 'Telefon', 'Etiketler']);
    const rows = within(table).getAllByRole('row').slice(1);
    expect(rows).toHaveLength(50);
    expect(rows[0]).toHaveTextContent('Çınar MimarlıkElif Çınarelif@cinar.example');
    expect(within(rows[0] as HTMLElement).getByText('mimari, kamu')).not.toHaveClass('sk-badge');
    // Eksik değer "—" ile gösterilir.
    const mavikent = within(rows[1] as HTMLElement).getAllByRole('cell');
    expect(mavikent.map((cell) => cell.textContent)).toEqual([
      'Mavikent Gıda',
      '—',
      '—',
      '0242 555 08 80',
      'gıda',
    ]);
    expect(rows[0]).toHaveAttribute('tabindex', '0');

    expect(screen.getByText('1–50 / 62 müşteri')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Önceki' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Sonraki' })).toBeEnabled();
    expect(screen.queryByText('Müşterileri yalnız görüntüleyebilirsiniz.')).not.toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('Sonraki tıklandığında iken ikinci sayfayı sunucudan ister ve aralığı gösterir', async () => {
    const spy = mockFetch(
      withOrganization('owner', (request) =>
        new URL(request.url).searchParams.get('page') === '2'
          ? json(200, customerPage(secondPage(), 62, 2))
          : json(200, firstPage()),
      ),
    );
    renderAt(LIST_PATH);

    const user = userEvent.setup();
    await user.click(await screen.findByRole('button', { name: 'Sonraki' }));

    expect(await screen.findByText('51–62 / 62 müşteri')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Önceki' })).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Sonraki' })).toBeDisabled();
    expect(listRequests(spy).map((url) => url.searchParams.get('page'))).toEqual(['1', '2']);
  });

  it('satır tıklandığında ya da Enter ile iken kartın adresine gider', async () => {
    mockFetch(
      withOrganization('viewer', (request) => {
        const card = [CINAR, SELVI].find((c) => new URL(request.url).pathname.endsWith(c.id));
        return json(200, card ?? customerPage([CINAR, SELVI]));
      }),
    );
    renderAt(LIST_PATH);

    const user = userEvent.setup();
    const cell = await screen.findByText('Selvi Yapı Ltd. Şti.');
    await user.click(cell);
    expect(window.location.pathname).toBe(`${LIST_PATH}/${SELVI.id}`);
    expect(await screen.findByRole('region', { name: 'Müşteri kartı' })).toHaveTextContent(
      'Selvi Yapı Ltd. Şti.',
    );
    const selviRow = screen.getByText('Selvi Yapı Ltd. Şti.', { selector: 'td *' }).closest('tr');
    expect(selviRow).toHaveClass('is-selected');
    expect(selviRow).toHaveAttribute('aria-current', 'true');

    const cinarRow = screen.getByText('Çınar Mimarlık').closest('tr') as HTMLElement;
    cinarRow.focus();
    await user.keyboard('{Enter}');
    expect(window.location.pathname).toBe(`${LIST_PATH}/${CINAR.id}`);
  });

  it('kurumda müşteri yokken iken Sahip/Satış\'a "Henüz müşteri yok" ve "Yeni müşteri" gösterir', async () => {
    mockFetch(withOrganization('owner', () => json(200, customerPage([]))));
    renderAt(LIST_PATH);

    const heading = await screen.findByRole('heading', { name: 'Henüz müşteri yok' });
    const state = heading.parentElement as HTMLElement;
    expect(state).toHaveTextContent('Teklif hazırlamak için önce müşteri kartı açın.');
    expect(screen.getByText('0 müşteri')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();

    const user = userEvent.setup();
    await user.click(await within(state).findByRole('button', { name: 'Yeni müşteri' }));
    expect(window.location.pathname).toBe(`${LIST_PATH}/yeni`);
  });

  // Spec 0021 Req 1: "Excel'den aktar" yalnız Sahip ve Satış'ta; aktarım paneli sağda açılır.
  it.each(['owner', 'sales'] as const)(
    '%s rolünde iken "Excel\'den aktar" aktarım panelini açar, kapat kapatır',
    async (role) => {
      mockFetch(withOrganization(role, () => json(200, firstPage())));
      renderAt(LIST_PATH);

      const user = userEvent.setup();
      await user.click(await screen.findByRole('button', { name: "Excel'den aktar" }));
      const panel = screen.getByRole('region', { name: "Excel'den müşteri aktar" });
      expect(within(panel).getByRole('button', { name: 'Şablonu indir' })).toBeInTheDocument();
      expect(screen.getByRole('table', { name: 'Müşteriler' })).toBeInTheDocument();

      await user.click(within(panel).getByRole('button', { name: 'Paneli kapat' }));
      expect(
        screen.queryByRole('region', { name: "Excel'den müşteri aktar" }),
      ).not.toBeInTheDocument();
    },
  );

  it.each(['finance', 'viewer'] as const)(
    'kurumda müşteri yokken iken %s rolüne yalnız metin gösterir, düğme yok',
    async (role) => {
      mockFetch(withOrganization(role, () => json(200, customerPage([]))));
      renderAt(LIST_PATH);

      expect(await screen.findByText('Müşterileri yalnız görüntüleyebilirsiniz.')).toBeVisible();
      const heading = screen.getByRole('heading', { name: 'Henüz müşteri yok' });
      expect(heading.parentElement).toHaveTextContent(
        'Teklif hazırlamak için önce müşteri kartı açın.',
      );
      // Üst şeridin düğmeleri (tema, çıkış) rol yetkisinden bağımsızdır; sayfanın kendi düğmeleri olmamalı.
      expect(
        screen.queryAllByRole('button').filter((b) => b.closest('.sk-topbar') === null),
      ).toHaveLength(0);
    },
  );

  it('aramada sonuç yokken iken "“poyraz” ile eşleşen müşteri yok" ve "Aramayı temizle" gösterir', async () => {
    const spy = mockFetch(
      withOrganization('sales', (request) =>
        new URL(request.url).searchParams.get('search') === 'poyraz'
          ? json(200, customerPage([]))
          : json(200, firstPage()),
      ),
    );
    renderAt(LIST_PATH);
    await screen.findByRole('table', { name: 'Müşteriler' });

    const callsBefore = spy.mock.calls.length;
    const callsBeforeDebounce = typeSearch(
      screen.getByRole('searchbox', { name: 'Müşteri ara' }),
      'poyraz',
    );
    // Bekleme süresi dolmadan sunucuya istek gitmez.
    expect(callsBeforeDebounce).toBe(callsBefore);

    expect(
      await screen.findByRole('heading', { name: '“poyraz” ile eşleşen müşteri yok' }),
    ).toBeInTheDocument();
    expect(screen.getByText('62 müşteri')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
    expect(listRequests(spy).at(-1)?.searchParams.get('search')).toBe('poyraz');
    expect(listRequests(spy).at(-1)?.searchParams.get('page')).toBe('1');

    const user = userEvent.setup();
    await user.click(screen.getByRole('button', { name: 'Aramayı temizle' }));
    expect(await screen.findByRole('table', { name: 'Müşteriler' })).toBeInTheDocument();
    expect(screen.getByRole('searchbox', { name: 'Müşteri ara' })).toHaveValue('');
    expect(listRequests(spy).at(-1)?.searchParams.has('search')).toBe(false);
  });

  it('arama açıkken yeni kart kaydedildiğinde iken başlıktaki müşteri sayısı da artar', async () => {
    const poyraz = { id: '44444444-4444-4444-8444-444444444444', title: 'Poyraz Elektrik' };
    let created = false;
    mockFetch(
      withOrganization('sales', (request) => {
        const url = new URL(request.url);
        if (request.method === 'POST') {
          created = true;
          return json(201, { ...poyraz, tags: [], version: 1 });
        }
        if (url.pathname.endsWith(poyraz.id)) return json(200, { ...poyraz, tags: [], version: 1 });
        if (url.searchParams.has('search')) return json(200, customerPage([SELVI]));
        return json(200, { ...firstPage(), total: created ? 63 : 62 });
      }),
    );
    renderAt(LIST_PATH);
    await screen.findByRole('table', { name: 'Müşteriler' });
    expect(screen.getByText('62 müşteri')).toBeInTheDocument();

    typeSearch(screen.getByRole('searchbox', { name: 'Müşteri ara' }), 'selvi');
    expect(await screen.findByText('1–1 / 1 müşteri')).toBeInTheDocument();
    expect(screen.getByText('62 müşteri')).toBeInTheDocument();

    const user = userEvent.setup();
    await user.click(screen.getByRole('button', { name: 'Yeni müşteri' }));
    const form = await screen.findByRole('form', { name: 'Yeni müşteri' });
    await user.type(within(form).getByLabelText('Unvan (zorunlu)'), poyraz.title);
    await user.click(within(form).getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByText('63 müşteri')).toBeInTheDocument();
    expect(screen.getByRole('searchbox', { name: 'Müşteri ara' })).toHaveValue('selvi');
  });

  it('liste yüklenirken iken iskelet satırları aria-busy ile gösterir', async () => {
    const pending = deferred();
    mockFetch(withOrganization('owner', () => pending.promise));
    renderAt(LIST_PATH);

    const busy = screen.getByLabelText('Müşteriler yükleniyor');
    expect(busy).toHaveAttribute('aria-busy', 'true');
    expect(within(busy).getAllByTestId('customer-skeleton-row')).toHaveLength(6);
    expect(screen.getByRole('searchbox', { name: 'Müşteri ara' })).toBeInTheDocument();
    expect(screen.queryByText(/müşteri$/)).not.toBeInTheDocument();
    expect(screen.queryByText('Henüz müşteri yok')).not.toBeInTheDocument();

    pending.resolve(json(200, firstPage()));
    expect(await screen.findByRole('table', { name: 'Müşteriler' })).toBeInTheDocument();
    expect(screen.queryByLabelText('Müşteriler yükleniyor')).not.toBeInTheDocument();
  });

  it('sunucu hata verdiğinde iken "Müşteriler yüklenemedi" gösterir, "Yeniden dene" yeniden yükler', async () => {
    let calls = 0;
    mockFetch(
      withOrganization('owner', () => {
        calls += 1;
        return calls === 1 ? problem(500, 'Sunucu hatası') : json(200, firstPage());
      }),
    );
    renderAt(LIST_PATH);

    const alert = await screen.findByRole('alert');
    expect(
      within(alert).getByRole('heading', { name: 'Müşteriler yüklenemedi' }),
    ).toBeInTheDocument();
    expect(alert).toHaveTextContent('Sunucuya ulaşılamadı. Verileriniz güvende.');
    expect(alert).not.toHaveTextContent('500');
    expect(screen.queryByRole('table')).not.toBeInTheDocument();

    const user = userEvent.setup();
    await user.click(within(alert).getByRole('button', { name: 'Yeniden dene' }));
    expect(await screen.findByRole('table', { name: 'Müşteriler' })).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(calls).toBe(2);
  });

  it.each(['finance', 'viewer'] as const)(
    '%s rolünde iken liste salt okunurdur: "Yeni müşteri" yok, bilgi notu var',
    async (role) => {
      mockFetch(withOrganization(role, () => json(200, firstPage())));
      renderAt(LIST_PATH);

      expect(await screen.findByText('Müşterileri yalnız görüntüleyebilirsiniz.')).toBeVisible();
      expect(screen.getByRole('table', { name: 'Müşteriler' })).toBeInTheDocument();
      expect(screen.getByText('62 müşteri')).toBeInTheDocument();
      expect(screen.queryByRole('button', { name: 'Yeni müşteri' })).not.toBeInTheDocument();
      expect(screen.getByRole('searchbox', { name: 'Müşteri ara' })).toBeEnabled();
    },
  );

  it('Müşteriler sekmesindeyken iken Teklif Hattı sekmeleri görünür, Müşteriler seçili; Teklifler sekmesi teklifleri açar', async () => {
    mockFetch(
      withOrganization('sales', (request) =>
        new URL(request.url).pathname === '/api/quotes'
          ? json(200, { items: [], total: 0, page: 1, pageSize: 50 })
          : json(200, firstPage()),
      ),
    );
    renderAt(LIST_PATH);

    await screen.findByRole('table', { name: 'Müşteriler' });
    const tablist = screen.getByRole('tablist', { name: 'Teklif Hattı' });
    const tabs = within(tablist).getAllByRole('tab');
    expect(tabs.map((tab) => tab.textContent)).toEqual(['Teklifler', 'Müşteriler']);
    expect(tabs[1]).toHaveAttribute('aria-selected', 'true');
    expect(tabs[1]).toHaveAttribute('href', LIST_PATH);
    expect(tabs[0]).toHaveAttribute('aria-selected', 'false');

    const user = userEvent.setup();
    await user.click(tabs[0] as HTMLElement);
    expect(window.location.pathname).toBe('/teklif-hatti/teklifler');
    expect(await screen.findByRole('heading', { level: 2, name: 'Teklifler' })).toBeVisible();
  });
});
