// Spec 0019 Req 1–3, 7, 12; AC-11 (ekranın beş durumu, ay seçici sınırları), AC-12 (rol); mockup 0019
// #giderler-dolu, #giderler-yukleniyor, #giderler-hata, #giderler-bos, #giderler-salt-okunur-rol.
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { withOrganization } from '../test/customers';
import { deferred, json, mockFetch, problem, type Handler } from '../test/fetch';
import {
  CATEGORY_LIST,
  MONTH_DEC,
  MONTH_NOV_EMPTY,
  RENT_RULE,
  SOFTWARE_RULE_ID,
} from '../test/expenses';
import { freezeClock, renderAt, signIn } from '../test/render';

type Role = 'owner' | 'sales' | 'finance' | 'viewer';

export function expensesApi(
  role: Role,
  months: Record<string, unknown> = { '': MONTH_DEC, '2026-12': MONTH_DEC },
  extra: Handler = () => problem(404, 'Bulunamadı'),
): Handler {
  return withOrganization(role, (request) => {
    const url = new URL(request.url);
    if (url.pathname === '/api/expenses' && request.method === 'GET') {
      const found = months[url.searchParams.get('period') ?? ''];
      return found === undefined ? problem(404, 'Bulunamadı') : json(200, found);
    }
    if (url.pathname === '/api/expense-categories' && request.method === 'GET') {
      return json(200, CATEGORY_LIST);
    }
    if (url.pathname.startsWith('/api/expense-recurrences/') && request.method === 'GET') {
      return json(200, RENT_RULE);
    }
    return extra(request);
  });
}

function monthRequests(spy: ReturnType<typeof mockFetch>) {
  return spy.mock.calls
    .map(([request]) => new URL(request.url))
    .filter((url) => url.pathname === '/api/expenses')
    .map((url) => url.searchParams.get('period'));
}

function firstOf<T>(items: T[]): T {
  const [first] = items;
  if (first === undefined) throw new Error('Öğe yok.');
  return first;
}

describe('ExpensesPage', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('dolu ayda iken başlık, ay seçici, öneriler, liste, ay toplamı ve kategori özeti gösterilir', async () => {
    const spy = mockFetch(expensesApi('finance'));
    renderAt('/giderler');

    const list = await screen.findByRole('table', { name: 'Aralık 2026 giderleri' });
    expect(screen.getByRole('heading', { level: 2, name: 'Aylık giderler' })).toBeVisible();
    expect(screen.getByText('Tüm tutarlar KDV hariç')).toBeVisible();
    expect(screen.getByText('Aralık 2026', { selector: 'b' })).toBeVisible();
    const rows = within(list).getAllByRole('row');
    expect(rows.map((row) => row.textContent)).toEqual([
      'TarihKategoriAçıklamaTutar',
      '01.12.2026Ofis ve operasyonOfis kirasıTekrarlı₺46.000',
      '03.12.2026PersonelAralık maaşlarıTekrarlı₺310.000',
      '05.12.2026Taşeron / dış hizmetSaha montaj ekibi₺92.000',
      '08.12.2026PazarlamaFuar standı₺30.000',
      'Ay toplamı₺478.000',
    ]);
    const suggestions = screen.getByRole('table', { name: /Önerilen tekrarlı giderler/ });
    expect(within(suggestions).getAllByRole('button', { name: 'Onayla' })).toHaveLength(2);
    expect(within(suggestions).getAllByRole('button', { name: 'Bu ay atla' })).toHaveLength(2);
    const summary = screen.getByRole('table', { name: 'Kategoriye göre' });
    expect(
      within(summary)
        .getAllByRole('row')
        .map((row) => row.textContent),
    ).toEqual([
      'KategoriTutarPay',
      'Personel₺310.000%64',
      'Taşeron / dış hizmet₺92.000%19',
      'Ofis ve operasyon₺46.000%9',
      'Pazarlama₺30.000%6',
    ]);
    expect(screen.getByRole('button', { name: 'Gider ekle' })).toBeVisible();
    expect(screen.getByRole('button', { name: 'Kategoriler' })).toBeVisible();
    expect(monthRequests(spy)).toEqual([null]);
  });

  it('önceki ay seçilince iken o ayın giderleri istenir ve adres /giderler/<ay> olur', async () => {
    const spy = mockFetch(
      expensesApi('owner', {
        '': MONTH_DEC,
        '2026-12': MONTH_DEC,
        '2026-11': MONTH_NOV_EMPTY,
      }),
    );
    renderAt('/giderler');
    await screen.findByRole('table', { name: 'Aralık 2026 giderleri' });
    const user = userEvent.setup();

    await user.click(screen.getByRole('button', { name: 'Önceki ay' }));
    expect(window.location.pathname).toBe('/giderler/2026-11');
    expect(await screen.findByText('Kasım 2026 için gider yok.')).toBeVisible();
    expect(screen.getByText('Gider ekleyerek başlayın.')).toBeVisible();
    expect(monthRequests(spy)).toContain('2026-11');
  });

  it('seçilebilir son ayda iken "Sonraki ay" kapalıdır', async () => {
    mockFetch(
      expensesApi('owner', { '2027-12': { ...MONTH_DEC, period: '2027-12', suggestions: [] } }),
    );
    renderAt('/giderler/2027-12');
    await screen.findByRole('table', { name: 'Aralık 2027 giderleri' });
    expect(screen.getByRole('button', { name: 'Sonraki ay' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Önceki ay' })).toBeEnabled();
  });

  it('seçilebilir aralık dışındaki ay istenince iken ekran bu aya döner', async () => {
    mockFetch(expensesApi('owner'));
    renderAt('/giderler/2024-12');
    await waitFor(() => {
      expect(window.location.pathname).toBe('/giderler');
    });
    expect(await screen.findByRole('table', { name: 'Aralık 2026 giderleri' })).toBeVisible();
  });

  it('yüklenirken iken iskelet, hata olunca "Giderler yüklenemedi." ve "Yeniden dene" gösterilir', async () => {
    const pending = deferred();
    let fail = true;
    mockFetch(
      withOrganization('owner', (request) => {
        if (new URL(request.url).pathname !== '/api/expenses') return problem(404, 'Bulunamadı');
        if (fail) return pending.promise;
        return json(200, MONTH_DEC);
      }),
    );
    renderAt('/giderler');
    expect(await screen.findByLabelText('Giderler yükleniyor')).toHaveAttribute(
      'aria-busy',
      'true',
    );
    expect(screen.getAllByTestId('expenses-skeleton-row')).toHaveLength(5);
    // Üst çubuk liste gelmeden de ayı ve düğmeleri gösterir (VERIFY F-3; mockup #giderler-yukleniyor).
    expect(screen.getByText('Aralık 2026', { selector: 'b' })).toBeVisible();
    expect(screen.getByRole('button', { name: 'Gider ekle' })).toBeVisible();
    expect(screen.getByRole('button', { name: 'Kategoriler' })).toBeVisible();

    pending.resolve(problem(500, 'Hata'));
    expect(await screen.findByText('Giderler yüklenemedi.')).toBeVisible();
    expect(screen.getByText('Bağlantınızı kontrol edip tekrar deneyin.')).toBeVisible();
    fail = false;
    await userEvent.setup().click(screen.getByRole('button', { name: 'Yeniden dene' }));
    expect(await screen.findByRole('table', { name: 'Aralık 2026 giderleri' })).toBeVisible();
  });

  it.each(['sales', 'viewer'] as const)(
    '%s rolünde iken liste, özet ve öneriler görünür; değiştiren düğmeler ve form yoktur',
    async (role) => {
      mockFetch(expensesApi(role));
      renderAt('/giderler');
      await screen.findByRole('table', { name: 'Aralık 2026 giderleri' });

      expect(
        screen.getByText('Giderleri yalnız şirket sahibi ve finans değiştirebilir.'),
      ).toBeVisible();
      expect(screen.queryByRole('button', { name: 'Gider ekle' })).not.toBeInTheDocument();
      expect(screen.queryByRole('button', { name: 'Onayla' })).not.toBeInTheDocument();
      expect(screen.queryByRole('button', { name: 'Bu ay atla' })).not.toBeInTheDocument();
      expect(screen.queryByRole('button', { name: 'Kategoriler' })).not.toBeInTheDocument();
      expect(screen.queryByRole('button', { name: "Excel'den aktar" })).not.toBeInTheDocument();
      expect(screen.getByRole('table', { name: /Önerilen tekrarlı giderler/ })).toBeVisible();

      // Satır seçilince salt okunur ayrıntı; form alanı yok.
      await userEvent.setup().click(screen.getByText('Saha montaj ekibi'));
      const panel = await screen.findByRole('complementary', { name: 'Gider ayrıntısı' });
      expect(within(panel).queryByRole('textbox')).not.toBeInTheDocument();
      expect(within(panel).getByText('₺92.000,00')).toBeVisible();
    },
  );

  // Spec 0023 Req 1, AC-8: Sahip ve Finans "Excel'den aktar" ile paneli açar; başka panel açılınca kapanır.
  it.each(['owner', 'finance'] as const)(
    '%s rolünde iken "Excel\'den aktar" aktarım panelini açar; Kategoriler açılınca kapanır ve geri belirmez',
    async (role) => {
      mockFetch(expensesApi(role));
      renderAt('/giderler');
      await screen.findByRole('table', { name: 'Aralık 2026 giderleri' });
      const user = userEvent.setup();

      await user.click(screen.getByRole('button', { name: "Excel'den aktar" }));
      expect(screen.getByRole('region', { name: "Excel'den gider aktar" })).toBeVisible();

      await user.click(screen.getByRole('button', { name: 'Kategoriler' }));
      expect(
        screen.queryByRole('region', { name: "Excel'den gider aktar" }),
      ).not.toBeInTheDocument();
      await user.click(await screen.findByRole('button', { name: 'Paneli kapat' }));
      await waitFor(() => {
        expect(
          screen.queryByRole('region', { name: "Excel'den gider aktar" }),
        ).not.toBeInTheDocument();
      });
    },
  );

  it('boş ayda salt okunur rolde iken "Gider ekle" yoktur', async () => {
    mockFetch(expensesApi('viewer', { '': MONTH_NOV_EMPTY, '2026-11': MONTH_NOV_EMPTY }));
    renderAt('/giderler/2026-11');
    expect(await screen.findByText('Kasım 2026 için gider yok.')).toBeVisible();
    expect(screen.queryByText('Gider ekleyerek başlayın.')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Gider ekle' })).not.toBeInTheDocument();
  });

  it('öneri onaylanınca iken onay isteği gider ve liste yenilenir; atlanınca atlama isteği gider', async () => {
    const posts: string[] = [];
    let confirmed = false;
    const after = {
      ...MONTH_DEC,
      suggestions: MONTH_DEC.suggestions.slice(1),
    };
    const spy = mockFetch(
      withOrganization('owner', (request) => {
        const url = new URL(request.url);
        if (request.method === 'POST') {
          posts.push(url.pathname);
          confirmed = true;
          return url.pathname.endsWith('/skip')
            ? new Response(null, { status: 204 })
            : json(201, { ...MONTH_DEC.expenses[0], id: 'd0000001-0000-4000-8000-0000000000aa' });
        }
        if (url.pathname === '/api/expenses') return json(200, confirmed ? after : MONTH_DEC);
        return problem(404, 'Bulunamadı');
      }),
    );
    renderAt('/giderler');
    const table = await screen.findByRole('table', { name: /Önerilen tekrarlı giderler/ });
    const user = userEvent.setup();

    await user.click(firstOf(within(table).getAllByRole('button', { name: 'Onayla' })));
    await waitFor(() => {
      expect(posts).toEqual([
        `/api/expense-recurrences/${SOFTWARE_RULE_ID}/periods/2026-12/confirm`,
      ]);
    });
    await waitFor(() => {
      expect(
        within(screen.getByRole('table', { name: /Önerilen tekrarlı giderler/ })).getAllByRole(
          'button',
          { name: 'Onayla' },
        ),
      ).toHaveLength(1);
    });
    expect(monthRequests(spy).length).toBeGreaterThanOrEqual(2);

    await user.click(screen.getByRole('button', { name: 'Bu ay atla' }));
    await waitFor(() => {
      expect(posts[1]).toMatch(/\/periods\/2026-12\/skip$/);
    });
  });

  it('öneri zaten onaylanmışsa iken sunucunun mesajı gösterilir', async () => {
    mockFetch(
      expensesApi('owner', undefined, (request) =>
        request.method === 'POST'
          ? json(409, {
              title: 'Bu öneri zaten onaylandı.',
              status: 409,
              code: 'expense.suggestion_already_confirmed',
            })
          : problem(404, 'Bulunamadı'),
      ),
    );
    renderAt('/giderler');
    const table = await screen.findByRole('table', { name: /Önerilen tekrarlı giderler/ });
    await userEvent
      .setup()
      .click(firstOf(within(table).getAllByRole('button', { name: 'Onayla' })));
    expect(await screen.findByText('Bu öneri zaten onaylandı.')).toBeVisible();
  });
  it('geçmiş ayın önerisi onaylanınca iken önce uyarı ve onay adımı gösterilir (Req 9)', async () => {
    const november = {
      ...MONTH_NOV_EMPTY,
      suggestions: [
        { ...MONTH_DEC.suggestions[0], period: '2026-11', date: '2026-11-15', pastPeriod: true },
      ],
    };
    const posts: string[] = [];
    mockFetch(
      expensesApi('owner', { '2026-11': november }, (request) => {
        posts.push(new URL(request.url).pathname);
        return json(201, { ...MONTH_DEC.expenses[0], id: 'd0000001-0000-4000-8000-0000000000cc' });
      }),
    );
    renderAt('/giderler/2026-11');
    const table = await screen.findByRole('table', { name: /Önerilen tekrarlı giderler/ });
    const user = userEvent.setup();

    await user.click(within(table).getByRole('button', { name: 'Onayla' }));
    expect(posts).toEqual([]);
    expect(screen.getByRole('alert')).toHaveTextContent(
      'Geçmiş bir ayın giderini değiştiriyorsunuz. Değişiklik geçmiş ay düzeltmesi olarak kaydedilir.',
    );
    await user.click(screen.getByRole('button', { name: 'Vazgeç' }));
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();

    await user.click(within(table).getByRole('button', { name: 'Onayla' }));
    await user.click(screen.getByRole('button', { name: 'Geçmiş aya onayla' }));
    await waitFor(() => {
      expect(posts).toEqual([
        `/api/expense-recurrences/${SOFTWARE_RULE_ID}/periods/2026-11/confirm`,
      ]);
    });
  });
});
