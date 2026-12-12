// Spec 0019 Req 4, 6, 8, 9, 11; AC-1 (ekle ve başarı), AC-3 (sil onayı), AC-8 (tekrarı düzenle/bitir),
// AC-11 (panelin durumları, odak ve Esc); mockup 0019 #gider-*.
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { withOrganization } from '../test/customers';
import { deferred, json, mockFetch, problem, type Handler } from '../test/fetch';
import { CATEGORIES, MONTAGE, MONTH_DEC, RENT, RENT_RULE } from '../test/expenses';
import { freezeClock, renderAt, signIn } from '../test/render';

const NEW_ID = 'd0000001-0000-4000-8000-0000000000bb';
const NEW_EXPENSE = {
  id: NEW_ID,
  date: '2026-12-06',
  period: '2026-12',
  categoryId: CATEGORIES[3].id,
  categoryName: CATEGORIES[3].name,
  amount: '18000.00',
  amountWhole: '18000',
  description: 'Sosyal medya kampanyası',
  pastPeriod: false,
  version: 30,
};

interface Recorded {
  method: string;
  path: string;
  body: unknown;
}

function panelApi(onWrite: (request: Request, body: unknown) => Response | Promise<Response>) {
  const writes: Recorded[] = [];
  let saved = false;
  const handler: Handler = withOrganization('finance', async (request) => {
    const url = new URL(request.url);
    if (request.method !== 'GET') {
      const text = await request.text();
      const body: unknown = text === '' ? undefined : JSON.parse(text);
      writes.push({ method: request.method, path: url.pathname + url.search, body });
      const response = await onWrite(request, body);
      if (response.ok) saved = true;
      return response;
    }
    if (url.pathname === '/api/expenses') {
      return json(
        200,
        saved ? { ...MONTH_DEC, expenses: [...MONTH_DEC.expenses, NEW_EXPENSE] } : MONTH_DEC,
      );
    }
    if (url.pathname.startsWith('/api/expense-recurrences/')) return json(200, RENT_RULE);
    return problem(404, 'Bulunamadı');
  });
  return { handler, writes };
}

async function openNew() {
  renderAt('/giderler/2026-12/yeni');
  return screen.findByRole('complementary', { name: 'Gider ayrıntısı' });
}

describe('ExpensePanel', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('yeni gider kaydedilince iken alanlar olduğu gibi gönderilir ve "Gider kaydedildi." görünür', async () => {
    const { handler, writes } = panelApi(() => json(201, NEW_EXPENSE));
    mockFetch(handler);
    const panel = await openNew();
    expect(within(panel).getByRole('heading', { name: 'Yeni gider' })).toBeVisible();
    const date = within(panel).getByLabelText('Tarih');
    expect(date).toHaveValue('06.12.2026');
    expect(date).toHaveFocus();
    const user = userEvent.setup();

    await user.selectOptions(within(panel).getByLabelText('Kategori'), 'Pazarlama');
    await user.type(within(panel).getByLabelText('Tutar (₺)'), '18.000');
    await user.type(within(panel).getByLabelText(/Açıklama/), 'Sosyal medya kampanyası');
    await user.click(within(panel).getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByText('Gider kaydedildi.')).toBeVisible();
    expect(writes).toEqual([
      {
        method: 'POST',
        path: '/api/expenses',
        body: {
          date: '2026-12-06',
          categoryId: CATEGORIES[3].id,
          amount: '18.000',
          description: 'Sosyal medya kampanyası',
          repeatMonthly: false,
        },
      },
    ]);
    await waitFor(() => {
      expect(window.location.pathname).toBe(`/giderler/2026-12/${NEW_ID}`);
    });
    expect(screen.getByRole('heading', { name: 'Gider · 06.12.2026' })).toBeVisible();
    expect(screen.getByText('Gider kaydedildi.')).toBeVisible();
  });

  it('tekrarlı yeni gider iken "Her ay tekrarla" ve bitiş ayı gönderilir', async () => {
    const { handler, writes } = panelApi(() =>
      json(201, { ...NEW_EXPENSE, recurrenceId: RENT_RULE.id }),
    );
    mockFetch(handler);
    const panel = await openNew();
    const user = userEvent.setup();
    await user.selectOptions(within(panel).getByLabelText('Kategori'), 'Ofis ve operasyon');
    await user.type(within(panel).getByLabelText('Tutar (₺)'), '4.500');
    await user.click(within(panel).getByLabelText('Her ay tekrarla'));
    const end = within(panel).getByLabelText(/Bitiş ayı/);
    expect(within(end).getAllByRole('option')[0]).toHaveTextContent('Bitiş yok');
    await user.selectOptions(end, '2027-06');
    await user.click(within(panel).getByRole('button', { name: 'Kaydet' }));

    await screen.findByText('Gider kaydedildi.');
    expect(writes[0]?.body).toMatchObject({
      repeatMonthly: true,
      endPeriod: '2027-06',
      amount: '4.500',
    });
  });

  it('sunucu alanları reddedince iken mesajlar alan yanında, girilen değerler korunur', async () => {
    const { handler } = panelApi(() =>
      json(400, {
        title: 'İstek geçersiz.',
        status: 400,
        code: 'request.validation_failed',
        errors: {
          date: ['Tarih seçin.'],
          categoryId: ['Kategori seçin.'],
          amount: ["Tutar 0'dan büyük, en çok iki ondalıklı bir tutar olmalı."],
        },
      }),
    );
    mockFetch(handler);
    const panel = await openNew();
    const user = userEvent.setup();
    await user.clear(within(panel).getByLabelText('Tarih'));
    await user.type(within(panel).getByLabelText('Tutar (₺)'), '12.500,505');
    await user.click(within(panel).getByRole('button', { name: 'Kaydet' }));

    const amount = within(panel).getByLabelText('Tutar (₺)');
    await waitFor(() => {
      expect(amount).toHaveAttribute('aria-invalid', 'true');
    });
    expect(amount).toHaveAccessibleDescription(
      "Tutar 0'dan büyük, en çok iki ondalıklı bir tutar olmalı.",
    );
    expect(within(panel).getByLabelText('Tarih')).toHaveAccessibleDescription('Tarih seçin.');
    expect(within(panel).getByLabelText('Kategori')).toHaveAccessibleDescription('Kategori seçin.');
    expect(amount).toHaveValue('12.500,505');
  });

  it('kaydedilirken iken "Kaydediliyor…" ve alanlar kapalı; hata olunca mesaj ve değerler korunur', async () => {
    const pending = deferred();
    const { handler } = panelApi(() => pending.promise);
    mockFetch(handler);
    const panel = await openNew();
    const user = userEvent.setup();
    await user.type(within(panel).getByLabelText('Tutar (₺)'), '18.000');
    await user.click(within(panel).getByRole('button', { name: 'Kaydet' }));

    expect(within(panel).getByRole('button', { name: 'Kaydediliyor…' })).toBeDisabled();
    expect(within(panel).getByLabelText('Tutar (₺)')).toBeDisabled();
    pending.resolve(problem(500, 'Hata'));
    expect(
      await screen.findByText('Gider kaydedilemedi. Bağlantınızı kontrol edip tekrar deneyin.'),
    ).toBeVisible();
    expect(within(panel).getByLabelText('Tutar (₺)')).toHaveValue('18.000');
  });

  it('geçmiş ay tarihi girilince iken uyarı gösterilir', async () => {
    const { handler } = panelApi(() => json(201, NEW_EXPENSE));
    mockFetch(handler);
    const panel = await openNew();
    expect(within(panel).queryByRole('note')).not.toBeInTheDocument();
    const user = userEvent.setup();
    await user.clear(within(panel).getByLabelText('Tarih'));
    await user.type(within(panel).getByLabelText('Tarih'), '27.11.2026');
    expect(within(panel).getByRole('note')).toHaveTextContent(
      'Geçmiş bir ayın giderini değiştiriyorsunuz. Değişiklik geçmiş ay düzeltmesi olarak kaydedilir.',
    );
  });

  it('çakışmada iken mesaj ve "Gideri yeniden aç" gösterilir; yeniden açınca alanlar sunucudan gelir', async () => {
    const { handler } = panelApi(() =>
      json(409, {
        title: 'Bu gider siz düzenlerken değişti. Değişiklik kaydedilmedi.',
        status: 409,
        code: 'expense.concurrency_conflict',
      }),
    );
    mockFetch(handler);
    renderAt(`/giderler/2026-12/${MONTAGE.id}`);
    const panel = await screen.findByRole('complementary', { name: 'Gider ayrıntısı' });
    const user = userEvent.setup();
    const amount = within(panel).getByLabelText('Tutar (₺)');
    expect(amount).toHaveValue('92.000,00');
    await user.clear(amount);
    await user.type(amount, '95.000');
    await user.click(within(panel).getByRole('button', { name: 'Kaydet' }));

    expect(
      await screen.findByText('Bu gider siz düzenlerken değişti. Değişiklik kaydedilmedi.'),
    ).toBeVisible();
    await user.click(screen.getByRole('button', { name: 'Gideri yeniden aç' }));
    await waitFor(() => {
      expect(screen.getByLabelText('Tutar (₺)')).toHaveValue('92.000,00');
    });
  });

  it('sil iken onay ister; onaylanınca silme isteği sürümle gider ve panel kapanır', async () => {
    const { handler, writes } = panelApi(() => new Response(null, { status: 204 }));
    mockFetch(handler);
    renderAt(`/giderler/2026-12/${MONTAGE.id}`);
    const panel = await screen.findByRole('complementary', { name: 'Gider ayrıntısı' });
    const user = userEvent.setup();

    await user.click(within(panel).getByRole('button', { name: 'Sil' }));
    const dialog = screen.getByRole('alertdialog', { name: 'Bu gider silinsin mi?' });
    expect(within(dialog).getByText('Silinen gider geri getirilemez.')).toBeVisible();
    // Odak onay penceresinde; Esc önce pencereyi kapatır, panel açık kalır.
    expect(within(dialog).getByRole('button', { name: 'Vazgeç' })).toHaveFocus();
    await user.keyboard('{Escape}');
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument();
    expect(screen.getByRole('complementary', { name: 'Gider ayrıntısı' })).toBeVisible();
    expect(within(panel).getByRole('button', { name: 'Sil' })).toHaveFocus();

    // Vazgeç de pencereyi kapatır, odak "Sil"e döner, istek gitmez.
    await user.click(within(panel).getByRole('button', { name: 'Sil' }));
    await user.click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Vazgeç' }),
    );
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument();
    expect(within(panel).getByRole('button', { name: 'Sil' })).toHaveFocus();
    expect(writes).toEqual([]);

    await user.click(within(panel).getByRole('button', { name: 'Sil' }));
    await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Sil' }));
    await waitFor(() => {
      expect(window.location.pathname).toBe('/giderler/2026-12');
    });
    expect(writes).toEqual([
      { method: 'DELETE', path: `/api/expenses/${MONTAGE.id}?version=13`, body: undefined },
    ]);
  });

  it('tekrarlı giderde iken kural özeti; "Tekrarı düzenle" ve "Tekrarı bitir" istek gönderir', async () => {
    const { handler, writes } = panelApi((request) =>
      json(
        200,
        request.url.endsWith('/end')
          ? { ...RENT_RULE, endPeriod: '2026-12' }
          : { ...RENT_RULE, amount: '48000.00' },
      ),
    );
    mockFetch(handler);
    renderAt(`/giderler/2026-12/${RENT.id}`);
    const panel = await screen.findByRole('complementary', { name: 'Gider ayrıntısı' });
    expect(
      await within(panel).findByText(/Tekrarlı · Her ay · Ocak 2026'dan · bitiş yok/),
    ).toBeVisible();
    const user = userEvent.setup();

    await user.click(within(panel).getByRole('button', { name: 'Tekrarı düzenle' }));
    expect(
      within(panel).getByRole('heading', { name: 'Tekrarı düzenle · Ofis kirası' }),
    ).toBeVisible();
    const form = within(panel).getByRole('form', { name: 'Tekrarı düzenle' });
    expect(
      within(form).getByText(
        'Değişiklik yalnız henüz onaylanmamış önerilere uygulanır; onaylanmış giderler değişmez.',
      ),
    ).toBeVisible();
    const amount = within(form).getByLabelText('Tutar (₺)');
    await user.clear(amount);
    await user.type(amount, '48.000');
    await user.click(within(form).getByRole('button', { name: 'Tekrarı kaydet' }));
    await waitFor(() => {
      expect(writes[0]).toMatchObject({
        method: 'PUT',
        path: `/api/expense-recurrences/${RENT_RULE.id}`,
        body: { amount: '48.000', version: 21 },
      });
    });

    const reopened = await screen.findByRole('complementary', { name: 'Gider ayrıntısı' });
    await user.click(await within(reopened).findByRole('button', { name: 'Tekrarı bitir' }));
    await waitFor(() => {
      expect(writes[1]).toMatchObject({
        method: 'POST',
        path: `/api/expense-recurrences/${RENT_RULE.id}/end`,
        body: { period: '2026-12', version: 21 },
      });
    });
  });

  it('Esc iken panel kapanır ve odak seçili satıra döner', async () => {
    const { handler } = panelApi(() => json(200, {}));
    mockFetch(handler);
    renderAt(`/giderler/2026-12/${MONTAGE.id}`);
    await screen.findByRole('complementary', { name: 'Gider ayrıntısı' });
    const row = within(screen.getByRole('table', { name: 'Aralık 2026 giderleri' }))
      .getByText('Saha montaj ekibi')
      .closest('tr');
    expect(row).toHaveAttribute('aria-current', 'true');

    await userEvent.setup().keyboard('{Escape}');
    await waitFor(() => {
      expect(window.location.pathname).toBe('/giderler/2026-12');
    });
    expect(row).toHaveFocus();
  });
  it('satır Tab ve Enter ile seçilince iken panel açılır, odak Tarih alanında ve istek gitmez (VERIFY F-1)', async () => {
    const { handler, writes } = panelApi(() => json(200, MONTAGE));
    mockFetch(handler);
    renderAt('/giderler/2026-12');
    const table = await screen.findByRole('table', { name: 'Aralık 2026 giderleri' });
    const row = within(table).getByText('Saha montaj ekibi').closest('tr');
    row?.focus();
    expect(row).toHaveFocus();

    await userEvent.setup().keyboard('{Enter}');
    const panel = await screen.findByRole('complementary', { name: 'Gider ayrıntısı' });
    expect(window.location.pathname).toBe(`/giderler/2026-12/${MONTAGE.id}`);
    expect(within(panel).getByLabelText('Tarih')).toHaveFocus();
    expect(screen.queryByText('Gider kaydedildi.')).not.toBeInTheDocument();
    expect(writes).toEqual([]);
  });

  it('geçmiş aya ait mevcut gider açılınca iken uyarı baştan görünür; bu aya taşınsa da kalır (VERIFY F-5)', async () => {
    const november = { ...MONTAGE, date: '2026-11-27', period: '2026-11', pastPeriod: true };
    mockFetch(
      withOrganization('finance', (request) => {
        const url = new URL(request.url);
        if (url.pathname === '/api/expenses') {
          return json(200, {
            ...MONTH_DEC,
            period: '2026-11',
            expenses: [november],
            suggestions: [],
          });
        }
        return problem(404, 'Bulunamadı');
      }),
    );
    renderAt(`/giderler/2026-11/${MONTAGE.id}`);
    const panel = await screen.findByRole('complementary', { name: 'Gider ayrıntısı' });
    const warning =
      'Geçmiş bir ayın giderini değiştiriyorsunuz. Değişiklik geçmiş ay düzeltmesi olarak kaydedilir.';
    expect(within(panel).getByRole('note')).toHaveTextContent(warning);
    const user = userEvent.setup();
    await user.clear(within(panel).getByLabelText('Tarih'));
    await user.type(within(panel).getByLabelText('Tarih'), '02.12.2026');
    expect(within(panel).getByRole('note')).toHaveTextContent(warning);
  });
});
