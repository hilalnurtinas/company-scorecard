// Spec 0012 — İş ve Gelir Planı ekranı (Req 1–4; AC-7, AC-8 arayüz kısmı; mockup 0012
// #gelir-plani-*). Satır durumu, gün sayısı ve kart toplamları sahte sunucudan gelir; önyüz yalnız
// biçimlendirir.
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { customerPage, withOrganization } from '../test/customers';
import { deferred, json, mockFetch, problem, type Handler } from '../test/fetch';
import { freezeClock, renderAt, signIn } from '../test/render';
import {
  CREATED_DIRECT_JOB,
  DETAIL_001,
  DETAIL_009_DIRECT,
  DIRECT_PREVIEW_ONE_TIME,
  DIRECT_SUBJECT,
  JOB_001_CANCELLED_DETAIL,
  JOB_001_DETAIL,
  JOB_001_ID,
  JOB_006_CANCEL_REASON,
  KARTAL,
  LINE_001,
  LINE_003,
  LINE_004,
  LINE_006_CANCELLED,
  linePage,
  SUMMARY,
  SUMMARY_EMPTY,
} from '../test/revenue';
import { App } from '../App';
import { revenueJobPath, revenueLinePath } from '../router';

const PATH = '/is-ve-gelir-plani';

interface Recorded {
  path: string;
  search: URLSearchParams;
}

/** Gelir planı API sahtesi: liste ve özet yanıtı değiştirilebilir; istekler kaydedilir. */
function revenueApi(
  options: {
    list?: Handler;
    summary?: Handler;
    role?: 'owner' | 'sales' | 'finance' | 'viewer';
  } = {},
) {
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
    // Spec 0036: yeni iş sihirbazının müşteri araması, önizleme ve kaydı; açılan işin ilk satırı.
    if (url.pathname === `/api/revenue-lines/${DETAIL_009_DIRECT.id}`) {
      return json(200, DETAIL_009_DIRECT);
    }
    if (url.pathname === '/api/customers') return json(200, customerPage([KARTAL]));
    if (url.pathname === '/api/jobs/preview') return json(200, DIRECT_PREVIEW_ONE_TIME);
    if (url.pathname === '/api/jobs' && request.method === 'POST') {
      return json(201, CREATED_DIRECT_JOB);
    }
    return problem(404, 'Bulunamadı');
  };
  return { handler: withOrganization(options.role ?? 'finance', handler), requests };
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
    // Spec 0036 Req 1: metin doğrudan sözleşmeleri de anar.
    expect(empty).toHaveTextContent(
      'Kazanılan teklifler ve doğrudan sözleşmeler burada gelir planı satırlarıyla görünür.',
    );
    expect(screen.getByText('0 satır · Tüm tutarlar KDV hariç')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
    // Kartlar sıfırla görünür; arama ve süzgeç yok (mockup #gelir-plani-bos).
    expect(screen.getByText('Bu ay tahsil edilen').parentElement).toHaveTextContent(
      'Bu ay tahsil edilen₺0Aralık 2026 gerçekleşme',
    );
    expect(screen.queryByRole('searchbox')).not.toBeInTheDocument();
    expect(screen.queryByRole('group', { name: 'Durum süzgeci' })).not.toBeInTheDocument();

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

  it('iptal edilmiş işin satırı iken listede nötr İPTAL rozetiyle ve tahsilat tarihsiz görünür (spec 0031 Req 6, 8; mockup #gelir-plani-iptal-satir)', async () => {
    mockFetch(
      revenueApi({ list: () => json(200, linePage([LINE_003, LINE_006_CANCELLED])) }).handler,
    );
    renderAt(PATH);

    const table = await screen.findByRole('table', { name: 'Gelir planı satırları' });
    expect(rows(table)).toEqual([
      ['İŞ-003Mavitaş Gıda A.Ş.', 'Ekim 2026', '₺95.000', 'TAHSİL EDİLDİ', '02.12.2026'],
      ['İŞ-006Şimşek Elektrik Taahhüt', 'Aralık 2026', '₺105.000', 'İPTAL', '—'],
    ]);
    expect(within(table).getByText('İPTAL')).toHaveAttribute('class', 'sk-badge');
  });

  it('satıra Tab ile gelinip Enter basıldığında iken satırın paneli açılır ve satır seçili görünür', async () => {
    mockFetch(revenueApi().handler);
    renderAt(PATH);
    const table = await screen.findByRole('table', { name: 'Gelir planı satırları' });
    const user = userEvent.setup();

    // Süzgecin son düğmesinden Tab: odak tablonun ilk satırına gelir.
    screen.getByRole('button', { name: 'Tümü' }).focus();
    await user.tab();
    const first = within(table).getAllByRole('row')[1] as HTMLElement;
    expect(first).toHaveFocus();
    await user.keyboard('{Enter}');

    expect(window.location.pathname).toBe(`${PATH}/${LINE_001.id}`);
    // Panel açılınca liste yan yana düzene geçer: tablo yeniden sorgulanır.
    const split = screen.getByRole('table', { name: 'Gelir planı satırları' });
    expect(within(split).getAllByRole('row')[1]).toHaveAttribute('aria-current', 'true');
    expect(
      await screen.findByRole('heading', { level: 3, name: 'İŞ-001 · Kasım 2026' }),
    ).toHaveFocus();
  });

  it('özet geldiğinde iken üç kart sunucunun kuruşsuz tam tutarlarını ve sayılarını gösterir; Geciken kartı tehlike tonundadır', async () => {
    mockFetch(revenueApi().handler);
    renderAt(PATH);
    await screen.findByRole('table', { name: 'Gelir planı satırları' });

    const card = (label: string) => screen.getByText(label).parentElement as HTMLElement;
    expect(card('Bu ay tahsil edilen')).toHaveTextContent(
      'Bu ay tahsil edilen₺135.000Aralık 2026 gerçekleşme · 2 tahsilat',
    );
    expect(card('Geciken tahsilat')).toHaveTextContent('Geciken tahsilat₺591.6674 satır');
    expect(card('Geciken tahsilat')).toHaveClass('sk-kpi-danger');
    expect(card('Bekleyen')).toHaveTextContent('Bekleyen₺1.525.334bu ay ve ileri dönem · 5 satır');
    expect(card('Bekleyen').parentElement).toHaveAttribute('aria-live', 'polite');
  });

  it('süzgeç ve arama değiştiğinde iken kartlar yeniden istenmez ve özet isteği süzgeç ya da arama taşımaz', async () => {
    const fake = revenueApi();
    mockFetch(fake.handler);
    renderAt(PATH);
    await screen.findByRole('table', { name: 'Gelir planı satırları' });
    const user = userEvent.setup();

    await user.click(screen.getByRole('button', { name: 'GECİKTİ' }));
    fireEvent.change(screen.getByRole('searchbox', { name: 'Satır ara' }), {
      target: { value: 'doruk' },
    });
    await waitFor(() => {
      expect(listQueries(fake.requests).at(-1)).toEqual({
        page: '1',
        status: 'overdue',
        search: 'doruk',
      });
    });

    const summaries = fake.requests.filter((r) => r.path === '/api/revenue-lines/summary');
    expect(summaries).toHaveLength(1);
    expect([...(summaries[0]?.search.keys() ?? [])]).toEqual([]);
    expect(screen.getByText('Geciken tahsilat').parentElement).toHaveTextContent('₺591.667');
  });

  it('açıldığında iken süzgeç Açık seçilidir; GECİKTİ, TAHSİL EDİLDİ ve Tümü sunucuya overdue, collected ve all olarak gider', async () => {
    const fake = revenueApi();
    mockFetch(fake.handler);
    renderAt(PATH);
    await screen.findByRole('table', { name: 'Gelir planı satırları' });
    const user = userEvent.setup();

    const group = screen.getByRole('group', { name: 'Durum süzgeci' });
    expect(
      within(group)
        .getAllByRole('button')
        .map((button) => [button.textContent, button.getAttribute('aria-pressed')]),
    ).toEqual([
      ['Açık', 'true'],
      ['GECİKTİ', 'false'],
      ['TAHSİL EDİLDİ', 'false'],
      ['Tümü', 'false'],
    ]);
    expect(listQueries(fake.requests)[0]).toEqual({ page: '1', status: 'open' });

    for (const [label, value] of [
      ['GECİKTİ', 'overdue'],
      ['TAHSİL EDİLDİ', 'collected'],
      ['Tümü', 'all'],
      ['Açık', 'open'],
    ] as const) {
      await user.click(within(group).getByRole('button', { name: label }));
      expect(within(group).getByRole('button', { name: label })).toHaveAttribute(
        'aria-pressed',
        'true',
      );
      await waitFor(() => {
        expect(listQueries(fake.requests).at(-1)?.status).toBe(value);
      });
    }
  });

  it('arama yazıldığında iken son tuştan sonra sunucuda aranır ve ilk sayfaya dönülür', async () => {
    const fake = revenueApi({
      list: (request) => {
        const search = new URL(request.url).searchParams;
        return json(
          200,
          search.get('search') === 'iş-004'
            ? linePage([LINE_004])
            : linePage([LINE_001, LINE_004], { total: 120, page: Number(search.get('page')) }),
        );
      },
    });
    mockFetch(fake.handler);
    renderAt(PATH);
    await screen.findByRole('table', { name: 'Gelir planı satırları' });
    const user = userEvent.setup();
    await user.click(screen.getByRole('button', { name: 'Sonraki' }));
    await waitFor(() => {
      expect(listQueries(fake.requests).at(-1)?.page).toBe('2');
    });

    await user.type(screen.getByRole('searchbox', { name: 'Satır ara' }), 'iş-004');

    await waitFor(() => {
      expect(listQueries(fake.requests).at(-1)).toEqual({
        page: '1',
        status: 'open',
        search: 'iş-004',
      });
    });
    // Her tuşta ayrı istek gitmez.
    expect(listQueries(fake.requests).filter((q) => q.search !== undefined)).toHaveLength(1);
    const table = screen.getByRole('table', { name: 'Gelir planı satırları' });
    await waitFor(() => {
      expect(within(table).getAllByRole('row')).toHaveLength(2);
    });
    expect(screen.getByText('1 satır · sayfa 1/1')).toBeInTheDocument();
  });

  it('süzgeç ve aramayla eşleşen satır yokken iken "Bu durumda satır yok" gösterilir; "Süzgeci temizle" aramayı siler ve Tümü\'ne döner', async () => {
    const fake = revenueApi({
      list: (request) => {
        const search = new URL(request.url).searchParams;
        return json(
          200,
          search.get('status') === 'collected' ? linePage([]) : linePage([LINE_001, LINE_003]),
        );
      },
    });
    mockFetch(fake.handler);
    renderAt(PATH);
    await screen.findByRole('table', { name: 'Gelir planı satırları' });
    const user = userEvent.setup();

    await user.click(screen.getByRole('button', { name: 'TAHSİL EDİLDİ' }));

    const none = await screen.findByRole('status');
    expect(within(none).getByRole('heading', { name: 'Bu durumda satır yok' })).toBeVisible();
    expect(none).toHaveTextContent('Seçili süzgeç ve aramayla eşleşen satır bulunamadı.');
    // Başlık sayısı kurumun tüm satırlarıdır; süzgeçte sonuç yokken de.
    expect(screen.getByText('13 satır · Tüm tutarlar KDV hariç')).toBeInTheDocument();

    await user.click(within(none).getByRole('button', { name: 'Süzgeci temizle' }));

    expect(await screen.findByRole('table', { name: 'Gelir planı satırları' })).toBeVisible();
    expect(screen.getByRole('button', { name: 'Tümü' })).toHaveAttribute('aria-pressed', 'true');
    expect(listQueries(fake.requests).at(-1)).toEqual({ page: '1', status: 'all' });
  });

  it('eşleşen satır bir sayfadan fazlayken iken sayfalama eşleşen sayıyı gösterir; Sonraki ikinci sayfayı ister', async () => {
    const fake = revenueApi({
      list: (request) => {
        const page = Number(new URL(request.url).searchParams.get('page'));
        return json(
          200,
          linePage(page === 2 ? [LINE_004] : [LINE_001], { total: 51, page, pageSize: 50 }),
        );
      },
    });
    mockFetch(fake.handler);
    renderAt(PATH);
    await screen.findByRole('table', { name: 'Gelir planı satırları' });
    const user = userEvent.setup();

    expect(screen.getByText('51 satır · sayfa 1/2')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Önceki' })).toBeDisabled();

    await user.click(screen.getByRole('button', { name: 'Sonraki' }));

    expect(await screen.findByText('51 satır · sayfa 2/2')).toBeInTheDocument();
    expect(screen.getByText('İŞ-004')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Sonraki' })).toBeDisabled();
    expect(listQueries(fake.requests).at(-1)).toEqual({ page: '2', status: 'open' });
  });

  // Spec 0036 — "Yeni iş" girişi, boş durum ve sonuç (Req 1, 8; AC-7, AC-9, AC-11; mockup 0036
  // #gelir-plani-yeni-is, #gelir-plani-salt-okunur, #gelir-plani-bos, #gelir-plani-dogrudan-is).
  describe('Yeni iş', () => {
    it.each(['owner', 'sales', 'finance'] as const)(
      '%s rolünde iken başlıkta birincil "Yeni iş" düğmesi gösterilir',
      async (role) => {
        mockFetch(revenueApi({ role }).handler);
        renderAt(PATH);
        await screen.findByRole('table', { name: 'Gelir planı satırları' });

        const header = screen
          .getByRole('heading', { level: 2, name: 'Gelir planı' })
          .closest('.cs-head') as HTMLElement;
        expect(within(header).getByRole('button', { name: 'Yeni iş' })).toHaveClass(
          'sk-btn-primary',
        );
      },
    );

    it('Görüntüleyicide iken "Yeni iş" düğmesi yoktur (Req 1; AC-9; mockup #gelir-plani-salt-okunur)', async () => {
      mockFetch(revenueApi({ role: 'viewer' }).handler);
      renderAt(PATH);
      await screen.findByRole('table', { name: 'Gelir planı satırları' });

      expect(screen.queryByRole('button', { name: 'Yeni iş' })).not.toBeInTheDocument();
    });

    it.each([
      ['finance', ['Yeni iş', "Teklif Hattı'na git"]],
      ['viewer', ["Teklif Hattı'na git"]],
    ] as const)(
      '%s rolünde boş durumda iken yeni metin ve %j gösterilir (Req 1; AC-11; mockup #gelir-plani-bos)',
      async (role, actions) => {
        mockFetch(
          revenueApi({
            role,
            list: () => json(200, linePage([], { organizationTotal: 0 })),
            summary: () => json(200, SUMMARY_EMPTY),
          }).handler,
        );
        renderAt(PATH);

        const empty = await screen.findByRole('status');
        expect(empty).toHaveTextContent(
          'Kazanılan teklifler ve doğrudan sözleşmeler burada gelir planı satırlarıyla görünür.',
        );
        expect(
          [...empty.querySelectorAll('a, button')].map((element) => element.textContent),
        ).toEqual([...actions]);
      },
    );

    it('boş durumdaki "Yeni iş" iken sihirbazı açar; Esc ile kapanınca odak o düğmeye döner', async () => {
      mockFetch(
        revenueApi({
          list: () => json(200, linePage([], { organizationTotal: 0 })),
          summary: () => json(200, SUMMARY_EMPTY),
        }).handler,
      );
      renderAt(PATH);
      const empty = await screen.findByRole('status');
      const user = userEvent.setup();
      const button = within(empty).getByRole('button', { name: 'Yeni iş' });

      await user.click(button);
      await screen.findByRole('dialog', { name: 'Yeni iş · doğrudan sözleşme' });
      await user.keyboard('{Escape}');

      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
      expect(button).toHaveFocus();
    });

    it.each(['finance', 'sales'] as const)(
      '%s rolünde iş açılınca iken sihirbaz kapanır; liste süzgeç (TAHSİL EDİLDİ) ve arama korunarak, kartlar yeniden istenir; yeni işin ilk satırının paneli süzgece uymasa da açılır, odak başlığında ve "İŞ-009 açıldı." duyurulur (Req 8; öz-eleştiri G3, G5; AC-7)',
      async (role) => {
        const fake = revenueApi({ role });
        mockFetch(fake.handler);
        renderAt(PATH);
        await screen.findByRole('table', { name: 'Gelir planı satırları' });
        const user = userEvent.setup();
        await user.click(screen.getByRole('button', { name: 'TAHSİL EDİLDİ' }));
        fireEvent.change(screen.getByRole('searchbox', { name: 'Satır ara' }), {
          target: { value: 'doruk' },
        });
        await waitFor(() => {
          expect(listQueries(fake.requests).at(-1)).toEqual({
            page: '1',
            status: 'collected',
            search: 'doruk',
          });
        });
        const listsBefore = listQueries(fake.requests).length;
        const summariesBefore = fake.requests.filter(
          (r) => r.path === '/api/revenue-lines/summary',
        ).length;

        await user.click(screen.getByRole('button', { name: 'Yeni iş' }));
        const dialog = await screen.findByRole('dialog', { name: 'Yeni iş · doğrudan sözleşme' });
        await user.type(within(dialog).getByRole('combobox', { name: /Müşteri/ }), 'Kartal');
        await user.click(await within(dialog).findByRole('option', { name: KARTAL.title }));
        await user.type(within(dialog).getByRole('textbox', { name: /Konu/ }), DIRECT_SUBJECT);
        await user.type(within(dialog).getByRole('textbox', { name: /Tutar/ }), '360.000,00');
        await user.click(within(dialog).getByRole('button', { name: 'Devam' }));
        await within(dialog).findByRole('heading', { description: 'Adım 2/2' });
        const open = within(dialog).getByRole('button', { name: 'İş aç' });
        await waitFor(() => {
          expect(open).not.toHaveAttribute('aria-disabled');
        });
        await user.click(open);

        const heading = await screen.findByRole('heading', {
          level: 3,
          name: 'İŞ-009 · Ocak 2027',
        });
        expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
        expect(window.location.pathname).toBe(`${PATH}/${CREATED_DIRECT_JOB.firstLineId}`);
        expect(heading).toHaveFocus();
        expect(screen.getByText('İŞ-009 açıldı.')).toHaveAttribute('aria-live', 'polite');
        // Süzgeç ve arama değişmez; liste ve kartlar yeniden istenir.
        expect(screen.getByRole('button', { name: 'TAHSİL EDİLDİ' })).toHaveAttribute(
          'aria-pressed',
          'true',
        );
        expect(screen.getByRole('searchbox', { name: 'Satır ara' })).toHaveValue('doruk');
        await waitFor(() => {
          expect(listQueries(fake.requests).length).toBeGreaterThan(listsBefore);
        });
        expect(listQueries(fake.requests).at(-1)).toEqual({
          page: '1',
          status: 'collected',
          search: 'doruk',
        });
        expect(
          fake.requests.filter((r) => r.path === '/api/revenue-lines/summary').length,
        ).toBeGreaterThan(summariesBefore);
        // Panelin düğmeleri rolün bugünkü yetkisine göre: Satış tahsilat girmez (BR-8, G5).
        const panel = heading.closest('aside') as HTMLElement;
        if (role === 'sales') {
          expect(
            within(panel).queryByRole('button', { name: 'Tahsil edildi' }),
          ).not.toBeInTheDocument();
        } else {
          expect(within(panel).getByRole('button', { name: 'Tahsil edildi' })).toBeVisible();
        }
      },
    );
  });

  // Spec 0037 — iş paneli sayfada (Req 1, 2, 4, 6; AC-1, AC-3, AC-5, AC-11; mockup 0037
  // #satir-paneli-is-baglantisi, #is-paneli-*).
  describe('İş paneli', () => {
    /** İŞ-001'in listede olmayan Ekim satırı (TAHSİL EDİLDİ): dönem bağlantısıyla açılır. */
    const OCTOBER = JOB_001_DETAIL.lines[0] as { id: string };
    const DETAIL_001_OCTOBER = {
      ...DETAIL_001,
      id: OCTOBER.id,
      period: '2026-10',
      status: 'collected',
      overdueDays: undefined,
      collectedDate: '2026-11-03',
      collectedBy: 'Derya Akın',
      collectedAt: '2026-11-03T08:00:00Z',
    };

    /** Liste, özet, satır ve iş yanıtları; `cancelled` sonrası liste ve iş değişir. */
    function jobPageApi(
      role: 'owner' | 'finance' | 'viewer' = 'finance',
      { emptyAfterCancel = false }: { emptyAfterCancel?: boolean } = {},
    ) {
      let cancelled = false;
      const afterCancel = emptyAfterCancel ? [] : [LINE_004];
      const fake = revenueApi({
        role,
        list: () => json(200, linePage(cancelled ? afterCancel : [LINE_001, LINE_004])),
        summary: () =>
          json(200, cancelled ? { ...SUMMARY, overdueWhole: '175000', overdueCount: 3 } : SUMMARY),
      });
      const handler: Handler = async (request) => {
        const url = new URL(request.url);
        if (url.pathname === `/api/jobs/${JOB_001_ID}/cancel` && request.method === 'POST') {
          cancelled = true;
          return json(200, JOB_001_CANCELLED_DETAIL);
        }
        if (url.pathname === `/api/jobs/${JOB_001_ID}`) {
          // Kayıt için istek kayda geçer (fake.handler'ın kaydıyla aynı biçim).
          fake.requests.push({ path: url.pathname, search: url.searchParams });
          return json(200, cancelled ? JOB_001_CANCELLED_DETAIL : JOB_001_DETAIL);
        }
        if (url.pathname === `/api/revenue-lines/${OCTOBER.id}`) {
          return json(200, DETAIL_001_OCTOBER);
        }
        return fake.handler(request);
      };
      return { handler, requests: fake.requests };
    }

    function selectedRows() {
      const table = screen.getByRole('table', { name: 'Gelir planı satırları' });
      return within(table)
        .getAllByRole('row')
        .filter((row) => row.getAttribute('aria-current') === 'true')
        .map((row) => row.querySelector('td')?.textContent);
    }

    async function openJobFromLine(user: ReturnType<typeof userEvent.setup>) {
      const linePanel = (
        await screen.findByRole('heading', { level: 3, name: 'İŞ-001 · Kasım 2026' })
      ).closest('aside') as HTMLElement;
      await user.click(within(linePanel).getByRole('link', { name: 'İşi göster' }));
      return screen.findByRole('heading', { level: 3, name: 'İŞ-001 AKTİF' });
    }

    it('"İşi göster" iken panel iş paneline dönüşür, odak başlıkta; liste, süzgeç ve arama değişmez, açan satır seçili kalır (AC-1, AC-11)', async () => {
      const fake = jobPageApi();
      mockFetch(fake.handler);
      renderAt(PATH);
      await screen.findByRole('table', { name: 'Gelir planı satırları' });
      const user = userEvent.setup();
      await user.click(screen.getByRole('button', { name: 'GECİKTİ' }));
      fireEvent.change(screen.getByRole('searchbox', { name: 'Satır ara' }), {
        target: { value: 'doruk' },
      });
      await waitFor(() => {
        expect(listQueries(fake.requests).at(-1)).toEqual({
          page: '1',
          status: 'overdue',
          search: 'doruk',
        });
      });
      // Klavyeyle: satır → Enter → satır paneli; "İşi göster"e Tab → Enter.
      const table = screen.getByRole('table', { name: 'Gelir planı satırları' });
      (within(table).getAllByRole('row')[1] as HTMLElement).focus();
      await user.keyboard('{Enter}');
      await screen.findByRole('heading', { level: 3, name: 'İŞ-001 · Kasım 2026' });
      const listsBefore = listQueries(fake.requests).length;
      await user.tab();
      await user.tab();
      expect(screen.getByRole('link', { name: 'İşi göster' })).toHaveFocus();
      await user.keyboard('{Enter}');

      const heading = await screen.findByRole('heading', { level: 3, name: 'İŞ-001 AKTİF' });
      expect(heading).toHaveFocus();
      expect(window.location.pathname).toBe(revenueJobPath(JOB_001_ID));
      expect(screen.queryByRole('complementary', { name: 'Satır ayrıntısı' })).toBeNull();
      expect(selectedRows()).toEqual(['İŞ-001Dorukkaya İnşaat A.Ş.']);
      expect(screen.getByRole('button', { name: 'GECİKTİ' })).toHaveAttribute(
        'aria-pressed',
        'true',
      );
      expect(screen.getByRole('searchbox', { name: 'Satır ara' })).toHaveValue('doruk');
      expect(listQueries(fake.requests)).toHaveLength(listsBefore);
      expect(
        within(heading.closest('aside') as HTMLElement).getByRole('link', {
          name: '← Satıra dön (Kasım 2026)',
        }),
      ).toBeVisible();
    });

    it('"← Satıra dön" iken açan satırın paneline döner, odak satır paneli başlığında (AC-3, AC-11)', async () => {
      mockFetch(jobPageApi().handler);
      renderAt(`${PATH}/${LINE_001.id}`);
      const user = userEvent.setup();
      await openJobFromLine(user);

      await user.click(screen.getByRole('link', { name: '← Satıra dön (Kasım 2026)' }));

      expect(window.location.pathname).toBe(revenueLinePath(LINE_001.id));
      expect(
        await screen.findByRole('heading', { level: 3, name: 'İŞ-001 · Kasım 2026' }),
      ).toHaveFocus();
      expect(selectedRows()).toEqual(['İŞ-001Dorukkaya İnşaat A.Ş.']);
    });

    it('tablodaki dönem iken o satırın satır panelini açar (listede olmasa da); sonra "İşi göster" → "← Satıra dön" iş panelini açan son satıra döner (AC-3)', async () => {
      mockFetch(jobPageApi().handler);
      renderAt(`${PATH}/${LINE_001.id}`);
      const user = userEvent.setup();
      await openJobFromLine(user);

      await user.click(screen.getByRole('link', { name: 'Ekim 2026 satırını aç' }));

      expect(window.location.pathname).toBe(revenueLinePath(OCTOBER.id));
      const october = await screen.findByRole('heading', {
        level: 3,
        name: 'İŞ-001 · Ekim 2026',
      });
      expect(october).toHaveFocus();
      // Ekim satırı süzgece (Açık) uymaz: listede seçili satır yok, panel yine açık.
      expect(selectedRows()).toEqual([]);

      await user.click(
        within(october.closest('aside') as HTMLElement).getByRole('link', { name: 'İşi göster' }),
      );
      await user.click(await screen.findByRole('link', { name: '← Satıra dön (Ekim 2026)' }));

      expect(window.location.pathname).toBe(revenueLinePath(OCTOBER.id));
      expect(
        await screen.findByRole('heading', { level: 3, name: 'İŞ-001 · Ekim 2026' }),
      ).toHaveFocus();
    });

    it('adresle açıldığında iken "← Satıra dön" yoktur ve listede satır seçili değildir (AC-3)', async () => {
      mockFetch(jobPageApi().handler);
      renderAt(revenueJobPath(JOB_001_ID));

      const heading = await screen.findByRole('heading', { level: 3, name: 'İŞ-001 AKTİF' });
      expect(heading).toHaveFocus();
      expect(screen.queryByRole('link', { name: /Satıra dön/ })).not.toBeInTheDocument();
      await screen.findByRole('table', { name: 'Gelir planı satırları' });
      expect(selectedRows()).toEqual([]);
    });

    it('sayfa yenilendiğinde iken history.state korunduğundan aynı iş paneli "← Satıra dön" ile açılır (AC-3; plan R3)', async () => {
      mockFetch(jobPageApi().handler);
      // Yenileme: adres ve history.state aynı kalır, uygulama baştan kurulur.
      window.history.replaceState({ fromLineId: LINE_001.id }, '', revenueJobPath(JOB_001_ID));
      render(<App />);

      expect(await screen.findByRole('heading', { level: 3, name: 'İŞ-001 AKTİF' })).toHaveFocus();
      expect(screen.getByRole('link', { name: '← Satıra dön (Kasım 2026)' })).toBeVisible();
      await screen.findByRole('table', { name: 'Gelir planı satırları' });
      expect(selectedRows()).toEqual(['İŞ-001Dorukkaya İnşaat A.Ş.']);
    });

    it('"×" iken iş paneli kapanır, liste açık kalır ve odak listede açan satıra döner (AC-11)', async () => {
      mockFetch(jobPageApi().handler);
      renderAt(`${PATH}/${LINE_001.id}`);
      const user = userEvent.setup();
      await openJobFromLine(user);

      await user.click(screen.getByRole('button', { name: 'Paneli kapat' }));

      expect(window.location.pathname).toBe(PATH);
      expect(screen.queryByRole('complementary')).not.toBeInTheDocument();
      const table = screen.getByRole('table', { name: 'Gelir planı satırları' });
      expect(within(table).getAllByRole('row')[1]).toHaveFocus();
    });

    it('Sahip "Açık" süzgecindeyken işi iptal ettiğinde iken "İş iptal edildi." duyurulur, liste (süzgeç ve arama korunarak) ve kartlar yenilenir; açan satır süzgeçten düşse de iş paneli açık kalır (AC-5; öz-eleştiri G2)', async () => {
      const fake = jobPageApi('owner');
      mockFetch(fake.handler);
      renderAt(`${PATH}/${LINE_001.id}`);
      const user = userEvent.setup();
      await openJobFromLine(user);
      const summariesBefore = fake.requests.filter(
        (r) => r.path === '/api/revenue-lines/summary',
      ).length;
      const listsBefore = listQueries(fake.requests).length;

      await user.click(screen.getByRole('button', { name: 'İşi iptal et' }));
      const dialog = await screen.findByRole('dialog', { name: 'İşi iptal et' });
      await user.type(within(dialog).getByLabelText('Gerekçe (zorunlu)'), JOB_006_CANCEL_REASON);
      await user.click(within(dialog).getByRole('button', { name: 'İşi iptal et' }));

      const heading = await screen.findByRole('heading', { level: 3, name: 'İŞ-001 İPTAL' });
      expect(heading).toHaveFocus();
      const panel = heading.closest('aside') as HTMLElement;
      expect(within(panel).getByText('İş iptal edildi.')).toHaveAttribute('role', 'status');
      expect(window.location.pathname).toBe(revenueJobPath(JOB_001_ID));
      await waitFor(() => {
        expect(screen.getByText('Geciken tahsilat').parentElement).toHaveTextContent('₺175.000');
      });
      expect(
        fake.requests.filter((r) => r.path === '/api/revenue-lines/summary').length,
      ).toBeGreaterThan(summariesBefore);
      expect(listQueries(fake.requests).length).toBeGreaterThan(listsBefore);
      expect(listQueries(fake.requests).at(-1)).toEqual({ page: '1', status: 'open' });
      expect(screen.getByRole('button', { name: 'Açık' })).toHaveAttribute('aria-pressed', 'true');
      // Açan satır (İŞ-001 Kasım) artık listede yok; panel ve "← Satıra dön" yerinde.
      const table = screen.getByRole('table', { name: 'Gelir planı satırları' });
      await waitFor(() => {
        expect(within(table).queryByText('İŞ-001')).not.toBeInTheDocument();
      });
      expect(within(panel).getByRole('link', { name: /Satıra dön/ })).toBeVisible();
    });

    it('açan satır süzgeçten düştükten sonra "×" iken odak liste tablosuna gider, <body>\'ye düşmez (AC-11; review round 1 F-3)', async () => {
      mockFetch(jobPageApi('owner').handler);
      renderAt(`${PATH}/${LINE_001.id}`);
      const user = userEvent.setup();
      await openJobFromLine(user);

      await user.click(screen.getByRole('button', { name: 'İşi iptal et' }));
      const dialog = await screen.findByRole('dialog', { name: 'İşi iptal et' });
      await user.type(within(dialog).getByLabelText('Gerekçe (zorunlu)'), JOB_006_CANCEL_REASON);
      await user.click(within(dialog).getByRole('button', { name: 'İşi iptal et' }));
      await screen.findByRole('heading', { level: 3, name: 'İŞ-001 İPTAL' });
      const listTable = screen.getByRole('table', { name: 'Gelir planı satırları' });
      await waitFor(() => {
        expect(within(listTable).queryByText('İŞ-001')).not.toBeInTheDocument();
      });

      await user.click(screen.getByRole('button', { name: 'Paneli kapat' }));

      expect(window.location.pathname).toBe(PATH);
      expect(screen.getByRole('table', { name: 'Gelir planı satırları' })).toHaveFocus();
    });

    it('iptalden sonra süzgeçli liste boşken "×" iken odak "Gelir planı" başlığına gider, <body>\'ye düşmez (AC-11; review round 2 F-1)', async () => {
      mockFetch(jobPageApi('owner', { emptyAfterCancel: true }).handler);
      renderAt(`${PATH}/${LINE_001.id}`);
      const user = userEvent.setup();
      await openJobFromLine(user);

      await user.click(screen.getByRole('button', { name: 'İşi iptal et' }));
      const dialog = await screen.findByRole('dialog', { name: 'İşi iptal et' });
      await user.type(within(dialog).getByLabelText('Gerekçe (zorunlu)'), JOB_006_CANCEL_REASON);
      await user.click(within(dialog).getByRole('button', { name: 'İşi iptal et' }));
      await screen.findByRole('heading', { level: 3, name: 'İŞ-001 İPTAL' });
      await waitFor(() => {
        expect(
          screen.queryByRole('table', { name: 'Gelir planı satırları' }),
        ).not.toBeInTheDocument();
      });

      await user.click(screen.getByRole('button', { name: 'Paneli kapat' }));

      expect(window.location.pathname).toBe(PATH);
      expect(screen.getByRole('heading', { level: 2, name: 'Gelir planı' })).toHaveFocus();
    });
  });
});
