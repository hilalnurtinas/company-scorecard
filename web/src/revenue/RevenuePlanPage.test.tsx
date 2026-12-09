// Spec 0012 — İş ve Gelir Planı ekranı (Req 1–4; AC-7, AC-8 arayüz kısmı; mockup 0012
// #gelir-plani-*). Satır durumu, gün sayısı ve kart toplamları sahte sunucudan gelir; önyüz yalnız
// biçimlendirir.
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { withOrganization } from '../test/customers';
import { deferred, json, mockFetch, problem, type Handler } from '../test/fetch';
import { freezeClock, renderAt, signIn } from '../test/render';
import {
  DETAIL_001,
  LINE_001,
  LINE_003,
  LINE_004,
  linePage,
  SUMMARY,
  SUMMARY_EMPTY,
} from '../test/revenue';

const PATH = '/is-ve-gelir-plani';

interface Recorded {
  path: string;
  search: URLSearchParams;
}

/** Gelir planı API sahtesi: liste ve özet yanıtı değiştirilebilir; istekler kaydedilir. */
function revenueApi(options: { list?: Handler; summary?: Handler } = {}) {
  const requests: Recorded[] = [];
  const handler: Handler = (request) => {
    const url = new URL(request.url);
    requests.push({ path: url.pathname, search: url.searchParams });
    if (url.pathname === '/api/revenue-lines/summary') {
      return options.summary !== undefined ? options.summary(request) : json(200, SUMMARY);
    }
    if (url.pathname === '/api/revenue-lines') {
      return options.list !== undefined
        ? options.list(request)
        : json(200, linePage([LINE_001, LINE_004]));
    }
    if (url.pathname === `/api/revenue-lines/${LINE_001.id}`) return json(200, DETAIL_001);
    return problem(404, 'Bulunamadı');
  };
  return { handler: withOrganization('finance', handler), requests };
}

function listQueries(requests: Recorded[]) {
  return requests
    .filter((r) => r.path === '/api/revenue-lines')
    .map((r) => Object.fromEntries(r.search.entries()));
}

/** Tablo satırları (başlık hariç) hücre metinleriyle. */
function rows(table: HTMLElement) {
  return within(table)
    .getAllByRole('row')
    .slice(1)
    .map((row) => [...row.querySelectorAll('th, td')].map((cell) => cell.textContent));
}

describe('RevenuePlanPage', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('yüklenirken iken başlık, kart ve tablo iskeleti "Gelir planı yükleniyor" olarak meşgul gösterilir', async () => {
    const list = deferred();
    mockFetch(revenueApi({ list: () => list.promise }).handler);
    renderAt(PATH);

    expect(screen.getByRole('heading', { level: 2, name: 'Gelir planı' })).toBeInTheDocument();
    const busy = screen.getByLabelText('Gelir planı yükleniyor');
    expect(busy).toHaveAttribute('aria-busy', 'true');
    expect(screen.getAllByTestId('revenue-skeleton-row')).toHaveLength(6);
    expect(screen.getByText('Tüm tutarlar KDV hariç')).toBeInTheDocument();

    list.resolve(json(200, linePage([LINE_001])));
    expect(await screen.findByRole('table', { name: 'Gelir planı satırları' })).toBeInTheDocument();
    expect(screen.queryByLabelText('Gelir planı yükleniyor')).not.toBeInTheDocument();
  });

  it('liste yüklenemediğinde iken hata durumu gösterilir; "Yeniden dene" listeyi yeniden ister', async () => {
    let fail = true;
    const fake = revenueApi({
      list: () => (fail ? problem(500, 'Hata') : json(200, linePage([LINE_001]))),
    });
    mockFetch(fake.handler);
    renderAt(PATH);

    const alert = await screen.findByRole('alert');
    expect(within(alert).getByRole('heading', { name: 'Gelir planı yüklenemedi' })).toBeVisible();
    expect(alert).toHaveTextContent('Sunucuya ulaşılamadı. Verileriniz güvende.');
    expect(screen.queryByText('Bu ay tahsil edilen')).not.toBeInTheDocument();

    fail = false;
    await userEvent.setup().click(within(alert).getByRole('button', { name: 'Yeniden dene' }));

    expect(await screen.findByRole('table', { name: 'Gelir planı satırları' })).toBeInTheDocument();
    expect(listQueries(fake.requests)).toHaveLength(2);
  });

  it('özet yüklenemediğinde iken de hata durumu gösterilir', async () => {
    mockFetch(revenueApi({ summary: () => problem(500, 'Hata') }).handler);
    renderAt(PATH);

    expect(await screen.findByRole('heading', { name: 'Gelir planı yüklenemedi' })).toBeVisible();
  });

  it("kurumda hiç satır yokken iken boş durum ve Teklif Hattı'na bağlantı gösterilir", async () => {
    mockFetch(
      revenueApi({
        list: () => json(200, linePage([], { organizationTotal: 0 })),
        summary: () => json(200, SUMMARY_EMPTY),
      }).handler,
    );
    renderAt(PATH);

    const empty = await screen.findByRole('status');
    expect(within(empty).getByRole('heading', { name: 'Henüz gelir planı yok' })).toBeVisible();
    expect(empty).toHaveTextContent('Kazanılan teklifler burada gelir planı satırlarıyla görünür.');
    expect(screen.getByText('0 satır · Tüm tutarlar KDV hariç')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();

    await userEvent.setup().click(within(empty).getByRole('link', { name: "Teklif Hattı'na git" }));
    expect(window.location.pathname).toBe('/teklif-hatti/teklifler');
  });

  it('satırlar geldiğinde iken başlık kurumun tüm satırlarını sayar; tablo iş no, müşteri, dönem, kuruşsuz tutar, rozet ve tahsilat tarihini gösterir', async () => {
    mockFetch(
      revenueApi({ list: () => json(200, linePage([LINE_001, LINE_004, LINE_003])) }).handler,
    );
    renderAt(PATH);

    const table = await screen.findByRole('table', { name: 'Gelir planı satırları' });
    expect(screen.getByText('13 satır · Tüm tutarlar KDV hariç')).toBeInTheDocument();
    expect(
      within(table)
        .getAllByRole('columnheader')
        .map((th) => th.textContent),
    ).toEqual(['İş', 'Dönem', 'Tutar', 'Durum', 'Tahsilat tarihi']);
    expect(rows(table)).toEqual([
      ['İŞ-001Dorukkaya İnşaat A.Ş.', 'Kasım 2026', '₺416.667', 'GECİKTİ · 6 g', '—'],
      ['İŞ-004Kuzeyrüzgarı Enerji A.Ş.', 'Aralık 2026', '₺612.000', 'BEKLİYOR', '—'],
      ['İŞ-003Mavitaş Gıda A.Ş.', 'Ekim 2026', '₺95.000', 'TAHSİL EDİLDİ', '02.12.2026'],
    ]);
    // Rozet renkleri Badge README eşleme tablosundan.
    expect(within(table).getByText('GECİKTİ · 6 g')).toHaveClass('sk-badge-danger');
    expect(within(table).getByText('BEKLİYOR')).toHaveClass('sk-badge-info');
    expect(within(table).getByText('TAHSİL EDİLDİ')).toHaveClass('sk-badge-success');
  });

  it('satıra Tab ile gelinip Enter basıldığında iken satırın paneli açılır ve satır seçili görünür', async () => {
    mockFetch(revenueApi().handler);
    renderAt(PATH);
    const table = await screen.findByRole('table', { name: 'Gelir planı satırları' });
    const user = userEvent.setup();

    const first = within(table).getAllByRole('row')[1] as HTMLElement;
    first.focus();
    expect(first).toHaveFocus();
    await user.keyboard('{Enter}');

    expect(window.location.pathname).toBe(`${PATH}/${LINE_001.id}`);
    await waitFor(() => {
      expect(within(table).getAllByRole('row')[1]).toHaveAttribute('aria-current', 'true');
    });
  });
});
