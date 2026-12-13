// Spec 0008 — Sürümler ve eski sürüm görünümü (AC-11, AC-14; mockup 0008 #teklif-surumler,
// #teklif-eski-surum, #teklif-kapali-gonderilmedi, #teklif-salt-okunur-rol).
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { withOrganization } from '../test/customers';
import { json, mockFetch, problem, type Handler } from '../test/fetch';
import {
  GIZEM,
  QUOTE_040_REVISED,
  QUOTE_040_SENT_R1,
  QUOTE_041,
  quotePage,
  REVISION_040_R0,
  REVISION_040_R1,
  REVISION_040_R2_DRAFT,
  SELIM,
  SUMMARY_OPEN,
} from '../test/quotes';
import { freezeClock, renderAt, signIn } from '../test/render';
import { UNSAVED_CHANGES_HINT } from './QuotePanel';

type Role = 'owner' | 'sales' | 'finance' | 'viewer';

const QUOTE_PATH = `/teklif-hatti/teklifler/${QUOTE_040_REVISED.id}`;
const REVISIONS_PATH = `/api/quotes/${QUOTE_040_REVISED.id}/revisions`;

const LOST_WITH_UNSENT = {
  ...QUOTE_040_REVISED,
  status: 'lost',
  closedDate: '2026-12-06',
  lossReason: 'competitor',
  ageDays: undefined,
  draftRevision: undefined,
  version: 8,
};
const UNSENT_R2 = { ...REVISION_040_R2_DRAFT, state: 'unsent' };

/** Teklif API sahtesi: `quote` GET yanıtı, `revisions` sürüm listesi işleyicisi; istekleri kaydeder. */
function versionsApi(role: Role, quote: unknown, revisions: Handler) {
  const requests: { method: string; path: string }[] = [];
  const handler: Handler = (request) => {
    const path = new URL(request.url).pathname;
    requests.push({ method: request.method, path });
    if (request.method !== 'GET') return problem(500, 'Hata');
    if (path === '/api/organizations/current/assignees') return json(200, [GIZEM, SELIM]);
    if (path === '/api/quotes/summary') return json(200, SUMMARY_OPEN);
    if (path === '/api/quotes') return json(200, quotePage([QUOTE_041, QUOTE_040_REVISED]));
    if (path.endsWith('/history')) return json(200, []);
    if (path === REVISIONS_PATH) return revisions(request);
    return path === `/api/quotes/${QUOTE_040_REVISED.id}`
      ? json(200, quote)
      : problem(404, 'Bulunamadı');
  };
  return { handler: withOrganization(role, handler), requests };
}

async function openWithVersions(role: Role, quote: unknown, revisions: unknown[]) {
  const fake = versionsApi(role, quote, () => json(200, revisions));
  mockFetch(fake.handler);
  renderAt(QUOTE_PATH);
  const list = await screen.findByRole('list', { name: 'Sürümler' });
  return { list, requests: fake.requests, user: userEvent.setup() };
}

/** Her sürüm satırı: [düğme metni, rozet metni, rozet sınıfı]. */
function rows(list: HTMLElement) {
  return within(list)
    .getAllByRole('button')
    .map((button) => {
      const badge = button.querySelector('.sk-badge');
      return [button.textContent, badge?.textContent, badge?.getAttribute('class')];
    });
}

function terms(panel: HTMLElement) {
  const dts = within(panel)
    .getAllByRole('term')
    .map((dt) => dt.textContent);
  const dds = within(panel)
    .getAllByRole('definition')
    .map((dd) => dd.textContent);
  return Object.fromEntries(dts.map((term, index) => [term, dds[index]]));
}

describe('QuoteVersions', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it("REVİZYONDA teklifte iken Sürümler R0'dan başlayarak tutar, gönderim tarihi ve durumla listelenir; geçerli sürüm bilgi, taslak uyarı rozetlidir", async () => {
    const { list } = await openWithVersions('sales', QUOTE_040_REVISED, [
      REVISION_040_R0,
      REVISION_040_R1,
      REVISION_040_R2_DRAFT,
    ]);

    expect(rows(list)).toEqual([
      ['R0₺90.000,00 · gönderim 29.11.2026gönderildi', 'gönderildi', 'sk-badge'],
      ['R1₺100.000,00 · gönderim 03.12.2026gönderildi', 'gönderildi', 'sk-badge sk-badge-info'],
      ['R2₺120.000,00 · —taslak', 'taslak', 'sk-badge sk-badge-warning'],
    ]);
    // Liste panelin formunda, Geçmiş'ten önce.
    const form = screen.getByRole('form', { name: 'Teklif' });
    expect(form).toContainElement(list);
    const headings = within(form)
      .getAllByRole('heading', { level: 4 })
      .map((h) => h.textContent);
    expect(headings).toEqual(['Müşteri bağlantısı', 'Sürümler', 'Geçmiş']);
  });

  it('kapalı teklifte iken gönderilmemiş sürüm "gönderilmedi" olarak kalır ve hiçbir sürüm bilgi rozetli değildir', async () => {
    const { list } = await openWithVersions('owner', LOST_WITH_UNSENT, [
      REVISION_040_R0,
      REVISION_040_R1,
      UNSENT_R2,
    ]);

    expect(rows(list)).toEqual([
      ['R0₺90.000,00 · gönderim 29.11.2026gönderildi', 'gönderildi', 'sk-badge'],
      ['R1₺100.000,00 · gönderim 03.12.2026gönderildi', 'gönderildi', 'sk-badge'],
      ['R2₺120.000,00 · —gönderilmedi', 'gönderilmedi', 'sk-badge'],
    ]);
    const panel = screen.getByRole('region', { name: 'Teklif' });
    expect(panel).toContainElement(list);
  });

  it('bir sürüm açıldığında iken salt okunur sürüm görünümü gelir ve odak başlığa gider; "Sürümlere dön" odağı listedeki sürüme döndürür', async () => {
    const { list, user, requests } = await openWithVersions('sales', QUOTE_040_SENT_R1, [
      REVISION_040_R0,
      REVISION_040_R1,
    ]);
    const r0 = within(list).getByRole('button', { name: /^R0/ });

    await user.click(r0);

    const view = screen.getByRole('region', { name: 'Sürüm R0' });
    const heading = within(view).getByRole('heading', {
      level: 3,
      name: 'R0 · Ofis elektrik tesisatı yenileme',
    });
    expect(heading).toHaveFocus();
    expect(view).toHaveTextContent('TKF-2026-040 · gönderildi · salt okunur');
    expect(terms(view)).toEqual({
      Tutar: '₺90.000,00',
      'Gönderim tarihi': '29.11.2026',
      Geçerlilik: '15.12.2026',
      Not: 'Malzeme müşteriden.',
    });
    expect(within(view).queryByRole('textbox')).not.toBeInTheDocument();
    expect(
      within(view)
        .getAllByRole('button')
        .map((button) => button.textContent),
    ).toEqual(['×', '← Sürümlere dön', 'Bu sürümü PDF indir']);
    // Teklif paneli görünümden çıkar; sürüm görünümü ayrı istek atmaz (liste verisi).
    expect(screen.queryByRole('region', { name: 'Teklif' })).not.toBeInTheDocument();
    expect(requests.filter((r) => r.path.startsWith(`${REVISIONS_PATH}/`))).toHaveLength(0);

    await user.click(within(view).getByRole('button', { name: '← Sürümlere dön' }));

    expect(screen.queryByRole('region', { name: 'Sürüm R0' })).not.toBeInTheDocument();
    expect(screen.getByRole('region', { name: 'Teklif' })).toBeVisible();
    expect(
      within(screen.getByRole('list', { name: 'Sürümler' })).getByRole('button', { name: /^R0/ }),
    ).toHaveFocus();
  });

  // Spec 0027 — AC-2, AC-3 (mockup 0027 #teklif-eski-surum).
  it('sürüm görünümünde iken "Bu sürümü PDF indir" o sürümün belgesini ister; gönderilmiş sürümde taslak notu yok, gönderilmemişte var', async () => {
    const pdfRequests: string[] = [];
    const fake = versionsApi('viewer', LOST_WITH_UNSENT, () =>
      json(200, [REVISION_040_R0, REVISION_040_R1, UNSENT_R2]),
    );
    mockFetch((request) => {
      const path = new URL(request.url).pathname;
      if (path.endsWith('/pdf')) {
        pdfRequests.push(path);
        return new Response(new Blob(['%PDF']), {
          status: 200,
          headers: { 'Content-Type': 'application/pdf' },
        });
      }
      return fake.handler(request);
    });
    renderAt(QUOTE_PATH);
    const user = userEvent.setup();
    const list = await screen.findByRole('list', { name: 'Sürümler' });

    await user.click(within(list).getByRole('button', { name: /^R0/ }));
    const r0 = screen.getByRole('region', { name: 'Sürüm R0' });
    expect(r0).not.toHaveTextContent('Taslak filigranlı iner.');
    await user.click(
      within(r0).getByRole('button', { name: "Teklif PDF'ini indir (TKF-2026-040 R0)" }),
    );
    await waitFor(() => {
      expect(pdfRequests).toEqual([`/api/quotes/${QUOTE_040_REVISED.id}/revisions/0/pdf`]);
    });

    await user.click(within(r0).getByRole('button', { name: '← Sürümlere dön' }));
    await user.click(
      within(screen.getByRole('list', { name: 'Sürümler' })).getByRole('button', { name: /^R2/ }),
    );
    const r2 = screen.getByRole('region', { name: 'Sürüm R2' });
    expect(r2).toHaveTextContent('Taslak filigranlı iner.');
  });

  it('klavyeyle iken sürüm Enter ile açılır, "Sürümlere dön" Enter ile listeye döner', async () => {
    const { list, user } = await openWithVersions('sales', QUOTE_040_REVISED, [
      REVISION_040_R0,
      REVISION_040_R1,
      REVISION_040_R2_DRAFT,
    ]);
    const r2 = within(list).getByRole('button', { name: /^R2/ });
    r2.focus();

    await user.keyboard('{Enter}');

    const view = screen.getByRole('region', { name: 'Sürüm R2' });
    expect(
      within(view).getByRole('heading', {
        level: 3,
        name: 'R2 · Ofis elektrik tesisatı yenileme (ek kat)',
      }),
    ).toHaveFocus();
    expect(view).toHaveTextContent('TKF-2026-040 · taslak · salt okunur');
    expect(terms(view)['Gönderim tarihi']).toBe('—');
    await user.tab();
    expect(within(view).getByRole('button', { name: 'Paneli kapat' })).toHaveFocus();
    await user.tab();
    const back = within(view).getByRole('button', { name: '← Sürümlere dön' });
    expect(back).toHaveFocus();

    await user.keyboard('{Enter}');

    expect(
      within(screen.getByRole('list', { name: 'Sürümler' })).getByRole('button', { name: /^R2/ }),
    ).toHaveFocus();
  });

  it('REVİZYONDA formunda kaydedilmemiş değişiklik varken iken bir sürüme bakıp dönmek girilenleri korur', async () => {
    const { list, user } = await openWithVersions('owner', QUOTE_040_REVISED, [
      REVISION_040_R0,
      REVISION_040_R1,
      REVISION_040_R2_DRAFT,
    ]);
    const form = screen.getByRole('form', { name: 'Teklif' });
    await waitFor(() => {
      expect(within(form).getByLabelText('Konu (zorunlu)')).toHaveValue(
        REVISION_040_R2_DRAFT.subject,
      );
    });
    const amount = within(form).getByLabelText('Tutar (₺, KDV hariç) (zorunlu)');
    await user.clear(amount);
    await user.type(amount, '130.000');

    await user.click(within(list).getByRole('button', { name: /^R1/ }));
    await user.click(screen.getByRole('button', { name: '← Sürümlere dön' }));

    const again = screen.getByRole('form', { name: 'Teklif' });
    expect(within(again).getByLabelText('Tutar (₺, KDV hariç) (zorunlu)')).toHaveValue('130.000');
    expect(
      within(again).getByRole('button', { name: 'Revizyonu gönder' }),
    ).toHaveAccessibleDescription(UNSAVED_CHANGES_HINT);
  });

  // Spec 0027 — AC-3, AC-9 (review 1 L-3; mockup 0027 #teklif-panel-taslak, #teklif-panel-kaydedilmemis).
  it('REVİZYONDA formunda iken "PDF indir" açık revizyonu (R2) taslak notuyla indirir; değişiklikte pasif ve ipucuna bağlı, kayıttan sonra etkin', async () => {
    const requests: string[] = [];
    const saved = { ...QUOTE_040_REVISED, version: 8 };
    const fake = versionsApi('owner', QUOTE_040_REVISED, () =>
      json(200, [REVISION_040_R0, REVISION_040_R1, REVISION_040_R2_DRAFT]),
    );
    mockFetch((request) => {
      const path = new URL(request.url).pathname;
      if (path.endsWith('/pdf')) {
        requests.push(path);
        return new Response(new Blob(['%PDF']), {
          status: 200,
          headers: { 'Content-Type': 'application/pdf' },
        });
      }
      if (request.method === 'PUT') return json(200, saved);
      return fake.handler(request);
    });
    renderAt(QUOTE_PATH);
    const user = userEvent.setup();
    await screen.findByRole('list', { name: 'Sürümler' });
    const form = screen.getByRole('form', { name: 'Teklif' });
    await waitFor(() => {
      expect(within(form).getByLabelText('Konu (zorunlu)')).toHaveValue(
        REVISION_040_R2_DRAFT.subject,
      );
    });
    const pdf = () =>
      within(screen.getByRole('form', { name: 'Teklif' })).getByRole('button', {
        name: "Teklif PDF'ini indir (TKF-2026-040 R2)",
      });

    expect(pdf()).toBeEnabled();
    expect(form).toHaveTextContent('Taslak filigranlı iner.');
    await user.click(pdf());
    await waitFor(() => {
      expect(requests).toEqual([`/api/quotes/${QUOTE_040_REVISED.id}/revisions/2/pdf`]);
    });

    const amount = within(form).getByLabelText('Tutar (₺, KDV hariç) (zorunlu)');
    await user.clear(amount);
    await user.type(amount, '130.000');

    expect(pdf()).toBeDisabled();
    expect(pdf()).toHaveAccessibleDescription(UNSAVED_CHANGES_HINT);
    expect(within(form).getAllByText(UNSAVED_CHANGES_HINT)).toHaveLength(1);

    await user.click(within(form).getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(pdf()).toBeEnabled();
    });
    expect(screen.queryByText(UNSAVED_CHANGES_HINT)).not.toBeInTheDocument();
  });

  // B-35 (spec 0027 VERIFY 1 F-3; mockup 0027 #teklif-panel-kaydedilmemis): ipucu "PDF indir"in yanında, tek.
  it('REVİZYONDA formunda kaydedilmemiş değişiklik varken iken "Önce değişiklikleri kaydedin." pasif "PDF indir" düğmesinin satırında bir kez görünür; PDF ve durum eylemleri ona bağlıdır', async () => {
    const { user } = await openWithVersions('owner', QUOTE_040_REVISED, [
      REVISION_040_R0,
      REVISION_040_R1,
      REVISION_040_R2_DRAFT,
    ]);
    const form = screen.getByRole('form', { name: 'Teklif' });
    await waitFor(() => {
      expect(within(form).getByLabelText('Konu (zorunlu)')).toHaveValue(
        REVISION_040_R2_DRAFT.subject,
      );
    });
    const amount = within(form).getByLabelText('Tutar (₺, KDV hariç) (zorunlu)');
    await user.clear(amount);
    await user.type(amount, '130.000');
    const pdf = within(form).getByRole('button', {
      name: "Teklif PDF'ini indir (TKF-2026-040 R2)",
    });

    expect(pdf).toBeDisabled();
    expect(within(form).getAllByText(UNSAVED_CHANGES_HINT)).toHaveLength(1);
    // "Yanında": ipucu PDF düğmesinin satırında (düğmenin üst öğesi) durur, durum eylemlerinin altında değil.
    expect(pdf.parentElement).toContainElement(within(form).getByText(UNSAVED_CHANGES_HINT));
    expect(pdf).toHaveAccessibleDescription(UNSAVED_CHANGES_HINT);
    expect(
      within(form).getByRole('button', { name: 'Revizyonu gönder' }),
    ).toHaveAccessibleDescription(UNSAVED_CHANGES_HINT);
  });

  it.each(['finance', 'viewer'] as const)(
    '%s rolünde iken Sürümler görünür ve açılır; revizyon düğmesi yok',
    async (role) => {
      const { list, user } = await openWithVersions(role, QUOTE_040_REVISED, [
        REVISION_040_R0,
        REVISION_040_R1,
        REVISION_040_R2_DRAFT,
      ]);
      const panel = screen.getByRole('region', { name: 'Teklif' });
      expect(panel).toHaveTextContent('Bu teklifi yalnız görüntüleyebilirsiniz.');
      expect(rows(list).map((row) => row[1])).toEqual(['gönderildi', 'gönderildi', 'taslak']);
      for (const name of ['Revize et', 'Revizyonu gönder', 'Kaybedildi', 'Vazgeçildi', 'Kaydet']) {
        expect(screen.queryByRole('button', { name })).not.toBeInTheDocument();
      }

      await user.click(within(list).getByRole('button', { name: /^R2/ }));
      const view = screen.getByRole('region', { name: 'Sürüm R2' });
      expect(terms(view).Tutar).toBe('₺120.000,00');
      expect(within(view).queryByRole('textbox')).not.toBeInTheDocument();
    },
  );

  it('sürümler yüklenemediğinde iken "Sürümler yüklenemedi." gösterir; "Sürümleri yeniden dene" yeniden ister, panel etkilenmez', async () => {
    let calls = 0;
    const fake = versionsApi('sales', QUOTE_040_SENT_R1, () => {
      calls += 1;
      return calls === 1
        ? problem(500, 'Sunucu hatası')
        : json(200, [REVISION_040_R0, REVISION_040_R1]);
    });
    mockFetch(fake.handler);
    renderAt(QUOTE_PATH);

    const message = await screen.findByText('Sürümler yüklenemedi.');
    expect(message.parentElement).not.toHaveTextContent('500');
    expect(screen.getByRole('button', { name: 'Revize et' })).toBeEnabled();
    const user = userEvent.setup();

    await user.click(screen.getByRole('button', { name: 'Sürümleri yeniden dene' }));

    const list = await screen.findByRole('list', { name: 'Sürümler' });
    expect(within(list).getAllByRole('button')).toHaveLength(2);
    expect(screen.queryByText('Sürümler yüklenemedi.')).not.toBeInTheDocument();
    expect(calls).toBe(2);
  });
});
