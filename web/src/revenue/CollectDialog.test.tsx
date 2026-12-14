// Spec 0012 — "Tahsil edildi" düğmesi ve Tahsilat kaydet diyaloğu (Req 6, 7, 11, 13; AC-7 yenileme,
// AC-9 iptal, AC-11 diyalog durumları ve klavye; mockup 0012 #tahsilat-*). Kalan tutar, gerçekleşme
// ayı, kısmi ve geçmiş ay bilgisi sahte sunucunun önizlemesinden gelir; önyüz hesap yapmaz.
import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { withOrganization } from '../test/customers';
import { deferred, json, mockFetch, problem, type Handler } from '../test/fetch';
import { freezeClock, renderAt, signIn } from '../test/render';
import {
  DETAIL_001,
  DETAIL_001_PARTIAL,
  LINE_001,
  LINE_001_REMAINDER,
  LINE_004,
  linePage,
  PREVIEW_FULL,
  PREVIEW_PARTIAL,
  PREVIEW_PARTIAL_PAST,
  SUMMARY,
} from '../test/revenue';
import {
  COLLECT_CONFLICT_MESSAGE,
  COLLECT_ERROR_MESSAGE,
  REVERSIBLE_MESSAGE,
  PREVIEW_ERROR_MESSAGE,
} from './CollectDialog';
import { COLLECTED_MESSAGE } from './RevenueLinePanel';
import { FORBIDDEN_MESSAGE } from './useRevenueLines';

const PATH = '/is-ve-gelir-plani';
/** Diyaloğun varsayılan tutarı: satır tutarı, tr-TR biçiminde (sözleşmeye de böyle gider). */
const LINE_001_INPUT = '416.666,83';

interface Recorded {
  method: string;
  path: string;
  search: URLSearchParams;
  body: unknown;
}

/**
 * Gelir planı API sahtesi: satır ayrıntısı (değiştirilebilir), önizleme (varsayılan: tutar satır
 * tutarıysa tam, değilse kısmi) ve tahsilat POST yanıtı.
 */
function collectApi(options: { preview?: Handler; collect?: Handler } = {}) {
  const requests: Recorded[] = [];
  let detail: unknown = DETAIL_001;
  const handler: Handler = async (request) => {
    const url = new URL(request.url);
    const path = url.pathname;
    const body: unknown = request.method === 'GET' ? undefined : await request.clone().json();
    requests.push({ method: request.method, path, search: url.searchParams, body });
    if (request.method === 'POST' && path.endsWith('/collect')) {
      if (options.collect === undefined) return problem(500, 'Hata');
      const response = await options.collect(request);
      if (response.ok) detail = await response.clone().json();
      return response;
    }
    if (path.endsWith('/collect-preview')) {
      if (options.preview !== undefined) return options.preview(request);
      return json(
        200,
        url.searchParams.get('amount') === LINE_001_INPUT ? PREVIEW_FULL : PREVIEW_PARTIAL,
      );
    }
    if (path === '/api/revenue-lines/summary') return json(200, SUMMARY);
    if (path === '/api/revenue-lines') return json(200, linePage([LINE_001, LINE_004]));
    if (path === `/api/revenue-lines/${LINE_001.id}`) return json(200, detail);
    return problem(404, 'Bulunamadı');
  };
  return { handler: withOrganization('finance', handler), requests };
}

function writes(requests: Recorded[]) {
  return requests.filter((r) => r.method !== 'GET');
}

function previews(requests: Recorded[]) {
  return requests
    .filter((r) => r.path.endsWith('/collect-preview'))
    .map((r) => Object.fromEntries(r.search.entries()));
}

function count(requests: Recorded[], path: string) {
  return requests.filter((r) => r.method === 'GET' && r.path === path).length;
}

/** GECİKTİ İŞ-001'in panelini açar ve "Tahsil edildi" ile diyaloğu açar (adım 1). */
async function openDialog(options: { preview?: Handler; collect?: Handler } = {}) {
  const fake = collectApi(options);
  mockFetch(fake.handler);
  renderAt(`${PATH}/${LINE_001.id}`);
  const heading = await screen.findByRole('heading', { level: 3, name: 'İŞ-001 · Kasım 2026' });
  const panel = heading.closest('aside') as HTMLElement;
  const user = userEvent.setup();
  const trigger = within(panel).getByRole('button', { name: 'Tahsil edildi' });
  await user.click(trigger);
  const dialog = await screen.findByRole('dialog', { name: 'Tahsilat kaydet' });
  return { dialog, panel, trigger, user, requests: fake.requests };
}

function amountInput(dialog: HTMLElement) {
  return within(dialog).getByLabelText('Tahsil edilen tutar (zorunlu)');
}

function liveHint(dialog: HTMLElement) {
  return dialog.querySelector('.cs-hint[aria-live="polite"]') as HTMLElement;
}

/** Tutarı yazar, önizlemeyi bekler ve "Devam" ile adım 2'ye geçer. */
async function toStepTwo(
  opened: Awaited<ReturnType<typeof openDialog>>,
  amount?: string,
): Promise<HTMLElement> {
  const { dialog, user, requests } = opened;
  if (amount !== undefined) {
    fireEvent.change(amountInput(dialog), { target: { value: amount } });
    await waitFor(() => {
      expect(previews(requests).at(-1)?.amount).toBe(amount);
    });
  }
  await user.click(within(dialog).getByRole('button', { name: 'Devam' }));
  return within(dialog).findByRole('heading', { description: 'Adım 2/2' });
}

function confirmItems(dialog: HTMLElement) {
  return within(dialog)
    .getAllByRole('listitem')
    .map((item) => item.textContent);
}

describe('Tahsilat kaydet diyaloğu', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('açıldığında iken adım 1 odak tuzaklı diyalogdur: başlık "Adım 1/2" ile okunur ve odakta; satır özeti, tam tutar, bugünkü tarih ve boş not gösterilir', async () => {
    const { dialog, requests } = await openDialog();

    expect(dialog).toHaveAttribute('aria-modal', 'true');
    const heading = within(dialog).getByRole('heading', { name: 'Tahsilat kaydet' });
    expect(heading).toHaveAccessibleDescription('Adım 1/2');
    expect(heading).toHaveFocus();
    expect(dialog).toHaveTextContent(
      'İŞ-001 · Dorukkaya İnşaat A.Ş. · Kasım 2026 · Satır tutarı ₺416.666,83',
    );
    expect(amountInput(dialog)).toHaveValue('416.666,83');
    expect(amountInput(dialog)).toHaveAccessibleDescription(
      'KDV hariç, kuruşlu; varsayılan satırın tamamı',
    );
    expect(within(dialog).getByLabelText('Tahsilat tarihi (zorunlu)')).toHaveValue('2026-12-06');
    const note = within(dialog).getByLabelText('Not (isteğe bağlı)');
    expect(note).toHaveValue('');
    expect(note).toHaveAccessibleDescription('En çok 500 karakter');
    expect(
      within(dialog)
        .getAllByRole('button')
        .map((button) => button.textContent),
    ).toEqual(['Vazgeç', 'Devam']);

    // Tam tutarın önizlemesi sunucudan istenir; kalan bilgisi yoktur.
    await waitFor(() => {
      expect(previews(requests)).toEqual([{ amount: '416.666,83', date: '2026-12-06' }]);
    });
    expect(liveHint(dialog)).toBeEmptyDOMElement();
    expect(writes(requests)).toEqual([]);
  });

  it('kısmi tutar yazıldığında iken kalan sunucunun önizlemesinden "Kalan … aynı dönemde (Kasım 2026) yeni satıra geçer." olarak canlı bölgede duyurulur', async () => {
    const { dialog, requests } = await openDialog();

    fireEvent.change(amountInput(dialog), { target: { value: '250.000,00' } });

    await waitFor(() => {
      expect(liveHint(dialog)).toHaveTextContent(
        'Kalan ₺166.666,83 aynı dönemde (Kasım 2026) yeni satıra geçer.',
      );
    });
    expect(previews(requests).at(-1)).toEqual({ amount: '250.000,00', date: '2026-12-06' });
    expect(liveHint(dialog)).toHaveAttribute('aria-live', 'polite');
  });

  // Review round 1 F-1 (plan A-5): tutar yazıldığı gibi (tr-TR) gider; nokta yalnız binlik ayraçtır,
  // kabul/ret sunucunun (teklif tutarıyla aynı) kuralıdır. Önyüz çevirmez.
  it.each([
    ['1.5', false],
    ['1.50', false],
    ['1.500', true],
    ['0.010', true],
    ['250.000,00', true],
    ['416.666,83', true],
  ])(
    'tutar "%s" yazıldığında iken önizlemeye olduğu gibi gider; sunucu kabul: %s',
    async (input, accepted) => {
      const formatMessage = 'Tutarı 1.250.000,50 biçiminde girin.';
      const { dialog, requests } = await openDialog({
        preview: (request) => {
          const amount = new URL(request.url).searchParams.get('amount');
          return amount === '1.5' || amount === '1.50'
            ? json(400, { title: 'Geçersiz', status: 400, errors: { Amount: [formatMessage] } })
            : json(200, PREVIEW_PARTIAL);
        },
      });
      if (input !== LINE_001_INPUT) {
        fireEvent.change(amountInput(dialog), { target: { value: input } });
      }

      await waitFor(() => {
        expect(previews(requests).at(-1)).toEqual({ amount: input, date: '2026-12-06' });
      });
      if (accepted) {
        await waitFor(() => {
          expect(liveHint(dialog)).toHaveTextContent('Kalan ₺166.666,83');
        });
        expect(dialog).not.toHaveTextContent(formatMessage);
      } else {
        expect(await within(dialog).findByText(formatMessage)).toBeInTheDocument();
        expect(amountInput(dialog)).toHaveAttribute('aria-invalid', 'true');
      }
      expect(writes(requests)).toEqual([]);
    },
  );

  it('tutar art arda değiştiğinde iken son isteğin yanıtı kazanır; geç gelen eski yanıt atılır', async () => {
    const first = deferred();
    const second = deferred();
    const { dialog, requests } = await openDialog({
      preview: (request) => {
        const amount = new URL(request.url).searchParams.get('amount');
        if (amount === '100.000,00') return first.promise;
        if (amount === '250.000,00') return second.promise;
        return json(200, PREVIEW_FULL);
      },
    });
    await waitFor(() => {
      expect(previews(requests)).toHaveLength(1);
    });

    fireEvent.change(amountInput(dialog), { target: { value: '100.000,00' } });
    await waitFor(() => {
      expect(previews(requests).at(-1)?.amount).toBe('100.000,00');
    });
    fireEvent.change(amountInput(dialog), { target: { value: '250.000,00' } });
    await waitFor(() => {
      expect(previews(requests).at(-1)?.amount).toBe('250.000,00');
    });
    second.resolve(json(200, PREVIEW_PARTIAL));
    await waitFor(() => {
      expect(liveHint(dialog)).toHaveTextContent('Kalan ₺166.666,83');
    });
    first.resolve(json(200, { ...PREVIEW_PARTIAL, remaining: '316666.83' }));
    await new Promise((resolve) => setTimeout(resolve, 50));

    expect(liveHint(dialog)).toHaveTextContent('Kalan ₺166.666,83');
    expect(dialog).not.toHaveTextContent('₺316.666,83');
  });

  it('sunucu tutarı ve tarihi reddettiğinde iken mesajlar alanların yanında; "Devam" adım 1\'de kalır ve odak tutar alanına gider', async () => {
    const amountMessage = 'Tahsil edilen tutar satır tutarını (₺416.666,83) aşamaz.';
    const dateMessage = 'Tahsilat tarihi bugünden ileri olamaz.';
    const { dialog, user, requests } = await openDialog({
      preview: (request) =>
        new URL(request.url).searchParams.get('amount') === LINE_001_INPUT
          ? json(200, PREVIEW_FULL)
          : json(400, {
              title: 'Geçersiz',
              status: 400,
              errors: { Amount: [amountMessage], Date: [dateMessage] },
            }),
    });
    fireEvent.change(amountInput(dialog), { target: { value: '500.000,00' } });
    fireEvent.change(within(dialog).getByLabelText('Tahsilat tarihi (zorunlu)'), {
      target: { value: '2026-12-07' },
    });

    await within(dialog).findByText(amountMessage);
    const amount = amountInput(dialog);
    expect(amount).toHaveAttribute('aria-invalid', 'true');
    expect(amount).toHaveAccessibleDescription(
      `KDV hariç, kuruşlu; varsayılan satırın tamamı ${amountMessage}`,
    );
    const date = within(dialog).getByLabelText('Tahsilat tarihi (zorunlu)');
    expect(date).toHaveAttribute('aria-invalid', 'true');
    expect(date).toHaveAccessibleDescription(dateMessage);

    await user.click(within(dialog).getByRole('button', { name: 'Devam' }));

    await waitFor(() => {
      expect(amountInput(dialog)).toHaveFocus();
    });
    expect(within(dialog).getByRole('heading', { name: 'Tahsilat kaydet' })).toBeVisible();
    expect(previews(requests).at(-1)).toEqual({ amount: '500.000,00', date: '2026-12-07' });
    expect(writes(requests)).toEqual([]);
  });

  it('tarih boşken "Devam" iken istek gönderilmez; alanın altında "Tahsilat tarihi zorunludur." gösterilir ve odak tarihe gider', async () => {
    const { dialog, user, requests } = await openDialog();
    await waitFor(() => {
      expect(previews(requests)).toHaveLength(1);
    });
    const date = within(dialog).getByLabelText('Tahsilat tarihi (zorunlu)');
    fireEvent.change(date, { target: { value: '' } });

    await user.click(within(dialog).getByRole('button', { name: 'Devam' }));

    expect(await within(dialog).findByText('Tahsilat tarihi zorunludur.')).toBeInTheDocument();
    expect(date).toHaveAttribute('aria-invalid', 'true');
    expect(date).toHaveAccessibleDescription('Tahsilat tarihi zorunludur.');
    await waitFor(() => {
      expect(date).toHaveFocus();
    });
    expect(within(dialog).getByRole('heading', { name: 'Tahsilat kaydet' })).toBeVisible();
    expect(previews(requests)).toHaveLength(1);
    expect(writes(requests)).toEqual([]);
  });

  // Review round 1 F-9: 403 bağlantı hatası değildir; yetki mesajı gösterilir.
  it('önizleme 403 döndüğünde iken "Bu işlem için yetkiniz yok." gösterilir; bağlantı hatası metni görünmez ve adım 1\'de kalınır', async () => {
    const { dialog, user, requests } = await openDialog({
      preview: () => problem(403, 'Yetkisiz'),
    });

    expect(await within(dialog).findByRole('alert')).toHaveTextContent(FORBIDDEN_MESSAGE);
    await user.click(within(dialog).getByRole('button', { name: 'Devam' }));

    expect(await within(dialog).findByRole('alert')).toHaveTextContent(FORBIDDEN_MESSAGE);
    expect(dialog).not.toHaveTextContent(PREVIEW_ERROR_MESSAGE);
    expect(dialog).not.toHaveTextContent(COLLECT_ERROR_MESSAGE);
    expect(within(dialog).getByRole('heading', { name: 'Tahsilat kaydet' })).toBeVisible();
    expect(writes(requests)).toEqual([]);
  });

  it('tahsilat 403 döndüğünde iken "Bu işlem için yetkiniz yok." gösterilir; bağlantı hatası metni görünmez', async () => {
    const opened = await openDialog({ collect: () => problem(403, 'Yetkisiz') });
    const { dialog, user, requests } = opened;
    await toStepTwo(opened, '250.000,00');

    await user.click(within(dialog).getByRole('button', { name: 'Tahsilatı kaydet' }));

    expect(await within(dialog).findByRole('alert')).toHaveTextContent(FORBIDDEN_MESSAGE);
    expect(dialog).not.toHaveTextContent(COLLECT_ERROR_MESSAGE);
    expect(writes(requests)).toHaveLength(1);
    expect(screen.getByRole('dialog', { name: 'Tahsilat kaydet' })).toBeInTheDocument();
  });

  it('önizleme alınamadığında iken "Devam" adım 1\'de kalır ve "Önizleme alınamadı." uyarısını gösterir', async () => {
    const { dialog, user } = await openDialog({ preview: () => problem(500, 'Hata') });

    await user.click(within(dialog).getByRole('button', { name: 'Devam' }));

    expect(await within(dialog).findByRole('alert')).toHaveTextContent(PREVIEW_ERROR_MESSAGE);
    expect(within(dialog).getByRole('heading', { name: 'Tahsilat kaydet' })).toBeVisible();
  });

  // Supersedes 0012 Req 7 (spec 0013 Req 11): "geri alınamaz" yerine gerekçeyle geri alınabileceği.
  it('tam tutarla "Devam" iken adım 2 başlığı odakta; gerçekleşmeye yazılacak tutar ve ay ile panelden gerekçeyle geri alınabileceği gösterilir', async () => {
    const opened = await openDialog();
    const heading = await toStepTwo(opened);

    expect(heading).toHaveTextContent('Tahsilatı onayla');
    expect(heading).toHaveFocus();
    expect(opened.dialog).toHaveTextContent(
      'İŞ-001 · Dorukkaya İnşaat A.Ş. · Kasım 2026 · Satır tutarı ₺416.666,83',
    );
    expect(confirmItems(opened.dialog)).toEqual([
      'Gerçekleşmeye ₺416.666,83 yazılacak (Aralık 2026).',
      'Yanlış girilirse tahsilat satır panelinden gerekçeyle geri alınabilir.',
    ]);
    expect(REVERSIBLE_MESSAGE).toBe(
      'Yanlış girilirse tahsilat satır panelinden gerekçeyle geri alınabilir.',
    );
    expect(opened.dialog).not.toHaveTextContent('geri alınamaz');
    expect(within(opened.dialog).getByText(REVERSIBLE_MESSAGE)).not.toHaveClass('warn');
    expect(
      within(opened.dialog)
        .getAllByRole('button')
        .map((button) => button.textContent),
    ).toEqual(['Geri', 'Tahsilatı kaydet']);
    expect(
      within(opened.dialog).getByRole('button', { name: 'Tahsilatı kaydet' }),
    ).not.toHaveAttribute('aria-disabled');
  });

  it('kısmi ve geçmiş ay tarihli tahsilatta iken onay kalanın yeni BEKLİYOR satıra geçtiğini ve geçmiş ayın gerçekleşmesinin değiştiğini söyler', async () => {
    const opened = await openDialog({
      preview: (request) =>
        json(
          200,
          new URL(request.url).searchParams.get('date') === '2026-11-28'
            ? PREVIEW_PARTIAL_PAST
            : PREVIEW_PARTIAL,
        ),
    });
    fireEvent.change(within(opened.dialog).getByLabelText('Tahsilat tarihi (zorunlu)'), {
      target: { value: '2026-11-28' },
    });
    await toStepTwo(opened, '250.000,00');

    expect(confirmItems(opened.dialog)).toEqual([
      'Gerçekleşmeye ₺250.000,00 yazılacak (Kasım 2026).',
      'Kalan ₺166.666,83, Kasım 2026 döneminde yeni bir BEKLİYOR satıra geçer.',
      'Tahsilat geçmiş bir aya (Kasım 2026) yazılıyor; o ayın gerçekleşmesi değişir.',
      REVERSIBLE_MESSAGE,
    ]);
    expect(previews(opened.requests).at(-1)).toEqual({ amount: '250.000,00', date: '2026-11-28' });
  });

  it.each([
    ['250000', '250000.00', '₺250.000,00'],
    ['0.010', '10.00', '₺10,00'],
  ])(
    'ayraçsız ya da kısa yazılmış tutar (%s) iken onay sunucunun okuduğu tutarı biçimli gösterir, kullanıcı metnini değil (review round 2 M-1)',
    async (typed, read, shownAmount) => {
      const opened = await openDialog({
        preview: () => json(200, { ...PREVIEW_PARTIAL, amount: read }),
      });
      await toStepTwo(opened, typed);

      expect(confirmItems(opened.dialog)[0]).toBe(
        `Gerçekleşmeye ${shownAmount} yazılacak (Aralık 2026).`,
      );
      expect(opened.dialog).not.toHaveTextContent(`₺${typed}`);
      expect(previews(opened.requests).at(-1)).toEqual({ amount: typed, date: '2026-12-06' });
    },
  );

  it("Geri iken adım 1'e dönülür; tutar, tarih ve not korunur", async () => {
    const opened = await openDialog();
    const { dialog, user } = opened;
    fireEvent.change(within(dialog).getByLabelText('Not (isteğe bağlı)'), {
      target: { value: 'Havale' },
    });
    await toStepTwo(opened, '250.000,00');

    await user.click(within(dialog).getByRole('button', { name: 'Geri' }));

    const heading = within(dialog).getByRole('heading', { name: 'Tahsilat kaydet' });
    expect(heading).toHaveFocus();
    expect(amountInput(dialog)).toHaveValue('250.000,00');
    expect(within(dialog).getByLabelText('Tahsilat tarihi (zorunlu)')).toHaveValue('2026-12-06');
    expect(within(dialog).getByLabelText('Not (isteğe bağlı)')).toHaveValue('Havale');
  });

  it('"Tahsilatı kaydet" iken "Kaydediliyor…" gösterir ve düğmeleri kapatır; başarıda diyalog kapanır, panel "Tahsilat kaydedildi." ve TAHSİL EDİLDİ ayrıntısını gösterir, liste ve kartlar yenilenir', async () => {
    const save = deferred();
    const opened = await openDialog({ collect: () => save.promise });
    const { dialog, user, requests } = opened;
    fireEvent.change(within(dialog).getByLabelText('Not (isteğe bağlı)'), {
      target: { value: 'Müşteri kalanı ay sonunda ödeyecek.' },
    });
    await toStepTwo(opened, '250.000,00');
    const listBefore = count(requests, '/api/revenue-lines');
    const summaryBefore = count(requests, '/api/revenue-lines/summary');

    await user.click(within(dialog).getByRole('button', { name: 'Tahsilatı kaydet' }));

    const saving = within(dialog).getByRole('button', { name: 'Kaydediliyor…' });
    expect(saving).toBeDisabled();
    expect(within(dialog).getByRole('button', { name: 'Geri' })).toBeDisabled();
    expect(dialog).toHaveAttribute('aria-busy', 'true');
    expect(writes(requests)).toEqual([
      {
        method: 'POST',
        path: `/api/revenue-lines/${LINE_001.id}/collect`,
        search: expect.any(URLSearchParams) as unknown,
        body: {
          amount: '250.000,00',
          date: '2026-12-06',
          note: 'Müşteri kalanı ay sonunda ödeyecek.',
          version: 7,
        },
      },
    ]);

    save.resolve(json(200, DETAIL_001_PARTIAL));

    await waitFor(() => {
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    });
    const panel = screen.getByRole('complementary', { name: 'Satır ayrıntısı' });
    expect(within(panel).getByRole('status')).toHaveTextContent(COLLECTED_MESSAGE);
    expect(within(panel).getByRole('status')).toHaveAttribute('aria-live', 'polite');
    expect(within(panel).getByText('TAHSİL EDİLDİ')).toHaveClass('sk-badge-success');
    expect(within(panel).queryByRole('button', { name: 'Tahsil edildi' })).not.toBeInTheDocument();
    expect(panel).toHaveTextContent('Tahsil edildi · ₺250.000,00 (kısmi)');
    expect(panel).toHaveTextContent('Bölündü · kalan ₺166.666,83 yeni satıra (Kasım 2026)');
    expect(
      within(panel).getByRole('heading', { level: 3, name: 'İŞ-001 · Kasım 2026' }),
    ).toHaveFocus();
    await waitFor(() => {
      expect(count(requests, '/api/revenue-lines')).toBe(listBefore + 1);
    });
    expect(count(requests, '/api/revenue-lines/summary')).toBe(summaryBefore + 1);
  });

  it('kısmi tahsilattan sonra iken kalan satır yenilenen listede görünür', async () => {
    let collected = false;
    const fake = collectApi({
      collect: () => {
        collected = true;
        return json(200, DETAIL_001_PARTIAL);
      },
    });
    mockFetch((request) =>
      new URL(request.url).pathname === '/api/revenue-lines' && collected
        ? json(200, linePage([LINE_001_REMAINDER, LINE_004], { organizationTotal: 14 }))
        : fake.handler(request),
    );
    renderAt(`${PATH}/${LINE_001.id}`);
    const user = userEvent.setup();
    await user.click(await screen.findByRole('button', { name: 'Tahsil edildi' }));
    const dialog = await screen.findByRole('dialog', { name: 'Tahsilat kaydet' });
    await toStepTwo(
      { dialog, panel: dialog, trigger: dialog, user, requests: fake.requests },
      '250.000,00',
    );
    await user.click(within(dialog).getByRole('button', { name: 'Tahsilatı kaydet' }));

    expect(await screen.findByText('14 satır · Tüm tutarlar KDV hariç')).toBeInTheDocument();
    const table = screen.getByRole('table', { name: 'Gelir planı satırları' });
    expect(within(table).getByText('₺166.667')).toBeInTheDocument();
  });

  it('kayıt başarısız olduğunda iken "Tahsilat kaydedilemedi…" uyarısı odakta; adım 2\'de kalınır, girdiler korunur ve yeniden denenebilir', async () => {
    let fail = true;
    const opened = await openDialog({
      collect: () => (fail ? problem(500, 'Hata') : json(200, DETAIL_001_PARTIAL)),
    });
    const { dialog, user, requests } = opened;
    await toStepTwo(opened, '250.000,00');

    await user.click(within(dialog).getByRole('button', { name: 'Tahsilatı kaydet' }));

    const alert = await within(dialog).findByRole('alert');
    expect(alert).toHaveTextContent(COLLECT_ERROR_MESSAGE);
    await waitFor(() => {
      expect(alert).toHaveFocus();
    });
    expect(within(dialog).getByRole('heading', { name: 'Tahsilatı onayla' })).toBeVisible();
    expect(confirmItems(dialog)[0]).toBe('Gerçekleşmeye ₺250.000,00 yazılacak (Aralık 2026).');

    fail = false;
    await user.click(within(dialog).getByRole('button', { name: 'Tahsilatı kaydet' }));
    await waitFor(() => {
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    });
    expect(writes(requests)).toHaveLength(2);
  });

  it("sunucu notu reddettiğinde iken adım 1'e dönülür; mesaj notun yanında, odak notta, girdiler korunur", async () => {
    const message = 'Not en fazla 500 karakter olabilir.';
    const opened = await openDialog({
      collect: () => json(400, { title: 'Geçersiz', status: 400, errors: { Note: [message] } }),
    });
    const { dialog, user } = opened;
    const long = 'a'.repeat(501);
    fireEvent.change(within(dialog).getByLabelText('Not (isteğe bağlı)'), {
      target: { value: long },
    });
    await toStepTwo(opened);

    await user.click(within(dialog).getByRole('button', { name: 'Tahsilatı kaydet' }));

    const note = await within(dialog).findByLabelText('Not (isteğe bağlı)');
    await waitFor(() => {
      expect(note).toHaveFocus();
    });
    expect(note).toHaveAttribute('aria-invalid', 'true');
    expect(note).toHaveAccessibleDescription(`En çok 500 karakter ${message}`);
    expect(note).toHaveValue(long);
    expect(amountInput(dialog)).toHaveValue('416.666,83');
  });

  it('satır bu arada değiştiğinde iken çakışma uyarısı ve "Satırı yeniden aç" gösterilir; yeniden açınca diyalog kapanır ve satır sunucudan yüklenir', async () => {
    const opened = await openDialog({
      collect: () =>
        json(409, {
          title: 'Çakışma',
          status: 409,
          code: 'revenue_line.concurrency_conflict',
        }),
    });
    const { dialog, user, requests } = opened;
    await toStepTwo(opened);
    const detailsBefore = count(requests, `/api/revenue-lines/${LINE_001.id}`);

    await user.click(within(dialog).getByRole('button', { name: 'Tahsilatı kaydet' }));

    const alert = await within(dialog).findByRole('alert');
    expect(alert).toHaveTextContent(COLLECT_CONFLICT_MESSAGE);
    expect(within(dialog).getByRole('heading', { name: 'Tahsilat kaydet' })).toHaveFocus();
    expect(
      within(dialog).queryByRole('button', { name: 'Tahsilatı kaydet' }),
    ).not.toBeInTheDocument();

    await user.click(within(alert).getByRole('button', { name: 'Satırı yeniden aç' }));

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(
      await screen.findByRole('heading', { level: 3, name: 'İŞ-001 · Kasım 2026' }),
    ).toBeInTheDocument();
    expect(count(requests, `/api/revenue-lines/${LINE_001.id}`)).toBe(detailsBefore + 1);
    expect(screen.queryByText(COLLECTED_MESSAGE)).not.toBeInTheDocument();
  });

  it('satır bu arada tahsil edildiğinde iken önizleme de çakışma gösterir', async () => {
    const { dialog } = await openDialog({
      preview: () =>
        json(409, { title: 'Çakışma', status: 409, code: 'revenue_line.already_collected' }),
    });

    expect(await within(dialog).findByRole('alert')).toHaveTextContent(COLLECT_CONFLICT_MESSAGE);
  });

  it('satırın işi bu arada kapandığında iken (409 revenue_line.job_closed) önizleme çakışma gösterir, bağlantı hatası değil (spec 0031 Req 13)', async () => {
    const { dialog } = await openDialog({
      preview: () => json(409, { title: 'Çakışma', status: 409, code: 'revenue_line.job_closed' }),
    });

    expect(await within(dialog).findByRole('alert')).toHaveTextContent(COLLECT_CONFLICT_MESSAGE);
  });

  it('Vazgeç ile iken hiçbir şey yazılmaz; odak "Tahsil edildi" düğmesine döner, satır GECİKTİ kalır', async () => {
    const opened = await openDialog();
    const { dialog, panel, trigger, user, requests } = opened;
    await toStepTwo(opened, '250.000,00');
    await user.click(within(dialog).getByRole('button', { name: 'Geri' }));

    await user.click(within(dialog).getByRole('button', { name: 'Vazgeç' }));

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(trigger).toHaveFocus();
    expect(within(panel).getByText('GECİKTİ · 6 g')).toBeInTheDocument();
    expect(writes(requests)).toEqual([]);
  });

  it('Esc tuşunda iken yalnız diyalog kapanır (panel açık kalır), hiçbir şey yazılmaz ve odak "Tahsil edildi" düğmesine döner', async () => {
    const { trigger, user, requests } = await openDialog();

    await user.keyboard('{Escape}');

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(trigger).toHaveFocus();
    expect(window.location.pathname).toBe(`${PATH}/${LINE_001.id}`);
    expect(writes(requests)).toEqual([]);

    // Diyalog kapalıyken Esc paneli kapatır.
    await user.keyboard('{Escape}');
    expect(window.location.pathname).toBe(PATH);
  });

  it('klavyeyle iken baştan sona tamamlanır: Tab diyalog içinde döner, adım değişince odak başlığa gider', async () => {
    const fake = collectApi({ collect: () => json(200, DETAIL_001_PARTIAL) });
    mockFetch(fake.handler);
    renderAt(`${PATH}/${LINE_001.id}`);
    const user = userEvent.setup();
    const trigger = await screen.findByRole('button', { name: 'Tahsil edildi' });
    trigger.focus();
    await user.keyboard('{Enter}');
    const dialog = await screen.findByRole('dialog', { name: 'Tahsilat kaydet' });
    const amount = amountInput(dialog);
    const date = within(dialog).getByLabelText('Tahsilat tarihi (zorunlu)');
    const note = within(dialog).getByLabelText('Not (isteğe bağlı)');
    const cancel = within(dialog).getByRole('button', { name: 'Vazgeç' });
    const next = within(dialog).getByRole('button', { name: 'Devam' });

    // Adım 1: başlık → tutar → tarih → not → Vazgeç → Devam → (başa) tutar; Shift+Tab sondan döner.
    await user.tab();
    expect(amount).toHaveFocus();
    await user.tab();
    expect(date).toHaveFocus();
    await user.tab();
    expect(note).toHaveFocus();
    await user.tab();
    expect(cancel).toHaveFocus();
    await user.tab();
    expect(next).toHaveFocus();
    await user.tab();
    expect(amount).toHaveFocus();
    await user.tab({ shift: true });
    expect(next).toHaveFocus();

    await user.keyboard('{Enter}');

    const heading = await within(dialog).findByRole('heading', { description: 'Adım 2/2' });
    expect(heading).toHaveFocus();
    await user.tab({ shift: true });
    const save = within(dialog).getByRole('button', { name: 'Tahsilatı kaydet' });
    expect(save).toHaveFocus();
    await user.tab();
    expect(within(dialog).getByRole('button', { name: 'Geri' })).toHaveFocus();
    await user.tab();
    expect(save).toHaveFocus();

    await user.keyboard('{Enter}');

    await waitFor(() => {
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    });
    expect(writes(fake.requests).map((r) => r.path)).toEqual([
      `/api/revenue-lines/${LINE_001.id}/collect`,
    ]);
    expect(
      await screen.findByRole('heading', { level: 3, name: 'İŞ-001 · Kasım 2026' }),
    ).toHaveFocus();
  });
});
