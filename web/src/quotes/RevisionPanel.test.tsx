// Spec 0008 — "Revize et" + onay, REVİZYONDA paneli, "Revizyonu gönder" (AC-3, AC-14; mockup 0008
// #teklif-gonderildi-revize, #teklif-revize-onay, #teklif-revizyonda, #teklif-revizyon-*).
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { withOrganization } from '../test/customers';
import { deferred, json, mockFetch, problem, type Handler } from '../test/fetch';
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
import { REVISION_SAVE_ERROR_MESSAGE, UNSAVED_CHANGES_HINT } from './QuotePanel';
import { genitive, TRANSITION_CONFLICT_MESSAGE } from './QuoteTransitions';

type Role = 'owner' | 'sales' | 'finance' | 'viewer';

const LIST_PATH = '/teklif-hatti/teklifler';
const QUOTE_PATH = `${LIST_PATH}/${QUOTE_040_REVISED.id}`;

interface Recorded {
  method: string;
  path: string;
  body: unknown;
}

/**
 * Teklif API sahtesi: `quote` GET yanıtı ve `revisions` sürüm listesi (değiştirilebilir), `save`
 * PUT yanıtı, `transition` POST yanıtı. Başarılı yazmada güncel teklif ve sürümler `after` ile değişir.
 */
function revisionApi(
  role: Role,
  options: {
    quote: () => unknown;
    revisions: () => unknown[];
    save?: Handler;
    transition?: Handler;
  },
) {
  const requests: Recorded[] = [];
  const handler: Handler = async (request) => {
    const url = new URL(request.url);
    const path = url.pathname;
    const body: unknown = request.method === 'GET' ? undefined : await request.clone().json();
    requests.push({ method: request.method, path, body });
    if (request.method === 'POST' && path.endsWith('/transitions')) {
      return options.transition !== undefined ? options.transition(request) : problem(500, 'Hata');
    }
    if (request.method === 'PUT') {
      return options.save !== undefined ? options.save(request) : problem(500, 'Hata');
    }
    if (path === '/api/organizations/current/assignees') return json(200, [GIZEM, SELIM]);
    if (path === '/api/quotes/summary') return json(200, SUMMARY_OPEN);
    if (path === '/api/quotes') return json(200, quotePage([QUOTE_041, QUOTE_040_REVISED]));
    if (path.endsWith('/history')) return json(200, []);
    if (path === `/api/quotes/${QUOTE_040_REVISED.id}/revisions`) {
      return json(200, options.revisions());
    }
    return path === `/api/quotes/${QUOTE_040_REVISED.id}`
      ? json(200, options.quote())
      : problem(404, 'Bulunamadı');
  };
  return { handler: withOrganization(role, handler), requests };
}

function writes(requests: Recorded[]) {
  return requests.filter((r) => r.method !== 'GET');
}

function transitions(requests: Recorded[]) {
  return requests.filter((r) => r.method === 'POST' && r.path.endsWith('/transitions'));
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

const SENT_REVISIONS = [REVISION_040_R0, REVISION_040_R1];
const REVISED_REVISIONS = [REVISION_040_R0, REVISION_040_R1, REVISION_040_R2_DRAFT];

/** REVİZYONDA teklifi açar; panel formu ve taslak değerleri gelene kadar bekler. */
async function openRevised(
  role: 'owner' | 'sales',
  options: { save?: Handler; transition?: Handler } = {},
) {
  let quote: unknown = QUOTE_040_REVISED;
  let revisions: unknown[] = REVISED_REVISIONS;
  const fake = revisionApi(role, {
    quote: () => quote,
    revisions: () => revisions,
    ...(options.save === undefined ? {} : { save: options.save }),
    ...(options.transition === undefined
      ? {}
      : {
          transition: async (request) => {
            const response = await (options.transition as Handler)(request);
            if (response.ok) {
              quote = await response.clone().json();
              revisions = [REVISION_040_R0, REVISION_040_R1, { ...REVISION_040_R2_DRAFT }];
            }
            return response;
          },
        }),
  });
  mockFetch(fake.handler);
  renderAt(QUOTE_PATH);
  const form = await screen.findByRole('form', { name: 'Teklif' });
  await waitFor(() => {
    expect(within(form).getByLabelText('Konu (zorunlu)')).toHaveValue(
      REVISION_040_R2_DRAFT.subject,
    );
  });
  return { form, requests: fake.requests, user: userEvent.setup() };
}

function actionButtons(form: HTMLElement) {
  const actions = within(form).getByRole('button', { name: 'Kaydet' }).parentElement as HTMLElement;
  return within(actions)
    .getAllByRole('button')
    .map((button) => button.textContent);
}

const SAVED = {
  ...QUOTE_040_REVISED,
  draftRevision: { revision: 'R2', amount: '125000.00', amountWhole: '125000' },
  version: 8,
};

describe('Revizyon paneli', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('GÖNDERİLDİ teklifte (R1) iken "Kazanıldı" birincil, "Revize et" normal düğme, gönderim tarihi sürümle ve yaş ilk gönderimle gösterilir', async () => {
    mockFetch(
      revisionApi('sales', { quote: () => QUOTE_040_SENT_R1, revisions: () => SENT_REVISIONS })
        .handler,
    );
    renderAt(QUOTE_PATH);

    const heading = await screen.findByRole('heading', {
      level: 3,
      name: QUOTE_040_SENT_R1.subject,
    });
    const panel = heading.closest('section') as HTMLElement;
    expect(panel).toHaveTextContent('TKF-2026-040 · R1 · GÖNDERİLDİ');
    await waitFor(() => {
      expect(terms(panel)).toEqual({
        Müşteri: 'Çınar Mimarlık',
        Tutar: '₺100.000,00',
        'Teklif tarihi': '29.11.2026',
        'Gönderim tarihi': '03.12.2026 (R1)',
        Yaş: '7 gün (ilk gönderim 29.11.2026)',
        Sorumlu: 'Selim Boreas',
      });
    });
    const revise = within(panel).getByRole('button', { name: 'Revize et' });
    // Supersedes 0008 AC-14 birincil düğme seçimi (spec 0011 mockup; plan 0011 A-3).
    expect(revise).toHaveClass('sk-btn');
    expect(revise).not.toHaveClass('sk-btn-primary');
    expect(within(panel).getByRole('button', { name: 'Kazanıldı' })).toHaveClass(
      'sk-btn sk-btn-primary',
    );
    const actions = revise.parentElement as HTMLElement;
    expect(
      within(actions)
        .getAllByRole('button')
        .map((button) => button.textContent),
    ).toEqual(['Kazanıldı', 'Revize et', 'Kaybedildi', 'Vazgeçildi']);
  });

  it('"Revize et" tıklandığında iken onay diyaloğu R2\'nin açılacağını ve R1\'in tutarının geçerli kalacağını söyler; Esc kapatır ve odak düğmeye döner', async () => {
    const fake = revisionApi('owner', {
      quote: () => QUOTE_040_SENT_R1,
      revisions: () => SENT_REVISIONS,
    });
    mockFetch(fake.handler);
    renderAt(QUOTE_PATH);
    const revise = await screen.findByRole('button', { name: 'Revize et' });
    const user = userEvent.setup();

    await user.click(revise);
    const dialog = await screen.findByRole('dialog', { name: 'Teklifi revize et' });
    expect(dialog).toHaveAttribute('aria-modal', 'true');
    expect(dialog).toHaveTextContent(
      "R2 açılır ve düzenlenebilir. Gönderilene kadar müşteriye giden tutar R1'in tutarıdır.",
    );
    expect(dialog).toHaveTextContent('Revizyon iptal edilemez; gönderilir ya da teklif kapatılır.');
    // Tarih sorulmaz; odak onay düğmesinde.
    expect(within(dialog).queryByLabelText(/tarih/)).not.toBeInTheDocument();
    const confirm = within(dialog).getByRole('button', { name: 'Revize et' });
    expect(confirm).toHaveFocus();
    // Odak tuzağı: İptal'den Tab onay düğmesine, onaydan Shift+Tab İptal'e.
    await user.tab();
    expect(within(dialog).getByRole('button', { name: 'İptal' })).toHaveFocus();
    await user.tab();
    expect(confirm).toHaveFocus();
    await user.tab({ shift: true });
    expect(within(dialog).getByRole('button', { name: 'İptal' })).toHaveFocus();

    await user.keyboard('{Escape}');
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(revise).toHaveFocus();
    expect(
      screen.getByRole('heading', { level: 3, name: QUOTE_040_SENT_R1.subject }),
    ).toBeVisible();
    expect(writes(fake.requests)).toHaveLength(0);
  });

  it('revize onaylandığında iken bugünü ve sürümü gönderir, paneli REVİZYONDA olarak açar, liste ve özeti yeniler', async () => {
    let quote: unknown = QUOTE_040_SENT_R1;
    let revisions: unknown[] = SENT_REVISIONS;
    const fake = revisionApi('sales', {
      quote: () => quote,
      revisions: () => revisions,
      transition: () => {
        quote = QUOTE_040_REVISED;
        revisions = [
          REVISION_040_R0,
          REVISION_040_R1,
          { ...REVISION_040_R1, revision: 'R2', sentDate: undefined, state: 'draft' },
        ];
        return json(200, QUOTE_040_REVISED);
      },
    });
    mockFetch(fake.handler);
    renderAt(QUOTE_PATH);
    const user = userEvent.setup();
    await user.click(await screen.findByRole('button', { name: 'Revize et' }));
    const dialog = await screen.findByRole('dialog', { name: 'Teklifi revize et' });
    const listLoads = fake.requests.filter((r) => r.path === '/api/quotes').length;
    const summaryLoads = fake.requests.filter((r) => r.path === '/api/quotes/summary').length;

    await user.click(within(dialog).getByRole('button', { name: 'Revize et' }));

    const form = await screen.findByRole('form', { name: 'Teklif' });
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(writes(fake.requests).map((r) => [r.path, r.body])).toEqual([
      [
        `/api/quotes/${QUOTE_040_REVISED.id}/transitions`,
        { target: 'revised', date: '2026-12-06', version: QUOTE_040_SENT_R1.version },
      ],
    ]);
    expect(form).toHaveTextContent('TKF-2026-040 · R2 taslak · REVİZYONDA');
    // Yeni taslak R1'in kopyası: değerler son gönderilmiş sürümden.
    expect(within(form).getByLabelText('Tutar (₺, KDV hariç) (zorunlu)')).toHaveValue('100.000,00');
    expect(
      screen.getByRole('heading', { level: 3, name: QUOTE_040_REVISED.subject }),
    ).toHaveFocus();
    await waitFor(() => {
      expect(fake.requests.filter((r) => r.path === '/api/quotes').length).toBeGreaterThan(
        listLoads,
      );
    });
    expect(fake.requests.filter((r) => r.path === '/api/quotes/summary').length).toBeGreaterThan(
      summaryLoads,
    );
  });

  it('REVİZYONDA teklifte iken teklif alanları salt okunur, sürüm alanları taslaktan düzenlenebilir; Kaydet, "Revizyonu gönder", "Kaybedildi", "Vazgeçildi" verir', async () => {
    const { form } = await openRevised('sales');

    expect(form).toHaveTextContent('TKF-2026-040 · R2 taslak · REVİZYONDA');
    expect(within(form).getByText('REVİZYONDA')).toHaveClass('sk-badge sk-badge-warning');
    expect(terms(form)).toEqual({
      Müşteri: 'Çınar Mimarlık',
      'Teklif tarihi': '29.11.2026',
      Sorumlu: 'Selim Boreas',
      'Geçerli tutar': '₺100.000,00 (R1)',
    });
    expect(within(form).getByLabelText('Konu (zorunlu)')).toHaveValue(
      'Ofis elektrik tesisatı yenileme (ek kat)',
    );
    const amount = within(form).getByLabelText('Tutar (₺, KDV hariç) (zorunlu)');
    expect(amount).toHaveValue('120.000,00');
    expect(amount).toHaveAccessibleDescription('Örnek: 1.250.000,50');
    expect(within(form).getByLabelText('Geçerlilik tarihi')).toHaveValue('2026-12-31');
    expect(within(form).getByLabelText('Not')).toHaveValue('Ek kablo tavası dahil.');
    // Müşteri, sorumlu ve teklif tarihi alan olarak yok (spec 0008 Req 2).
    expect(within(form).queryByLabelText(/Müşteri/)).not.toBeInTheDocument();
    expect(within(form).queryByLabelText(/Sorumlu/)).not.toBeInTheDocument();
    expect(within(form).queryByLabelText(/Teklif tarihi/)).not.toBeInTheDocument();
    expect(within(form).queryByRole('combobox')).not.toBeInTheDocument();
    expect(actionButtons(form)).toEqual([
      'Kaydet',
      'Kazanıldı',
      'Revizyonu gönder',
      'Kaybedildi',
      'Vazgeçildi',
    ]);
    expect(within(form).getByRole('button', { name: 'Kaydet' })).toHaveClass('sk-btn-primary');
  });

  it('REVİZYONDA formu değiştirildiğinde iken geçiş düğmeleri pasif ve ipucuna bağlı; kaydedince yalnız sürüm alanlarını, teklif alanlarını değiştirmeden gönderir ve düğmeler etkinleşir', async () => {
    const { form, requests, user } = await openRevised('owner', {
      save: () => json(200, SAVED),
    });
    const button = (name: string) => within(form).getByRole('button', { name });
    for (const name of ['Revizyonu gönder', 'Kaybedildi', 'Vazgeçildi']) {
      expect(button(name)).toBeEnabled();
    }

    const amount = within(form).getByLabelText('Tutar (₺, KDV hariç) (zorunlu)');
    await user.clear(amount);
    await user.type(amount, '125.000');

    for (const name of ['Revizyonu gönder', 'Kaybedildi', 'Vazgeçildi']) {
      expect(button(name)).toBeDisabled();
      expect(button(name)).toHaveAccessibleDescription(UNSAVED_CHANGES_HINT);
    }
    // Kaydedilmemiş değişiklik varken Esc paneli kapatmaz.
    await user.keyboard('{Escape}');
    expect(window.location.pathname).toBe(QUOTE_PATH);

    await user.click(button('Kaydet'));

    await waitFor(() => {
      expect(button('Revizyonu gönder')).toBeEnabled();
    });
    expect(button('Kaybedildi')).toBeEnabled();
    expect(button('Vazgeçildi')).toBeEnabled();
    expect(screen.queryByText(UNSAVED_CHANGES_HINT)).not.toBeInTheDocument();
    expect(writes(requests).map((r) => [r.method, r.path, r.body])).toEqual([
      [
        'PUT',
        `/api/quotes/${QUOTE_040_REVISED.id}`,
        {
          customerId: QUOTE_040_REVISED.customerId,
          subject: 'Ofis elektrik tesisatı yenileme (ek kat)',
          amount: '125.000',
          quoteDate: '2026-11-29',
          assigneeId: SELIM.id,
          validUntil: '2026-12-31',
          note: 'Ek kablo tavası dahil.',
          version: QUOTE_040_REVISED.version,
        },
      ],
    ]);
    expect(amount).toHaveValue('125.000');
  });

  it('sürüm alanları reddedildiğinde iken mesajları alanların altında gösterir, alanları bağlar ve ilk hatalı alana odaklanır', async () => {
    const { form, user } = await openRevised('sales', {
      save: () =>
        json(400, {
          title: 'Doğrulama hatası',
          status: 400,
          errors: {
            Amount: ['Tutarı 1.250.000,50 biçiminde girin.'],
            Subject: ['Konu zorunludur.'],
          },
        }),
    });
    const subject = within(form).getByLabelText('Konu (zorunlu)');
    await user.clear(subject);

    await user.click(within(form).getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(subject).toHaveFocus();
    });
    expect(subject).toHaveAttribute('aria-invalid', 'true');
    expect(subject).toHaveAccessibleDescription('Konu zorunludur.');
    const amount = within(form).getByLabelText('Tutar (₺, KDV hariç) (zorunlu)');
    expect(amount).toHaveClass('is-invalid');
    expect(amount).toHaveAccessibleDescription('Tutarı 1.250.000,50 biçiminde girin.');
    expect(within(form).queryByRole('alert')).not.toBeInTheDocument();
  });

  it('revizyon kaydedilirken iken alanlar ve düğmeler pasif, düğme "Kaydediliyor…", form aria-busy; Esc kapatmaz', async () => {
    const pending = deferred();
    const { form, user } = await openRevised('sales', { save: () => pending.promise });
    await user.type(within(form).getByLabelText('Not'), ' Kat 2.');

    await user.click(within(form).getByRole('button', { name: 'Kaydet' }));

    expect(form).toHaveAttribute('aria-busy', 'true');
    expect(within(form).getByRole('button', { name: 'Kaydediliyor…' })).toBeDisabled();
    for (const label of [
      'Konu (zorunlu)',
      'Tutar (₺, KDV hariç) (zorunlu)',
      'Geçerlilik tarihi',
      'Not',
    ]) {
      expect(within(form).getByLabelText(label)).toBeDisabled();
    }
    for (const name of ['Revizyonu gönder', 'Kaybedildi', 'Vazgeçildi', 'Paneli kapat']) {
      expect(within(form).getByRole('button', { name })).toBeDisabled();
    }
    await user.keyboard('{Escape}');
    expect(window.location.pathname).toBe(QUOTE_PATH);

    pending.resolve(json(200, SAVED));
    await waitFor(() => {
      expect(within(form).getByRole('button', { name: 'Kaydet' })).toBeEnabled();
    });
  });

  it.each([
    ['sunucu hatası', () => problem(500, 'Sunucu hatası')],
    ['ağ hatası', () => Promise.reject(new TypeError('Failed to fetch'))],
  ])(
    'revizyon kaydı başarısız olduğunda (%s) iken "Revizyon kaydedilemedi…" gösterir ve girilenleri korur',
    async (_, failure) => {
      const { form, user } = await openRevised('sales', { save: failure });
      const note = within(form).getByLabelText('Not');
      await user.clear(note);
      await user.type(note, 'Yeni not');

      await user.click(within(form).getByRole('button', { name: 'Kaydet' }));

      const alert = await within(form).findByRole('alert');
      expect(alert).toHaveTextContent(REVISION_SAVE_ERROR_MESSAGE);
      expect(alert).toHaveClass('cs-alert-danger');
      expect(alert).not.toHaveTextContent('500');
      expect(note).toHaveValue('Yeni not');
      // Değişiklik hâlâ kaydedilmedi: geçişler pasif kalır.
      expect(within(form).getByRole('button', { name: 'Revizyonu gönder' })).toBeDisabled();
    },
  );

  it.each(['quote.concurrency_conflict', 'quote.not_editable'])(
    'revizyon bu arada değiştiğinde (%s) iken çakışma uyarısı gösterir, girilenleri korur; "Teklifi yeniden aç" teklifi yeniden yükler',
    async (code) => {
      const { form, requests, user } = await openRevised('sales', {
        save: () => json(409, { title: 'Çakışma', status: 409, code }),
      });
      const subject = within(form).getByLabelText('Konu (zorunlu)');
      await user.type(subject, ' X');

      await user.click(within(form).getByRole('button', { name: 'Kaydet' }));

      const alert = await within(form).findByRole('alert');
      expect(alert).toHaveTextContent(TRANSITION_CONFLICT_MESSAGE);
      expect(alert).toHaveClass('cs-alert-warning');
      expect(subject).toHaveValue('Ofis elektrik tesisatı yenileme (ek kat) X');
      const reads = () =>
        requests.filter(
          (r) => r.method === 'GET' && r.path === `/api/quotes/${QUOTE_040_REVISED.id}`,
        );
      expect(reads()).toHaveLength(1);

      await user.click(within(alert).getByRole('button', { name: 'Teklifi yeniden aç' }));

      const reopened = await screen.findByRole('form', { name: 'Teklif' });
      await waitFor(() => {
        expect(within(reopened).getByLabelText('Konu (zorunlu)')).toHaveValue(
          REVISION_040_R2_DRAFT.subject,
        );
      });
      expect(within(reopened).queryByRole('alert')).not.toBeInTheDocument();
      expect(reads()).toHaveLength(2);
    },
  );

  it('"Revizyonu gönder" açıldığında iken bugünü önerir, tarih kurala uymazsa alanın altında söyler; geçerli tarihle gönderince panel GÖNDERİLDİ olur', async () => {
    const sentR2 = {
      ...QUOTE_040_REVISED,
      status: 'sent',
      currentRevision: 'R2',
      amount: '120000.00',
      amountWhole: '120000',
      draftRevision: undefined,
      version: 8,
    };
    let calls = 0;
    const { form, requests, user } = await openRevised('sales', {
      transition: () => {
        calls += 1;
        return calls === 1
          ? json(400, {
              title: 'Doğrulama hatası',
              status: 400,
              errors: { Date: ['Gönderim tarihi önceki sürümün gönderim tarihinden önce olamaz.'] },
            })
          : json(200, sentR2);
      },
    });
    const trigger = within(form).getByRole('button', { name: 'Revizyonu gönder' });

    await user.click(trigger);
    const dialog = await screen.findByRole('dialog', { name: 'Revizyonu gönder' });
    expect(dialog).toHaveAttribute('aria-modal', 'true');
    const date = within(dialog).getByLabelText('Gönderim tarihi (zorunlu)');
    expect(date).toHaveValue('2026-12-06');
    expect(date).toHaveFocus();
    expect(dialog).toHaveTextContent(
      'R2 gönderilince donar ve geçerli sürüm olur. Bu işlem geri alınamaz.',
    );
    await user.clear(date);
    await user.type(date, '2026-12-01');
    await user.click(within(dialog).getByRole('button', { name: 'Revizyonu gönder' }));

    await waitFor(() => {
      expect(date).toHaveAccessibleDescription(
        'Gönderim tarihi önceki sürümün gönderim tarihinden önce olamaz.',
      );
    });
    expect(date).toHaveAttribute('aria-invalid', 'true');
    expect(date).toHaveFocus();

    await user.clear(date);
    await user.type(date, '2026-12-03');
    await user.click(within(dialog).getByRole('button', { name: 'Revizyonu gönder' }));

    const heading = await screen.findByRole('heading', { level: 3, name: sentR2.subject });
    await waitFor(() => {
      expect(heading.closest('section')).toHaveTextContent('TKF-2026-040 · R2 · GÖNDERİLDİ');
    });
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(transitions(requests).map((r) => r.body)).toEqual([
      { target: 'sent', date: '2026-12-01', version: QUOTE_040_REVISED.version },
      { target: 'sent', date: '2026-12-03', version: QUOTE_040_REVISED.version },
    ]);
  });

  it('REVİZYONDA teklif kaybedildi olarak kapatıldığında iken kapanış diyaloğunu kullanır ve kapalı teklifi gösterir', async () => {
    const lost = {
      ...QUOTE_040_REVISED,
      status: 'lost',
      closedDate: '2026-12-06',
      lossReason: 'competitor',
      ageDays: undefined,
      draftRevision: undefined,
      version: 8,
    };
    const { form, requests, user } = await openRevised('owner', {
      transition: () => json(200, lost),
    });

    await user.click(within(form).getByRole('button', { name: 'Kaybedildi' }));
    const dialog = await screen.findByRole('dialog', { name: 'Kaybedildi olarak kapat' });
    await user.click(within(dialog).getByRole('radio', { name: 'Rakip' }));
    await user.click(within(dialog).getByRole('button', { name: 'Kaybedildi olarak kapat' }));

    const heading = await screen.findByRole('heading', { level: 3, name: lost.subject });
    const panel = heading.closest('section') as HTMLElement;
    await waitFor(() => {
      expect(panel).toHaveTextContent('KAYBEDİLDİ');
    });
    expect(transitions(requests).map((r) => r.body)).toEqual([
      {
        target: 'lost',
        date: '2026-12-06',
        lossReason: 'competitor',
        version: QUOTE_040_REVISED.version,
      },
    ]);
    await waitFor(() => {
      expect(terms(panel)).toEqual({
        Müşteri: 'Çınar Mimarlık',
        'Geçerli tutar': '₺100.000,00 (R1)',
        'Son gönderim': '03.12.2026',
        'Kapanış tarihi': '06.12.2026',
        'Kayıp nedeni': 'Rakip',
        Sorumlu: 'Selim Boreas',
      });
    });
    expect(within(panel).queryByRole('button', { name: 'Revize et' })).not.toBeInTheDocument();
  });

  it('geçiş diyaloğu onaylandığında iken yalnız geçiş isteği gider; panel formu kaydedilmez', async () => {
    const lost = {
      ...QUOTE_040_REVISED,
      status: 'lost',
      closedDate: '2026-12-06',
      lossReason: 'price',
      ageDays: undefined,
      draftRevision: undefined,
      version: 8,
    };
    const { form, requests, user } = await openRevised('owner', {
      save: () => json(200, SAVED),
      transition: () => json(200, lost),
    });

    await user.click(within(form).getByRole('button', { name: 'Kaybedildi' }));
    const dialog = await screen.findByRole('dialog', { name: 'Kaybedildi olarak kapat' });
    await user.click(within(dialog).getByRole('radio', { name: 'Fiyat' }));
    await user.click(within(dialog).getByRole('button', { name: 'Kaybedildi olarak kapat' }));

    const heading = await screen.findByRole('heading', { level: 3, name: lost.subject });
    await waitFor(() => {
      expect(heading.closest('section')).toHaveTextContent('KAYBEDİLDİ');
    });
    // Diyalog portalda ama React ağacında panel formunun içinde: gönderim olayı panel formuna
    // kabarıp PUT göndermemeli.
    expect(writes(requests).map((r) => [r.method, r.path])).toEqual([
      ['POST', `/api/quotes/${QUOTE_040_REVISED.id}/transitions`],
    ]);
  });

  it.each(['finance', 'viewer'] as const)(
    '%s rolünde iken GÖNDERİLDİ ve REVİZYONDA teklifte revizyon düğmesi ve düzenleme alanı yok',
    async (role) => {
      let quote: unknown = QUOTE_040_SENT_R1;
      let revisions: unknown[] = SENT_REVISIONS;
      const fake = revisionApi(role, { quote: () => quote, revisions: () => revisions });
      mockFetch(fake.handler);
      const view = renderAt(QUOTE_PATH);

      const sentHeading = await screen.findByRole('heading', {
        level: 3,
        name: QUOTE_040_SENT_R1.subject,
      });
      const sentPanel = sentHeading.closest('section') as HTMLElement;
      expect(sentPanel).toHaveTextContent('Bu teklifi yalnız görüntüleyebilirsiniz.');
      expect(
        within(sentPanel).queryByRole('button', { name: 'Revize et' }),
      ).not.toBeInTheDocument();
      view.unmount();

      quote = QUOTE_040_REVISED;
      revisions = REVISED_REVISIONS;
      renderAt(QUOTE_PATH);
      const heading = await screen.findByRole('heading', {
        level: 3,
        name: QUOTE_040_REVISED.subject,
      });
      const panel = heading.closest('section') as HTMLElement;
      expect(panel).toHaveTextContent('TKF-2026-040 · R1 · REVİZYONDA');
      expect(terms(panel)).toEqual({
        Müşteri: 'Çınar Mimarlık',
        'Teklif tarihi': '29.11.2026',
        Sorumlu: 'Selim Boreas',
        'Geçerli tutar': '₺100.000,00 (R1)',
      });
      expect(panel).toHaveTextContent('Bu teklifi yalnız görüntüleyebilirsiniz.');
      expect(within(panel).queryByRole('textbox')).not.toBeInTheDocument();
      for (const name of ['Kaydet', 'Revizyonu gönder', 'Kaybedildi', 'Vazgeçildi']) {
        expect(within(panel).queryByRole('button', { name })).not.toBeInTheDocument();
      }
      expect(writes(fake.requests)).toHaveLength(0);
    },
  );

  it('sürüm adının ilgi hâli eki okunuşa göre seçildiğinde iken doğru eki verir', () => {
    expect(['R0', 'R1', 'R2', 'R3', 'R6', 'R9', 'R10', 'R20', 'R40', 'R100'].map(genitive)).toEqual(
      [
        "R0'ın",
        "R1'in",
        "R2'nin",
        "R3'ün",
        "R6'nın",
        "R9'un",
        "R10'un",
        "R20'nin",
        "R40'ın",
        "R100'ün",
      ],
    );
  });
});
