// Spec 0015 — hedef paneli (Req 6–9, 11–12). AC-1 kaydet/kaldır ve tablonun yenilenmesi, AC-3
// panelde fark uyarısı, AC-5 geçmiş ay uyarısı ve tarihçe etiketi, AC-9 panelin on durumu, odak ve
// Esc, AC-10 salt okunur roller. Mockup 0015 #hedef-*. Tutar kuralları ve mesajları sahte
// sunucudan gelir (önyüz ayrıştırmaz).
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { withOrganization } from '../test/customers';
import { deferred, json, mockFetch, problem, type Handler } from '../test/fetch';
import { freezeClock, renderAt, signIn } from '../test/render';
import {
  DETAIL_DEC,
  DETAIL_DEC_REMOVED,
  DETAIL_DEC_SAVED,
  DETAIL_JAN,
  DETAIL_NOV,
  DETAIL_Q3,
  DETAIL_Q4,
  YEAR_2026,
} from '../test/targets';
import {
  CONFLICT_MESSAGE,
  EMPTY_HISTORY_MESSAGE,
  PAST_PERIOD_WARNING,
  READ_ONLY_MESSAGE,
  SAVE_ERROR_MESSAGE,
  SAVED_MESSAGE,
} from './TargetPanel';

type Role = 'owner' | 'sales' | 'finance' | 'viewer';

const DETAILS: Record<string, unknown> = {
  '/api/targets/2026/months/12': DETAIL_DEC,
  '/api/targets/2026/months/11': DETAIL_NOV,
  '/api/targets/2026/months/1': DETAIL_JAN,
  '/api/targets/2026/quarters/4': DETAIL_Q4,
  '/api/targets/2026/quarters/3': DETAIL_Q3,
};

/** Yazma istekleri (`PUT`, `DELETE`) `write`'a gider; GET'ler sabit veriden. */
function panelApi(role: Role, write?: Handler, detail?: Handler): Handler {
  return withOrganization(role, (request) => {
    const url = new URL(request.url);
    if (url.pathname === '/api/targets') return json(200, YEAR_2026);
    if (request.method !== 'GET') {
      return write === undefined ? problem(500, 'Beklenmeyen istek') : write(request);
    }
    if (detail !== undefined) return detail(request);
    const found = DETAILS[url.pathname];
    return found === undefined ? problem(404, 'Bulunamadı') : json(200, found);
  });
}

async function openPanel(path: string, role: Role = 'owner', write?: Handler, detail?: Handler) {
  const spy = mockFetch(panelApi(role, write, detail));
  renderAt(path);
  const panel = await screen.findByRole('complementary', { name: 'Hedef ayrıntısı' });
  await waitFor(() => {
    expect(panel).not.toHaveAttribute('aria-busy');
  });
  return { panel, spy };
}

function terms(container: HTMLElement) {
  const dts = within(container)
    .getAllByRole('term')
    .map((dt) => dt.textContent);
  const dds = within(container)
    .getAllByRole('definition')
    .map((dd) => dd.textContent);
  return Object.fromEntries(dts.map((term, index) => [term, dds[index]]));
}

function history(panel: HTMLElement) {
  return within(panel)
    .getAllByRole('listitem')
    .map((item) => item.textContent);
}

function yearRequests(spy: ReturnType<typeof mockFetch>) {
  return spy.mock.calls.filter(([request]) => new URL(request.url).pathname === '/api/targets')
    .length;
}

function row(name: string) {
  const table = screen.getByRole('table', { name: '2026 hedefleri' });
  return within(table).getByRole('rowheader', { name }).closest('tr') as HTMLElement;
}

describe('TargetPanel', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('Sahip ay hedefinde iken dönem başlıkta, odak hedef alanında; gerçekleşmeler, mevcut hedef, "Hedefi kaldır", "Kaydet" ve tarihçe gösterilir', async () => {
    const { panel } = await openPanel('/hedefler/2026/ay/12');

    expect(within(panel).getByRole('heading', { level: 3, name: 'Aralık 2026' })).toBeVisible();
    const input = within(panel).getByRole('textbox', { name: 'Hedef (₺, kuruşsuz)' });
    expect(input).toHaveFocus();
    expect(input).toHaveValue('450.000');
    expect(input).toHaveAccessibleDescription(
      'Tahsil edilen gelir hedefi · boş bırakılamaz; kaldırmak için "Hedefi kaldır"',
    );
    expect(terms(panel)).toEqual({
      'Gerçekleşme 2026': '₺135.000',
      'Gerçekleşme 2025': '₺0',
      'Mevcut hedef': '₺450.000',
    });
    expect(within(panel).getByRole('button', { name: 'Hedefi kaldır' })).not.toHaveClass(
      'sk-btn-primary',
    );
    expect(within(panel).getByRole('button', { name: 'Kaydet' })).toHaveClass('sk-btn-primary');
    expect(within(panel).queryByText(PAST_PERIOD_WARNING)).not.toBeInTheDocument();
    expect(within(panel).getByRole('heading', { level: 4, name: 'Tarihçe' })).toBeVisible();
    expect(history(panel)).toEqual([
      'Hedef konuldu · ₺400.000Selim Boreas · 15.06.2026 10:20',
      '₺400.000 → ₺450.000Selim Boreas · 02.10.2026 09:12',
    ]);
    expect(row('Aralık 2026')).toHaveAttribute('aria-current', 'true');
    expect(row('Aralık 2026')).toHaveClass('is-selected');
  });

  it('geçmiş ayda iken kaydetmeden önce uyarı gösterilir ve tarihçe satırı "Geçmiş ay düzeltmesi" etiketini taşır', async () => {
    const { panel } = await openPanel('/hedefler/2026/ay/11');

    expect(within(panel).getByRole('heading', { level: 3, name: 'Kasım 2026' })).toBeVisible();
    expect(within(panel).getByRole('note')).toHaveTextContent(PAST_PERIOD_WARNING);
    expect(history(panel)).toEqual([
      'Hedef konuldu · ₺450.000Selim Boreas · 15.06.2026 10:20',
      '₺450.000 → ₺400.000Geçmiş ay düzeltmesiSelim Boreas · 05.12.2026 17:48',
    ]);
    expect(within(panel).getByText('Geçmiş ay düzeltmesi')).toHaveClass('tg-tag');
  });

  it('elle çeyrek hedefinde iken ay toplamı, fark uyarısı (canlı), "Elle hedefi kaldır" ve "Elle çeyrek hedefi" tarihçesi gösterilir', async () => {
    const { panel } = await openPanel('/hedefler/2026/ceyrek/4');

    expect(within(panel).getByRole('heading', { level: 3, name: '4. Çeyrek 2026' })).toBeVisible();
    expect(terms(panel)).toEqual({
      'Ay hedefleri toplamı': '₺1.200.000',
      'Gerçekleşme 2026': '₺385.000',
      'Gerçekleşme 2025': '₺0',
      'Elle çeyrek hedefi': '₺1.300.000',
    });
    // VERIFY F-2: sıra mockup'taki gibi.
    expect(Object.keys(terms(panel))).toEqual([
      'Gerçekleşme 2026',
      'Gerçekleşme 2025',
      'Elle çeyrek hedefi',
      'Ay hedefleri toplamı',
    ]);
    const warning = within(panel).getByRole('note');
    expect(warning).toHaveTextContent(
      'Ay hedefleri toplamı ₺1.200.000; elle girilen çeyrek hedefinden ₺100.000 düşük.',
    );
    expect(warning).toHaveAttribute('aria-live', 'polite');
    // VERIFY F-1: uyarı tek satır içi öğedir; metin boşluk normalleştirmesi olmadan da tam cümledir.
    expect(warning.children).toHaveLength(1);
    // Doğrudan metin düğümü yok: sütun düzenli uyarıda her düğüm ayrı satıra düşerdi.
    expect(Array.from(warning.childNodes).map((node) => node.nodeType)).toEqual([
      Node.ELEMENT_NODE,
    ]);
    expect(warning.textContent).toBe(
      'Ay hedefleri toplamı ₺1.200.000; elle girilen çeyrek hedefinden ₺100.000 düşük.',
    );
    const input = within(panel).getByRole('textbox', { name: 'Elle çeyrek hedefi (₺, kuruşsuz)' });
    expect(input).toHaveFocus();
    expect(input).toHaveValue('1.300.000');
    expect(within(panel).getByRole('button', { name: 'Elle hedefi kaldır' })).toBeVisible();
    expect(history(panel)).toEqual([
      'Elle çeyrek hedefi konuldu · ₺1.300.000Selim Boreas · 15.06.2026 10:25',
    ]);
    expect(row('4. Çeyrek')).toHaveAttribute('aria-current', 'true');
  });

  it('elle hedefi kaldırılmış geçmiş çeyrekte iken tarihçe değiştirme ve kaldırmayı "Elle çeyrek hedefi" ile okur; kaldır düğmesi yoktur', async () => {
    const { panel } = await openPanel('/hedefler/2026/ceyrek/3');

    expect(terms(panel)).toMatchObject({ 'Elle çeyrek hedefi': '—' });
    expect(within(panel).queryByRole('button', { name: 'Elle hedefi kaldır' })).toBeNull();
    expect(history(panel)).toEqual([
      'Elle çeyrek hedefi konuldu · ₺900.000Selim Boreas · 15.06.2026 10:25',
      'Elle çeyrek hedefi ₺900.000 → ₺1.000.000Selim Boreas · 01.08.2026 10:00',
      'Elle çeyrek hedefi kaldırıldı · ₺1.000.000 idiGeçmiş ay düzeltmesiSelim Boreas · 02.11.2026 10:00',
    ]);
  });

  it('hedefi ve tarihçesi olmayan ayda iken alan boş, "Hedefi kaldır" yok ve "Bu dönemin hedefi hiç değişmedi." gösterilir', async () => {
    const { panel } = await openPanel('/hedefler/2026/ay/1');

    expect(within(panel).getByRole('heading', { level: 3, name: 'Ocak 2026' })).toBeVisible();
    expect(within(panel).getByRole('textbox', { name: 'Hedef (₺, kuruşsuz)' })).toHaveValue('');
    expect(terms(panel)).toMatchObject({ 'Mevcut hedef': '—' });
    expect(within(panel).queryByRole('button', { name: 'Hedefi kaldır' })).toBeNull();
    expect(within(panel).getByRole('button', { name: 'Kaydet' })).toBeVisible();
    expect(panel).toHaveTextContent(EMPTY_HISTORY_MESSAGE);
    expect(within(panel).queryByRole('list')).toBeNull();
  });

  it('Kaydet tıklandığında iken yazılan metin ve sürüm gönderilir; kaydedilirken alan ve düğmeler kapalı, sonra "Hedef kaydedildi.", tablo yenilenir ve tarihçeye satır eklenir', async () => {
    const pending = deferred();
    const bodies: unknown[] = [];
    const { panel, spy } = await openPanel('/hedefler/2026/ay/12', 'owner', async (request) => {
      bodies.push({
        method: request.method,
        path: new URL(request.url).pathname,
        body: (await request.json()) as unknown,
      });
      return pending.promise;
    });
    const before = yearRequests(spy);
    const user = userEvent.setup();
    const input = within(panel).getByRole('textbox', { name: 'Hedef (₺, kuruşsuz)' });

    await user.clear(input);
    await user.type(input, '500.000');
    await user.click(within(panel).getByRole('button', { name: 'Kaydet' }));

    expect(await within(panel).findByRole('button', { name: 'Kaydediliyor…' })).toBeDisabled();
    expect(input).toBeDisabled();
    expect(within(panel).getByRole('button', { name: 'Hedefi kaldır' })).toBeDisabled();
    expect(bodies).toEqual([
      {
        method: 'PUT',
        path: '/api/targets/2026/months/12',
        body: { amount: '500.000', version: 2 },
      },
    ]);

    pending.resolve(json(200, DETAIL_DEC_SAVED));

    const status = await within(panel).findByText(SAVED_MESSAGE);
    expect(status).toHaveAttribute('role', 'status');
    expect(status).toHaveAttribute('aria-live', 'polite');
    expect(terms(panel)).toMatchObject({ 'Mevcut hedef': '₺500.000' });
    expect(within(panel).getByRole('textbox', { name: 'Hedef (₺, kuruşsuz)' })).toHaveValue(
      '500.000',
    );
    expect(history(panel)).toHaveLength(3);
    expect(history(panel)[2]).toBe('₺450.000 → ₺500.000Selim Boreas · 06.12.2026 09:00');
    await waitFor(() => {
      expect(yearRequests(spy)).toBe(before + 1);
    });
  });

  it('ilk kez konan hedefte iken sürüm gönderilmez', async () => {
    const bodies: unknown[] = [];
    const { panel } = await openPanel('/hedefler/2026/ay/1', 'owner', async (request) => {
      bodies.push(await request.json());
      return json(200, { ...DETAIL_JAN, target: '450000', version: 1 });
    });
    const user = userEvent.setup();

    await user.type(within(panel).getByRole('textbox', { name: 'Hedef (₺, kuruşsuz)' }), '450000');
    await user.keyboard('{Enter}');

    expect(await within(panel).findByText(SAVED_MESSAGE)).toBeVisible();
    expect(bodies).toEqual([{ amount: '450000' }]);
    expect(within(panel).getByRole('textbox', { name: 'Hedef (₺, kuruşsuz)' })).toHaveValue(
      '450.000',
    );
  });

  it('"Hedefi kaldır" tıklandığında iken onay istemeden sürümle DELETE gönderilir; mevcut hedef "—" olur, kaldır düğmesi gider, tablo yenilenir', async () => {
    const requests: string[] = [];
    const { panel, spy } = await openPanel('/hedefler/2026/ay/12', 'owner', (request) => {
      const url = new URL(request.url);
      requests.push(`${request.method} ${url.pathname}${url.search}`);
      return json(200, DETAIL_DEC_REMOVED);
    });
    const before = yearRequests(spy);

    await userEvent.setup().click(within(panel).getByRole('button', { name: 'Hedefi kaldır' }));

    expect(await within(panel).findByText(SAVED_MESSAGE)).toBeVisible();
    expect(requests).toEqual(['DELETE /api/targets/2026/months/12?version=2']);
    expect(terms(panel)).toMatchObject({ 'Mevcut hedef': '—' });
    expect(within(panel).queryByRole('button', { name: 'Hedefi kaldır' })).toBeNull();
    expect(within(panel).getByRole('textbox', { name: 'Hedef (₺, kuruşsuz)' })).toHaveValue('');
    expect(history(panel)[2]).toBe(
      'Hedef kaldırıldı · ₺450.000 idiSelim Boreas · 06.12.2026 09:00',
    );
    await waitFor(() => {
      expect(yearRequests(spy)).toBe(before + 1);
    });
  });

  it('elle çeyrek hedefi kaldırıldığında iken çeyrek uçuna sürümle DELETE gönderilir', async () => {
    const requests: string[] = [];
    const { panel } = await openPanel('/hedefler/2026/ceyrek/4', 'owner', (request) => {
      const url = new URL(request.url);
      requests.push(`${request.method} ${url.pathname}${url.search}`);
      return json(200, { ...DETAIL_Q3, index: 4, pastPeriod: false });
    });

    await userEvent
      .setup()
      .click(within(panel).getByRole('button', { name: 'Elle hedefi kaldır' }));

    expect(await within(panel).findByText(SAVED_MESSAGE)).toBeVisible();
    expect(requests).toEqual(['DELETE /api/targets/2026/quarters/4?version=1']);
  });

  it('sunucu tutarı reddedince iken mesaj alan yanında, alan aria-invalid ve mesaja bağlı; değer korunur, hiçbir şey kaydedilmez', async () => {
    const message = "Hedef 0'dan büyük, kuruşsuz bir tutar olmalı.";
    const { panel, spy } = await openPanel('/hedefler/2026/ay/12', 'owner', () =>
      json(400, { title: 'Doğrulama', status: 400, errors: { amount: [message] } }),
    );
    const before = yearRequests(spy);
    const user = userEvent.setup();
    const input = within(panel).getByRole('textbox', { name: 'Hedef (₺, kuruşsuz)' });

    await user.clear(input);
    await user.type(input, '450.000,50');
    await user.click(within(panel).getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(input).toHaveAttribute('aria-invalid', 'true');
    });
    expect(input).toHaveClass('is-invalid');
    const error = within(panel).getByText(message);
    expect(error).toHaveClass('cs-err');
    expect(input.getAttribute('aria-describedby')?.split(' ')).toContain(error.id);
    expect(input).toHaveValue('450.000,50');
    expect(input).toHaveFocus();
    expect(within(panel).queryByText(SAVED_MESSAGE)).not.toBeInTheDocument();
    expect(terms(panel)).toMatchObject({ 'Mevcut hedef': '₺450.000' });
    expect(yearRequests(spy)).toBe(before);
  });

  it('boş alanla Kaydet iken boş metin gönderilir ve sunucunun mesajı gösterilir', async () => {
    const message = "Hedef 0'dan büyük, kuruşsuz bir tutar olmalı.";
    const bodies: unknown[] = [];
    const { panel } = await openPanel('/hedefler/2026/ay/1', 'owner', async (request) => {
      bodies.push(await request.json());
      return json(400, { title: 'Doğrulama', status: 400, errors: { Amount: [message] } });
    });

    await userEvent.setup().click(within(panel).getByRole('button', { name: 'Kaydet' }));

    expect(await within(panel).findByText(message)).toBeVisible();
    expect(bodies).toEqual([{ amount: '' }]);
  });

  it('bağlantı hatasında iken "Hedef kaydedilemedi…" gösterilir, girilen değer korunur ve düğmeler yeniden açılır', async () => {
    const { panel } = await openPanel('/hedefler/2026/ay/12', 'owner', () => {
      throw new TypeError('Failed to fetch');
    });
    const user = userEvent.setup();
    const input = within(panel).getByRole('textbox', { name: 'Hedef (₺, kuruşsuz)' });

    await user.clear(input);
    await user.type(input, '500.000');
    await user.click(within(panel).getByRole('button', { name: 'Kaydet' }));

    expect(await within(panel).findByRole('alert')).toHaveTextContent(SAVE_ERROR_MESSAGE);
    expect(input).toHaveValue('500.000');
    expect(input).toBeEnabled();
    expect(within(panel).getByRole('button', { name: 'Kaydet' })).toBeEnabled();
    expect(within(panel).queryByText(SAVED_MESSAGE)).not.toBeInTheDocument();
  });

  it('403 yanıtında iken yetki mesajı gösterilir', async () => {
    const { panel } = await openPanel('/hedefler/2026/ay/12', 'owner', () => problem(403, 'Yasak'));

    await userEvent.setup().click(within(panel).getByRole('button', { name: 'Kaydet' }));

    expect(await within(panel).findByRole('alert')).toHaveTextContent(
      'Bu işlem için yetkiniz yok.',
    );
  });

  it('eşzamanlı değişiklikte (409) iken çakışma mesajı ve "Hedefi yeniden aç" gösterilir; yeniden açınca güncel hedef gelir', async () => {
    let current: unknown = DETAIL_DEC;
    const { panel } = await openPanel(
      '/hedefler/2026/ay/12',
      'owner',
      () =>
        json(409, {
          title: 'Çakışma',
          status: 409,
          code: 'target.concurrency_conflict',
        }),
      () => json(200, current),
    );
    const user = userEvent.setup();

    await user.click(within(panel).getByRole('button', { name: 'Kaydet' }));

    const alert = await within(panel).findByRole('alert');
    expect(alert).toHaveTextContent(CONFLICT_MESSAGE);
    expect(within(panel).queryByRole('textbox')).toBeNull();
    expect(within(panel).queryByRole('button', { name: 'Kaydet' })).toBeNull();
    const reopen = within(alert).getByRole('button', { name: 'Hedefi yeniden aç' });
    expect(reopen).toHaveFocus();

    current = DETAIL_DEC_SAVED;
    await user.click(reopen);

    const input = await within(panel).findByRole('textbox', { name: 'Hedef (₺, kuruşsuz)' });
    expect(input).toHaveValue('500.000');
    expect(within(panel).queryByText(CONFLICT_MESSAGE)).not.toBeInTheDocument();
  });

  it.each(['finance', 'sales', 'viewer'] as const)(
    '%s rolünde iken panel, gerçekleşmeler ve tarihçe görünür; alan ve düğmeler yok, "Hedefleri yalnız şirket sahibi değiştirebilir." gösterilir, odak başlıkta',
    async (role) => {
      const { panel } = await openPanel('/hedefler/2026/ay/11', role);

      const heading = within(panel).getByRole('heading', { level: 3, name: 'Kasım 2026' });
      await waitFor(() => {
        expect(heading).toHaveFocus();
      });
      expect(within(panel).queryByRole('textbox')).toBeNull();
      expect(within(panel).queryByRole('button', { name: 'Kaydet' })).toBeNull();
      expect(within(panel).queryByRole('button', { name: 'Hedefi kaldır' })).toBeNull();
      expect(within(panel).queryByText(PAST_PERIOD_WARNING)).not.toBeInTheDocument();
      expect(panel).toHaveTextContent(READ_ONLY_MESSAGE);
      expect(terms(panel)).toMatchObject({ 'Mevcut hedef': '₺400.000' });
      expect(history(panel)).toHaveLength(2);
    },
  );

  it('Esc tuşunda iken panel kapanır, adres yılın tablosuna döner ve odak seçili satıra geçer', async () => {
    const { panel } = await openPanel('/hedefler/2026/ay/12');
    expect(within(panel).getByRole('textbox')).toHaveFocus();

    await userEvent.setup().keyboard('{Escape}');

    expect(window.location.pathname).toBe('/hedefler/2026');
    expect(
      screen.queryByRole('complementary', { name: 'Hedef ayrıntısı' }),
    ).not.toBeInTheDocument();
    expect(row('Aralık 2026')).toHaveFocus();
  });

  it('klavyeyle iken satıra Enter paneli açar, × kapatır ve odak satıra döner', async () => {
    mockFetch(panelApi('owner'));
    renderAt('/hedefler/2026');
    await screen.findByRole('table', { name: '2026 hedefleri' });
    const user = userEvent.setup();

    row('4. Çeyrek').focus();
    await user.keyboard('{Enter}');

    const panel = await screen.findByRole('complementary', { name: 'Hedef ayrıntısı' });
    const input = await within(panel).findByRole('textbox', {
      name: 'Elle çeyrek hedefi (₺, kuruşsuz)',
    });
    expect(input).toHaveFocus();

    await user.click(within(panel).getByRole('button', { name: 'Paneli kapat' }));
    expect(window.location.pathname).toBe('/hedefler/2026');
    expect(row('4. Çeyrek')).toHaveFocus();
  });

  it('yüklenemeyen dönemde iken panelde hata ve "Yeniden dene" gösterilir', async () => {
    let fail = true;
    mockFetch(
      panelApi('owner', undefined, () => (fail ? problem(500, 'Hata') : json(200, DETAIL_DEC))),
    );
    renderAt('/hedefler/2026/ay/12');
    const panel = await screen.findByRole('complementary', { name: 'Hedef ayrıntısı' });
    const alert = await within(panel).findByRole('alert');
    expect(alert).toHaveTextContent('Hedef yüklenemedi.');

    fail = false;
    await userEvent.setup().click(within(alert).getByRole('button', { name: 'Yeniden dene' }));
    expect(await within(panel).findByRole('textbox')).toHaveValue('450.000');
  });
});
