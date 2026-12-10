// Spec 0015 Req 1–2, AC-7 (yıl seçici), AC-9 (ekranın dört durumu, satırların klavyeyle
// seçilmesi); mockup 0015 #hedefler-dolu, #hedefler-yukleniyor, #hedefler-hata, #hedefler-bos.
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { withOrganization } from '../test/customers';
import { deferred, json, mockFetch, problem, type Handler } from '../test/fetch';
import { freezeClock, renderAt, signIn } from '../test/render';
import { DETAIL_DEC, DETAIL_Q4, YEAR_2025, YEAR_2026, YEAR_2026_EMPTY } from '../test/targets';

type Role = 'owner' | 'sales' | 'finance' | 'viewer';

function yearApi(
  role: Role,
  years: Record<string, unknown> = { '': YEAR_2026, '2026': YEAR_2026 },
): Handler {
  return withOrganization(role, (request) => {
    const url = new URL(request.url);
    if (url.pathname === '/api/targets/2026/months/12') return json(200, DETAIL_DEC);
    if (url.pathname === '/api/targets/2026/quarters/4') return json(200, DETAIL_Q4);
    if (url.pathname !== '/api/targets') return problem(404, 'Bulunamadı');
    const found = years[url.searchParams.get('year') ?? ''];
    return found === undefined ? problem(404, 'Bulunamadı') : json(200, found);
  });
}

function targetRequests(spy: ReturnType<typeof mockFetch>) {
  return spy.mock.calls
    .map(([request]) => new URL(request.url))
    .filter((url) => url.pathname === '/api/targets')
    .map((url) => url.searchParams.get('year'));
}

describe('TargetsPage', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('dolu yılda iken başlık, yıl seçici (varsayılan bu yıl) ve tablo gösterilir', async () => {
    const spy = mockFetch(yearApi('owner'));
    renderAt('/hedefler');

    const table = await screen.findByRole('table', { name: '2026 hedefleri' });
    expect(screen.getByRole('heading', { level: 2, name: 'Aylık hedefler' })).toBeVisible();
    expect(screen.getByText('Tahsil edilen gelir · Tüm tutarlar KDV hariç')).toBeVisible();
    const select = screen.getByRole('combobox', { name: 'Yıl' });
    expect(select).toHaveValue('2026');
    expect(
      within(select)
        .getAllByRole('option')
        .map((option) => option.textContent),
    ).toEqual(['2025', '2026', '2027']);
    expect(within(table).getByText('Elle · ay toplamı ₺1.200.000 (₺100.000 düşük)')).toBeVisible();
    expect(screen.queryByText(/henüz hedef yok/)).not.toBeInTheDocument();
    // Yılsız adres sunucunun "bu yıl"ını ister.
    expect(targetRequests(spy)).toEqual([null]);
  });

  it('yıl seçilince iken o yılın tablosu sunucudan istenir ve adres /hedefler/<yıl> olur', async () => {
    const spy = mockFetch(yearApi('owner', { '': YEAR_2026, '2025': YEAR_2025 }));
    renderAt('/hedefler');
    await screen.findByRole('table', { name: '2026 hedefleri' });

    await userEvent.setup().selectOptions(screen.getByRole('combobox', { name: 'Yıl' }), '2025');

    expect(window.location.pathname).toBe('/hedefler/2025');
    const table = await screen.findByRole('table', { name: '2025 hedefleri' });
    expect(within(table).getByRole('columnheader', { name: 'Gerçekleşme 2025' })).toBeVisible();
    expect(within(table).getByRole('columnheader', { name: 'Gerçekleşme 2024' })).toBeVisible();
    expect(screen.getByRole('combobox', { name: 'Yıl' })).toHaveValue('2025');
    expect(targetRequests(spy)).toEqual([null, '2025']);
  });

  it('seçilebilir aralık dışındaki yıl adresinde iken sunucu reddeder ve ekran bu yıla döner', async () => {
    mockFetch(yearApi('owner'));
    renderAt('/hedefler/2020');

    expect(await screen.findByRole('table', { name: '2026 hedefleri' })).toBeVisible();
    expect(window.location.pathname).toBe('/hedefler');
  });

  it('yüklenirken iken iskelet gösterilir, tablo yoktur', async () => {
    const pending = deferred();
    mockFetch(
      withOrganization('owner', (request) =>
        new URL(request.url).pathname === '/api/targets' ? pending.promise : problem(404, 'Yok'),
      ),
    );
    renderAt('/hedefler');

    expect(await screen.findByLabelText('Hedefler yükleniyor')).toHaveAttribute(
      'aria-busy',
      'true',
    );
    expect(screen.getAllByTestId('targets-skeleton-row').length).toBeGreaterThan(0);
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
    // VERIFY F-3: yüklenirken de kurumun bu yılı seçili (mockup #hedefler-yukleniyor).
    expect(screen.getByRole('combobox', { name: 'Yıl' })).toHaveValue('2026');

    pending.resolve(json(200, YEAR_2026));
    expect(await screen.findByRole('table', { name: '2026 hedefleri' })).toBeVisible();
  });

  it('yükleme başarısızken iken "Hedefler yüklenemedi." ve "Yeniden dene" gösterilir; yeniden deneme tabloyu getirir', async () => {
    let fail = true;
    mockFetch(
      withOrganization('owner', (request) => {
        if (new URL(request.url).pathname !== '/api/targets') return problem(404, 'Yok');
        return fail ? problem(500, 'Sunucu hatası') : json(200, YEAR_2026);
      }),
    );
    renderAt('/hedefler');

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Hedefler yüklenemedi.');
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
    // VERIFY F-3: hata durumunda da bu yıl seçili (mockup #hedefler-hata).
    expect(screen.getByRole('combobox', { name: 'Yıl' })).toHaveValue('2026');

    fail = false;
    await userEvent.setup().click(within(alert).getByRole('button', { name: 'Yeniden dene' }));
    expect(await screen.findByRole('table', { name: '2026 hedefleri' })).toBeVisible();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('seçili yılda hiç hedef yokken iken Sahip için not gösterilir ve tablo "—" ile çizilir', async () => {
    mockFetch(yearApi('owner', { '': YEAR_2026_EMPTY }));
    renderAt('/hedefler');

    const table = await screen.findByRole('table', { name: '2026 hedefleri' });
    expect(
      screen.getByText('2026 için henüz hedef yok. Bir ay seçip hedef koyabilirsiniz.'),
    ).toBeVisible();
    const yearRow = within(table).getByRole('rowheader', { name: '2026 yılı' }).closest('tr');
    expect(yearRow).toHaveTextContent('2026 yılı—₺605.000₺0');
  });

  it('seçili yılda hiç hedef yokken iken salt okunur rol hedef koyabileceğini okumaz', async () => {
    mockFetch(yearApi('finance', { '': YEAR_2026_EMPTY }));
    renderAt('/hedefler');

    await screen.findByRole('table', { name: '2026 hedefleri' });
    await waitFor(() => {
      expect(screen.getByRole('status')).toHaveTextContent(/^2026 için henüz hedef yok\.$/);
    });
  });

  it('satırlar klavyeyle iken Tab ile odaklanır, Enter ay ya da çeyrek panelinin adresini açar; yıl satırı seçilemez', async () => {
    mockFetch(yearApi('owner'));
    renderAt('/hedefler');
    const table = await screen.findByRole('table', { name: '2026 hedefleri' });
    const user = userEvent.setup();

    const row = (name: string) =>
      within(table).getByRole('rowheader', { name }).closest('tr') as HTMLElement;
    row('Aralık 2026').focus();
    await user.keyboard('{Enter}');
    expect(window.location.pathname).toBe('/hedefler/2026/ay/12');

    row('4. Çeyrek').focus();
    await user.keyboard('{Enter}');
    expect(window.location.pathname).toBe('/hedefler/2026/ceyrek/4');

    // Sekmeyle gezilen satırlar: 12 ay + 4 çeyrek; yıl satırı sekme sırasında değildir.
    const focusable = within(table)
      .getAllByRole('row')
      .filter((tr) => tr.getAttribute('tabindex') === '0');
    expect(focusable).toHaveLength(16);
    expect(row('2026 yılı')).not.toHaveAttribute('tabindex');
    await user.click(row('2026 yılı'));
    expect(window.location.pathname).toBe('/hedefler/2026/ceyrek/4');
  });
});
