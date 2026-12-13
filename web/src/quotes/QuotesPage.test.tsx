import { act, fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { CINAR, customerPage, withOrganization } from '../test/customers';
import { deferred, json, mockFetch, problem, type Handler } from '../test/fetch';
import {
  DORUKKAYA,
  GIZEM,
  QUOTE_038,
  QUOTE_040,
  QUOTE_040_REVISED,
  QUOTE_041,
  QUOTE_041_WON,
  quotePage,
  SELIM,
  SUMMARY_NONE,
} from '../test/quotes';
import { freezeClock, NOW, renderAt, signIn } from '../test/render';
import { PICKER_DEBOUNCE_MS } from './CustomerPicker';
import { SEARCH_DEBOUNCE_MS } from './QuotesPage';

const LIST_PATH = '/teklif-hatti/teklifler';
const CINAR_PATH = `${LIST_PATH}/musteri/${CINAR.id}`;

/** 50 tekliflik ilk sayfa (51 teklif): üç bilinen teklif + uydurma doldurma teklifleri. */
function firstPage() {
  const filler = Array.from({ length: 47 }, (_, i) => ({
    ...QUOTE_040,
    id: `00000000-0000-4000-8000-${String(i).padStart(12, '0')}`,
    number: `TKF-2026-${String(37 - i).padStart(3, '0')}`,
    subject: `Bakım işi ${i + 1}`,
  }));
  return quotePage([QUOTE_041, QUOTE_040, QUOTE_038, ...filler], 51);
}

/** İkinci sayfa: 51. teklif. */
function secondPage() {
  return quotePage([{ ...QUOTE_040, id: 'c0000001-0000-4000-8000-000000000001' }], 51, 2);
}

/** /api/quotes → `quotes`; teklif ve Çınar kartı kimlikle; organizasyon → `role`. */
function quoteApi(role: 'owner' | 'sales' | 'finance' | 'viewer', quotes: Handler) {
  return withOrganization(role, (request) => {
    const path = new URL(request.url).pathname;
    if (path === `/api/customers/${CINAR.id}`) return json(200, CINAR);
    if (path === '/api/quotes') return quotes(request);
    if (path === '/api/quotes/summary') return json(200, SUMMARY_NONE);
    if (path.endsWith('/history')) return json(200, []);
    const quote = [QUOTE_041, QUOTE_040].find((q) => path === `/api/quotes/${q.id}`);
    return quote !== undefined ? json(200, quote) : problem(404, 'Bulunamadı');
  });
}

/** Kaydedilen yeni teklif: verilen müşterinin (sunucunun döndürdüğü gibi). */
function createdFor(customer: { id: string; title: string }) {
  return {
    ...QUOTE_040,
    id: 'c0000042-0000-4000-8000-000000000042',
    number: 'TKF-2026-042',
    customerId: customer.id,
    customerTitle: customer.title,
    subject: 'Toplantı salonu ses sistemi',
  };
}

/** Yeni teklif kaydı için sahte API: müşteri araması, sorumlular, POST → `created`. */
function saveApi(created: ReturnType<typeof createdFor>) {
  const cinarQuotes = [QUOTE_040, { ...QUOTE_040, id: QUOTE_038.id, number: 'TKF-2026-035' }];
  return withOrganization('owner', (request) => {
    const url = new URL(request.url);
    const path = url.pathname;
    if (request.method === 'POST' && path === '/api/quotes') return json(201, created);
    if (path === '/api/organizations/current/assignees') return json(200, [GIZEM, SELIM]);
    if (path === '/api/customers') {
      const search = url.searchParams.get('search')?.toLocaleLowerCase('tr-TR') ?? '';
      const items = [DORUKKAYA, CINAR].filter((c) =>
        c.title.toLocaleLowerCase('tr-TR').includes(search),
      );
      return json(200, customerPage(items));
    }
    if (path === `/api/customers/${CINAR.id}`) return json(200, CINAR);
    if (path === '/api/quotes') {
      return url.searchParams.get('customerId') === CINAR.id
        ? json(200, quotePage(cinarQuotes))
        : json(200, firstPage());
    }
    if (path === `/api/quotes/${created.id}`) return json(200, created);
    return problem(404, 'Bulunamadı');
  });
}

/** Açık "Yeni teklif" formunda müşteriyi seçer, zorunlu alanları doldurur ve kaydeder. */
async function fillAndSave(customer: { title: string }, search: string) {
  const form = await screen.findByRole('form', { name: 'Yeni teklif' });
  await within(form).findByRole('option', { name: SELIM.name });
  vi.useFakeTimers({ toFake: ['Date', 'setTimeout', 'clearTimeout'] });
  vi.setSystemTime(NOW);
  fireEvent.change(within(form).getByLabelText('Müşteri (zorunlu)'), {
    target: { value: search },
  });
  act(() => {
    vi.advanceTimersByTime(PICKER_DEBOUNCE_MS);
  });
  vi.useRealTimers();
  freezeClock();
  const user = userEvent.setup();
  await user.click(await screen.findByRole('option', { name: customer.title }));
  await user.type(within(form).getByLabelText('Konu (zorunlu)'), 'Toplantı salonu ses sistemi');
  await user.type(within(form).getByLabelText('Tutar (₺, KDV hariç) (zorunlu)'), '86.500');
  await user.click(within(form).getByRole('button', { name: 'Kaydet' }));
}

function listRequests(spy: ReturnType<typeof mockFetch>) {
  return spy.mock.calls
    .map(([request]) => new URL(request.url))
    .filter((url) => url.pathname === '/api/quotes');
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

describe('QuotesPage', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('teklifler geldiğinde iken başlığı, sayıyı, sekmeleri, tabloyu ve sayfalamayı gösterir', async () => {
    mockFetch(quoteApi('sales', () => json(200, firstPage())));
    renderAt(LIST_PATH);

    const table = await screen.findByRole('table', { name: 'Teklifler' });
    expect(screen.getByText('Teklif Hattı', { selector: '.sk-kpi-eyebrow' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 2, name: 'Teklifler' })).toBeInTheDocument();
    expect(screen.getByText('51 teklif · Tüm tutarlar KDV hariç')).toBeInTheDocument();
    expect(await screen.findByRole('button', { name: 'Yeni teklif' })).toBeEnabled();
    expect(screen.getByRole('tab', { name: 'Teklifler' })).toHaveAttribute('aria-selected', 'true');
    const search = screen.getByRole('searchbox', { name: 'Teklif ara' });
    expect(search).toHaveAttribute('placeholder', 'Teklif no, müşteri ya da konu ara');
    expect(search).toHaveAttribute('maxlength', '200');

    expect(
      within(table)
        .getAllByRole('columnheader')
        .map((th) => th.textContent),
    ).toEqual(['No', 'Müşteri', 'Konu', 'Tutar', 'Durum', 'Yaş', 'Sorumlu', 'Teklif tarihi']);
    const rows = within(table).getAllByRole('row').slice(1);
    expect(rows).toHaveLength(50);
    const cells = within(rows[0] as HTMLElement).getAllByRole('cell');
    expect(cells.map((cell) => cell.textContent)).toEqual([
      'TKF-2026-041R0',
      'Dorukkaya İnşaat A.Ş.',
      'Şantiye aydınlatma projesi',
      '₺1.250.001',
      'TASLAK',
      '—',
      'Gizem Yalın',
      '06.12.2026',
    ]);
    expect(within(cells[0] as HTMLElement).getByText('TKF-2026-041')).toHaveClass('sk-cell-title');
    expect(within(cells[0] as HTMLElement).getByText('R0')).toHaveClass('sk-cell-id');
    expect(within(cells[3] as HTMLElement).getByText('₺1.250.001')).toHaveClass('sk-amount');
    // TASLAK = nötr rozet (design-system Badge eşlemesi).
    expect(within(cells[4] as HTMLElement).getByText('TASLAK')).toHaveAttribute(
      'class',
      'sk-badge',
    );
    expect(rows[0]).toHaveAttribute('tabindex', '0');

    expect(screen.getByText('1–50 / 51 teklif')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Önceki' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Sonraki' })).toBeEnabled();
    expect(screen.queryByText('Teklifleri yalnız görüntüleyebilirsiniz.')).not.toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('tutarlar geldiğinde iken sunucunun kuruşsuz tutarını tr-TR bin ayracıyla ve ₺ ile gösterir', async () => {
    mockFetch(quoteApi('owner', () => json(200, quotePage([QUOTE_041, QUOTE_040, QUOTE_038]))));
    renderAt(LIST_PATH);

    const table = await screen.findByRole('table', { name: 'Teklifler' });
    const amounts = [...table.querySelectorAll('.sk-amount')].map((el) => el.textContent);
    // ,50 yukarı (sunucu: 1250001), ,49 aşağı (sunucu: 1250000); 13 hane hassasiyet kaybı olmadan.
    expect(amounts).toEqual(['₺1.250.001', '₺1.250.000', '₺1.000.000.000.000']);
  });

  it('KAZANILDI teklif geldiğinde iken satırda "KAZANILDI → İŞ-001" başarı rozeti ve Yaş "—" gösterir', async () => {
    mockFetch(quoteApi('viewer', () => json(200, quotePage([QUOTE_041_WON, QUOTE_040_REVISED]))));
    renderAt(LIST_PATH);

    const table = await screen.findByRole('table', { name: 'Teklifler' });
    const rows = within(table).getAllByRole('row').slice(1);
    const cells = within(rows[0] as HTMLElement).getAllByRole('cell');
    expect(cells.map((cell) => cell.textContent)).toEqual([
      'TKF-2026-041R0',
      'Dorukkaya İnşaat A.Ş.',
      'Şantiye aydınlatma projesi',
      '₺1.250.001',
      'KAZANILDI → İŞ-001',
      '—',
      'Gizem Yalın',
      '06.12.2026',
    ]);
    // Rozet tek öğe, renk Badge README'den (KAZANILDI → sk-badge-success); metin iş numarasını taşır.
    expect(within(cells[4] as HTMLElement).getByText('KAZANILDI → İŞ-001')).toHaveAttribute(
      'class',
      'sk-badge sk-badge-success',
    );
    // Açık teklifin yaşı etkilenmez.
    const openCells = within(rows[1] as HTMLElement).getAllByRole('cell');
    expect(openCells[5]).toHaveTextContent(/^7 g$/);
  });

  it('REVİZYONDA teklif geldiğinde iken satırda geçerli sürümü, geçerli tutarı, uyarı rozetini ve "R2 taslak: ₺120.000" gösterir', async () => {
    mockFetch(quoteApi('sales', () => json(200, quotePage([QUOTE_041, QUOTE_040_REVISED]))));
    renderAt(LIST_PATH);

    const table = await screen.findByRole('table', { name: 'Teklifler' });
    const rows = within(table).getAllByRole('row').slice(1);
    const cells = within(rows[1] as HTMLElement).getAllByRole('cell');
    expect(cells.map((cell) => cell.textContent)).toEqual([
      'TKF-2026-040R1',
      'Çınar Mimarlık',
      'Ofis elektrik tesisatı yenileme',
      '₺100.000R2 taslak: ₺120.000',
      'REVİZYONDA',
      '7 g',
      'Selim Boreas',
      '29.11.2026',
    ]);
    // Geçerli sürüm No altında; taslak tutarı ayrı satırda, geçerli tutarın yerini almaz (AC-7).
    expect(within(cells[0] as HTMLElement).getByText('R1')).toHaveClass('sk-cell-id');
    expect(within(cells[3] as HTMLElement).getByText('₺100.000')).toHaveClass('sk-amount');
    expect(within(cells[3] as HTMLElement).getByText('R2 taslak: ₺120.000')).toHaveClass(
      'sk-cell-id',
    );
    expect(within(cells[4] as HTMLElement).getByText('REVİZYONDA')).toHaveAttribute(
      'class',
      'sk-badge sk-badge-warning',
    );
    // TASLAK satırında taslak satırı yok; geçerli sürüm R0.
    const draftCells = within(rows[0] as HTMLElement).getAllByRole('cell');
    expect(within(draftCells[0] as HTMLElement).getByText('R0')).toHaveClass('sk-cell-id');
    expect(draftCells[3]).toHaveTextContent(/^₺1\.250\.001$/);
  });

  it('müşteri kararı olan GÖNDERİLDİ teklifte iken Durum hücresinde rozetin altında düz metin görünür; kapalı teklifte görünmez (spec 0030)', async () => {
    const sentApproved = { ...QUOTE_041, status: 'sent', customerDecision: 'approved' };
    const sentRejected = { ...QUOTE_040_REVISED, status: 'sent', customerDecision: 'rejected' };
    const lost = {
      ...QUOTE_041,
      id: 'c0000099-0000-4000-8000-000000000099',
      status: 'lost',
      customerDecision: 'approved',
    };
    mockFetch(quoteApi('viewer', () => json(200, quotePage([sentApproved, sentRejected, lost]))));
    renderAt(LIST_PATH);

    const table = await screen.findByRole('table', { name: 'Teklifler' });
    const statusCells = within(table)
      .getAllByRole('row')
      .slice(1)
      .map((row) => within(row).getAllByRole('cell')[4] as HTMLElement);
    expect(within(statusCells[0] as HTMLElement).getByText('Müşteri onayladı')).toHaveClass(
      'sk-cell-id',
    );
    expect(within(statusCells[1] as HTMLElement).getByText('Müşteri reddetti')).toHaveClass(
      'sk-cell-id',
    );
    expect(statusCells[2]).not.toHaveTextContent('Müşteri');
    // Rozet değil: düz metin (Badge eşleme tablosunda karşılığı yok).
    expect(within(table).queryByText('Müşteri onayladı')).not.toHaveClass('sk-badge');
  });

  it('Sonraki tıklandığında iken ikinci sayfayı sunucudan ister ve 51. teklifi gösterir', async () => {
    const spy = mockFetch(
      quoteApi('owner', (request) =>
        new URL(request.url).searchParams.get('page') === '2'
          ? json(200, secondPage())
          : json(200, firstPage()),
      ),
    );
    renderAt(LIST_PATH);

    const user = userEvent.setup();
    await user.click(await screen.findByRole('button', { name: 'Sonraki' }));

    expect(await screen.findByText('51–51 / 51 teklif')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Önceki' })).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Sonraki' })).toBeDisabled();
    expect(listRequests(spy).map((url) => url.searchParams.get('page'))).toEqual(['1', '2']);
  });

  it('satır tıklandığında ya da Enter ile iken teklifin adresine gider', async () => {
    mockFetch(quoteApi('viewer', () => json(200, quotePage([QUOTE_041, QUOTE_040]))));
    renderAt(LIST_PATH);

    const user = userEvent.setup();
    await user.click(await screen.findByText('Şantiye aydınlatma projesi'));
    expect(window.location.pathname).toBe(`${LIST_PATH}/${QUOTE_041.id}`);
    const selected = screen.getByText('TKF-2026-041').closest('tr');
    expect(selected).toHaveClass('is-selected');
    expect(selected).toHaveAttribute('aria-current', 'true');

    const row = screen.getByText('TKF-2026-040').closest('tr') as HTMLElement;
    row.focus();
    await user.keyboard('{Enter}');
    expect(window.location.pathname).toBe(`${LIST_PATH}/${QUOTE_040.id}`);
  });

  it('kurumda teklif yokken iken Sahip/Satış\'a "Henüz teklif yok" ve "Yeni teklif" gösterir', async () => {
    mockFetch(quoteApi('owner', () => json(200, quotePage([]))));
    renderAt(LIST_PATH);

    const heading = await screen.findByRole('heading', { name: 'Henüz teklif yok' });
    const state = heading.parentElement as HTMLElement;
    expect(state).toHaveTextContent('İlk teklifinizi bir müşteri kartına bağlayarak oluşturun.');
    expect(screen.getByText('0 teklif · Tüm tutarlar KDV hariç')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();

    const user = userEvent.setup();
    await user.click(await within(state).findByRole('button', { name: 'Yeni teklif' }));
    expect(window.location.pathname).toBe(`${LIST_PATH}/yeni`);
  });

  it('kurumda teklif yokken panel açıldığında iken boş durumda ikinci "Yeni teklif" düğmesi gösterilmez', async () => {
    mockFetch(quoteApi('owner', () => json(200, quotePage([]))));
    renderAt(`${LIST_PATH}/yeni`);

    const heading = await screen.findByRole('heading', { name: 'Henüz teklif yok' });
    const state = heading.parentElement as HTMLElement;
    expect(state).toHaveTextContent('İlk teklifinizi bir müşteri kartına bağlayarak oluşturun.');
    // Mockup #teklif-musteri-yok: panel açıkken boş durum yalnız metindir (VERIFY round 1 F-2).
    expect(within(state).queryByRole('button', { name: 'Yeni teklif' })).not.toBeInTheDocument();
  });

  // Spec 0022 Req 1: "Excel'den aktar" yalnız Sahip ve Satış'ta; aktarım paneli sağda açılır, kapat kapatır.
  it.each(['owner', 'sales'] as const)(
    '%s rolünde iken "Excel\'den aktar" teklif aktarım panelini açar',
    async (role) => {
      mockFetch(quoteApi(role, () => json(200, quotePage([QUOTE_041, QUOTE_040]))));
      renderAt(LIST_PATH);

      const user = userEvent.setup();
      await user.click(await screen.findByRole('button', { name: "Excel'den aktar" }));
      const panel = screen.getByRole('region', { name: "Excel'den teklif aktar" });
      expect(within(panel).getByRole('button', { name: 'Şablonu indir' })).toBeInTheDocument();

      await user.click(within(panel).getByRole('button', { name: 'Paneli kapat' }));
      expect(
        screen.queryByRole('region', { name: "Excel'den teklif aktar" }),
      ).not.toBeInTheDocument();
    },
  );

  it.each(['finance', 'viewer'] as const)(
    'kurumda teklif yokken iken %s rolüne yalnız metin gösterir, düğme yok',
    async (role) => {
      mockFetch(quoteApi(role, () => json(200, quotePage([]))));
      renderAt(LIST_PATH);

      expect(await screen.findByText('Teklifleri yalnız görüntüleyebilirsiniz.')).toBeVisible();
      const heading = screen.getByRole('heading', { name: 'Henüz teklif yok' });
      expect(heading.parentElement).toHaveTextContent(
        'İlk teklifinizi bir müşteri kartına bağlayarak oluşturun.',
      );
      // Üst şeridin düğmeleri (tema, çıkış) rol yetkisinden bağımsızdır; sayfanın kendi düğmeleri olmamalı.
      expect(
        screen.queryAllByRole('button').filter((b) => b.closest('.sk-topbar') === null),
      ).toHaveLength(0);
    },
  );

  it('aramada sonuç yokken iken "“poyraz” ile eşleşen teklif yok" ve "Aramayı temizle" gösterir', async () => {
    const spy = mockFetch(
      quoteApi('sales', (request) =>
        new URL(request.url).searchParams.get('search') === 'poyraz'
          ? json(200, quotePage([]))
          : json(200, firstPage()),
      ),
    );
    renderAt(LIST_PATH);
    await screen.findByRole('table', { name: 'Teklifler' });

    const callsBefore = spy.mock.calls.length;
    const callsBeforeDebounce = typeSearch(
      screen.getByRole('searchbox', { name: 'Teklif ara' }),
      'poyraz',
    );
    // Bekleme süresi dolmadan sunucuya istek gitmez.
    expect(callsBeforeDebounce).toBe(callsBefore);

    const heading = await screen.findByRole('heading', {
      name: '“poyraz” ile eşleşen teklif yok',
    });
    expect(heading.parentElement).toHaveTextContent(
      'Yazımı kontrol edin ya da aramayı temizleyip tüm listeye dönün.',
    );
    expect(screen.getByText('51 teklif · Tüm tutarlar KDV hariç')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
    expect(listRequests(spy).at(-1)?.searchParams.get('search')).toBe('poyraz');
    expect(listRequests(spy).at(-1)?.searchParams.get('page')).toBe('1');

    const user = userEvent.setup();
    await user.click(screen.getByRole('button', { name: 'Aramayı temizle' }));
    expect(await screen.findByRole('table', { name: 'Teklifler' })).toBeInTheDocument();
    expect(screen.getByRole('searchbox', { name: 'Teklif ara' })).toHaveValue('');
    expect(listRequests(spy).at(-1)?.searchParams.has('search')).toBe(false);
  });

  it('müşteriye süzülmüşken iken süzgeç etiketini ve yalnız o müşterinin tekliflerini gösterir; × süzgeci kaldırır', async () => {
    const cinarQuotes = [QUOTE_040, { ...QUOTE_040, id: QUOTE_038.id, number: 'TKF-2026-035' }];
    const spy = mockFetch(
      quoteApi('sales', (request) =>
        new URL(request.url).searchParams.get('customerId') === CINAR.id
          ? json(200, quotePage(cinarQuotes))
          : json(200, firstPage()),
      ),
    );
    renderAt(CINAR_PATH);

    const table = await screen.findByRole('table', { name: 'Teklifler' });
    expect(within(table).getAllByRole('row').slice(1)).toHaveLength(2);
    expect(screen.getByText('2 teklif · Tüm tutarlar KDV hariç')).toBeInTheDocument();
    expect(screen.getByText('1–2 / 2 teklif')).toBeInTheDocument();
    const remove = screen.getByRole('button', { name: 'Müşteri süzgecini kaldır' });
    const chip = remove.parentElement as HTMLElement;
    await waitFor(() => {
      expect(chip).toHaveTextContent('Müşteri: Çınar Mimarlık');
    });
    expect(listRequests(spy).at(-1)?.searchParams.get('customerId')).toBe(CINAR.id);
    expect(screen.getByRole('tab', { name: 'Teklifler' })).toHaveAttribute('aria-selected', 'true');

    const user = userEvent.setup();
    await user.click(remove);
    expect(window.location.pathname).toBe(LIST_PATH);
    expect(await screen.findByText('51 teklif · Tüm tutarlar KDV hariç')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Müşteri süzgecini kaldır' })).toBeNull();
    expect(listRequests(spy).at(-1)?.searchParams.has('customerId')).toBe(false);
  });

  it('süzülmüş listede satır açıldığında iken süzgeç etiketi ve yalnız o müşterinin satırları kalır; panel kapanınca süzülmüş liste döner', async () => {
    const cinarQuotes = [QUOTE_040, { ...QUOTE_040, id: QUOTE_038.id, number: 'TKF-2026-035' }];
    const spy = mockFetch(
      quoteApi('sales', (request) =>
        new URL(request.url).searchParams.get('customerId') === CINAR.id
          ? json(200, quotePage(cinarQuotes))
          : json(200, firstPage()),
      ),
    );
    renderAt(CINAR_PATH);

    const user = userEvent.setup();
    await user.click(await screen.findByText('TKF-2026-040'));
    expect(window.location.pathname).toBe(`${CINAR_PATH}/${QUOTE_040.id}`);
    const panel = await screen.findByRole('form', { name: QUOTE_040.subject });
    const table = screen.getByRole('table', { name: 'Teklifler' });
    expect(within(table).getAllByRole('row').slice(1)).toHaveLength(2);
    expect(screen.getByText('TKF-2026-040').closest('tr')).toHaveClass('is-selected');
    expect(
      screen.getByRole('button', { name: 'Müşteri süzgecini kaldır' }).parentElement,
    ).toHaveTextContent('Müşteri: Çınar Mimarlık');

    await user.click(within(panel).getByRole('button', { name: 'Vazgeç' }));
    expect(window.location.pathname).toBe(CINAR_PATH);
    expect(screen.queryByRole('form')).not.toBeInTheDocument();
    expect(
      within(screen.getByRole('table', { name: 'Teklifler' }))
        .getAllByRole('row')
        .slice(1),
    ).toHaveLength(2);
    expect(screen.getByRole('button', { name: 'Müşteri süzgecini kaldır' })).toBeInTheDocument();
    expect(listRequests(spy).every((url) => url.searchParams.get('customerId') === CINAR.id)).toBe(
      true,
    );
  });

  it('süzülmüş listede "Yeni teklif" açıldığında iken süzgeç etiketi ve yalnız o müşterinin satırları kalır; panel kapanınca süzülmüş liste döner', async () => {
    const cinarQuotes = [QUOTE_040, { ...QUOTE_040, id: QUOTE_038.id, number: 'TKF-2026-035' }];
    const spy = mockFetch(
      quoteApi('owner', (request) =>
        new URL(request.url).searchParams.get('customerId') === CINAR.id
          ? json(200, quotePage(cinarQuotes))
          : json(200, firstPage()),
      ),
    );
    renderAt(CINAR_PATH);

    const user = userEvent.setup();
    await screen.findByRole('table', { name: 'Teklifler' });
    await user.click(await screen.findByRole('button', { name: 'Yeni teklif' }));
    expect(window.location.pathname).toBe(`${CINAR_PATH}/yeni`);
    const panel = await screen.findByRole('form', { name: 'Yeni teklif' });
    const table = screen.getByRole('table', { name: 'Teklifler' });
    expect(within(table).getAllByRole('row').slice(1)).toHaveLength(2);
    expect(
      screen.getByRole('button', { name: 'Müşteri süzgecini kaldır' }).parentElement,
    ).toHaveTextContent('Müşteri: Çınar Mimarlık');

    await user.click(within(panel).getByRole('button', { name: 'Vazgeç' }));
    expect(window.location.pathname).toBe(CINAR_PATH);
    expect(screen.queryByRole('form')).not.toBeInTheDocument();
    expect(
      within(screen.getByRole('table', { name: 'Teklifler' }))
        .getAllByRole('row')
        .slice(1),
    ).toHaveLength(2);
    expect(screen.getByRole('button', { name: 'Müşteri süzgecini kaldır' })).toBeInTheDocument();
    expect(listRequests(spy).every((url) => url.searchParams.get('customerId') === CINAR.id)).toBe(
      true,
    );
  });

  it('süzülmüş listede yeni teklif o müşteriye kaydedildiğinde iken süzülmüş teklif adresine geçer; süzgeç etiketi kalır', async () => {
    const created = createdFor(CINAR);
    mockFetch(saveApi(created));
    renderAt(`${CINAR_PATH}/yeni`);

    await fillAndSave(CINAR, 'çınar');

    expect(await screen.findByRole('form', { name: created.subject })).toBeInTheDocument();
    expect(window.location.pathname).toBe(`${CINAR_PATH}/${created.id}`);
    expect(
      screen.getByRole('button', { name: 'Müşteri süzgecini kaldır' }).parentElement,
    ).toHaveTextContent('Müşteri: Çınar Mimarlık');
  });

  it('süzülmüş listede yeni teklif başka müşteriye kaydedildiğinde iken süzgeçsiz teklif adresine geçer; süzgeç etiketi kalkar', async () => {
    const created = createdFor(DORUKKAYA);
    mockFetch(saveApi(created));
    renderAt(`${CINAR_PATH}/yeni`);

    await fillAndSave(DORUKKAYA, 'dor');

    expect(await screen.findByRole('form', { name: created.subject })).toBeInTheDocument();
    expect(window.location.pathname).toBe(`${LIST_PATH}/${created.id}`);
    await waitFor(() => {
      expect(screen.queryByRole('button', { name: 'Müşteri süzgecini kaldır' })).toBeNull();
    });
  });

  it('süzülmüş listede olmayan teklif açıldığında iken varlığı söylenmeden süzülmüş listeye döner', async () => {
    const cinarQuotes = [QUOTE_040, { ...QUOTE_040, id: QUOTE_038.id, number: 'TKF-2026-035' }];
    mockFetch(
      quoteApi('sales', (request) =>
        new URL(request.url).searchParams.get('customerId') === CINAR.id
          ? json(200, quotePage(cinarQuotes))
          : json(200, firstPage()),
      ),
    );
    renderAt(`${CINAR_PATH}/c0000099-0000-4000-8000-000000000099`);

    await waitFor(() => {
      expect(window.location.pathname).toBe(CINAR_PATH);
    });
    expect(screen.queryByRole('form')).not.toBeInTheDocument();
    expect(
      within(await screen.findByRole('table', { name: 'Teklifler' }))
        .getAllByRole('row')
        .slice(1),
    ).toHaveLength(2);
    expect(screen.getByRole('button', { name: 'Müşteri süzgecini kaldır' })).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(screen.queryByText(/bulunamadı/i)).not.toBeInTheDocument();
  });

  it('süzülen müşterinin teklifi yokken iken "Bu müşterinin henüz teklifi yok" gösterir', async () => {
    mockFetch(quoteApi('viewer', () => json(200, quotePage([]))));
    renderAt(CINAR_PATH);

    expect(
      await screen.findByRole('heading', { name: 'Bu müşterinin henüz teklifi yok' }),
    ).toBeInTheDocument();
    expect(screen.queryByText('Henüz teklif yok')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Müşteri süzgecini kaldır' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Yeni teklif' })).not.toBeInTheDocument();
  });

  it.each(['owner', 'sales'] as const)(
    '%s rolünde süzülen müşterinin teklifi yokken iken boş durumda "Yeni teklif" görünür ve o müşteriyle yeni teklif adresine gider',
    async (role) => {
      mockFetch(quoteApi(role, () => json(200, quotePage([]))));
      renderAt(CINAR_PATH);

      const heading = await screen.findByRole('heading', {
        name: 'Bu müşterinin henüz teklifi yok',
      });
      const state = heading.closest('.sk-state') as HTMLElement;
      const user = userEvent.setup();
      await user.click(await within(state).findByRole('button', { name: 'Yeni teklif' }));
      expect(window.location.pathname).toBe(`${CINAR_PATH}/yeni`);
    },
  );

  it.each(['owner', 'sales'] as const)(
    '%s rolünde süzülen müşterinin teklifi yokken yeni teklif paneli açıldığında iken boş durumda ikinci "Yeni teklif" düğmesi gösterilmez',
    async (role) => {
      mockFetch(quoteApi(role, () => json(200, quotePage([]))));
      renderAt(`${CINAR_PATH}/yeni`);

      const heading = await screen.findByRole('heading', {
        name: 'Bu müşterinin henüz teklifi yok',
      });
      // Rol yüklendi: başlıktaki "Yeni teklif" yazabilen rolde görünür (olumsuz iddia boş geçmesin).
      expect(await screen.findByRole('button', { name: 'Yeni teklif' })).toBeInTheDocument();
      const state = heading.closest('.sk-state') as HTMLElement;
      expect(within(state).queryByRole('button', { name: 'Yeni teklif' })).not.toBeInTheDocument();
    },
  );

  it('süzgeçteki müşteri bulunamadığında iken varlığı söylenmeden süzgeçsiz listeye döner', async () => {
    mockFetch(
      withOrganization('owner', (request) =>
        new URL(request.url).pathname === '/api/quotes'
          ? json(200, quotePage([]))
          : problem(404, 'Bulunamadı'),
      ),
    );
    renderAt(CINAR_PATH);

    await waitFor(() => {
      expect(window.location.pathname).toBe(LIST_PATH);
    });
    expect(await screen.findByRole('heading', { name: 'Henüz teklif yok' })).toBeInTheDocument();
    expect(screen.queryByText(/bulunamadı/i)).not.toBeInTheDocument();
  });

  it('liste yüklenirken iken iskelet satırları aria-busy ile gösterir', async () => {
    const pending = deferred();
    mockFetch(quoteApi('owner', () => pending.promise));
    renderAt(LIST_PATH);

    const busy = screen.getByLabelText('Teklifler yükleniyor');
    expect(busy).toHaveAttribute('aria-busy', 'true');
    const rows = within(busy).getAllByTestId('quote-skeleton-row');
    expect(rows).toHaveLength(6);
    expect(within(rows[0] as HTMLElement).getAllByRole('cell')).toHaveLength(8);
    expect(screen.getByRole('searchbox', { name: 'Teklif ara' })).toBeInTheDocument();
    expect(screen.queryByText(/teklif · Tüm tutarlar/)).not.toBeInTheDocument();
    // KDV notu sayı gelmeden de görünür (mockup #teklifler-yukleniyor; VERIFY round 1 F-1).
    expect(screen.getByText('Tüm tutarlar KDV hariç')).toBeInTheDocument();
    expect(screen.queryByText('Henüz teklif yok')).not.toBeInTheDocument();

    pending.resolve(json(200, firstPage()));
    expect(await screen.findByRole('table', { name: 'Teklifler' })).toBeInTheDocument();
    expect(screen.queryByLabelText('Teklifler yükleniyor')).not.toBeInTheDocument();
  });

  it('sunucu hata verdiğinde iken "Teklifler yüklenemedi" gösterir, "Yeniden dene" yeniden yükler', async () => {
    let calls = 0;
    mockFetch(
      quoteApi('owner', () => {
        calls += 1;
        return calls === 1 ? problem(500, 'Sunucu hatası') : json(200, firstPage());
      }),
    );
    renderAt(LIST_PATH);

    const alert = await screen.findByRole('alert');
    expect(
      within(alert).getByRole('heading', { name: 'Teklifler yüklenemedi' }),
    ).toBeInTheDocument();
    expect(alert).toHaveTextContent('Sunucuya ulaşılamadı. Verileriniz güvende.');
    expect(alert).not.toHaveTextContent('500');
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
    // KDV notu hata durumunda da görünür (mockup #teklifler-hata; VERIFY round 1 F-1).
    expect(screen.getByText('Tüm tutarlar KDV hariç')).toBeInTheDocument();

    const user = userEvent.setup();
    await user.click(within(alert).getByRole('button', { name: 'Yeniden dene' }));
    expect(await screen.findByRole('table', { name: 'Teklifler' })).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(calls).toBe(2);
  });

  it.each(['finance', 'viewer'] as const)(
    '%s rolünde iken liste salt okunurdur: "Yeni teklif" yok, bilgi notu var',
    async (role) => {
      mockFetch(quoteApi(role, () => json(200, firstPage())));
      renderAt(LIST_PATH);

      expect(await screen.findByText('Teklifleri yalnız görüntüleyebilirsiniz.')).toBeVisible();
      expect(screen.getByRole('table', { name: 'Teklifler' })).toBeInTheDocument();
      expect(screen.getByText('51 teklif · Tüm tutarlar KDV hariç')).toBeInTheDocument();
      expect(screen.queryByRole('button', { name: 'Yeni teklif' })).not.toBeInTheDocument();
      expect(screen.getByRole('searchbox', { name: 'Teklif ara' })).toBeEnabled();
    },
  );

  // Mockup 0007/0008 #teklif-salt-okunur-rol: arama → not → durum süzgeci (B-21).
  it.each(['finance', 'viewer'] as const)(
    '%s rolünde iken bilgi notu aramanın altında, durum süzgecinin üstündedir',
    async (role) => {
      mockFetch(quoteApi(role, () => json(200, firstPage())));
      renderAt(LIST_PATH);

      const note = await screen.findByText('Teklifleri yalnız görüntüleyebilirsiniz.');
      const search = screen.getByRole('searchbox', { name: 'Teklif ara' });
      const filter = screen.getByRole('group', { name: 'Durum süzgeci' });
      expect(search.compareDocumentPosition(note) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
      expect(note.compareDocumentPosition(filter) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    },
  );
});
