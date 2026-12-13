import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { withOrganization } from '../test/customers';
import { deferred, json, mockFetch, problem, type Handler } from '../test/fetch';
import {
  GIZEM,
  QUOTE_037_LOST,
  QUOTE_040,
  QUOTE_041,
  QUOTE_041_SENT,
  quotePage,
  SELIM,
  SUMMARY_OPEN,
} from '../test/quotes';
import { freezeClock, renderAt, signIn } from '../test/render';
import { UNSAVED_CHANGES_HINT } from './QuotePanel';
import { TRANSITION_CONFLICT_MESSAGE, TRANSITION_ERROR_MESSAGE } from './QuoteTransitions';

type Role = 'owner' | 'sales' | 'finance' | 'viewer';

const LIST_PATH = '/teklif-hatti/teklifler';

interface Recorded {
  method: string;
  path: string;
  search: URLSearchParams;
  body: unknown;
}

/** Teklif API sahtesi: `quote` GET yanıtı (değiştirilebilir), `transition` POST yanıtı. */
function transitionApi(
  role: Role,
  options: { quote: () => unknown; transition?: Handler; save?: Handler },
) {
  const requests: Recorded[] = [];
  const handler: Handler = async (request) => {
    const url = new URL(request.url);
    const path = url.pathname;
    const body: unknown = request.method === 'GET' ? undefined : await request.clone().json();
    requests.push({ method: request.method, path, search: url.searchParams, body });
    if (request.method === 'POST' && path.endsWith('/transitions')) {
      return options.transition !== undefined ? options.transition(request) : problem(500, 'Hata');
    }
    if (request.method === 'PUT') {
      return options.save !== undefined ? options.save(request) : problem(500, 'Hata');
    }
    if (path === '/api/organizations/current/assignees') return json(200, [GIZEM, SELIM]);
    if (path === '/api/quotes/summary') return json(200, SUMMARY_OPEN);
    if (path === '/api/quotes') return json(200, quotePage([QUOTE_041, QUOTE_040]));
    if (path.endsWith('/history')) return json(200, []);
    // Spec 0029: etkin müşteri bağlantısı yok.
    if (path.endsWith('/share-link')) return new Response(null, { status: 204 });
    if (path.endsWith('/revisions')) {
      const { amount, amountWhole, subject, sentDate } = options.quote() as Record<string, string>;
      return json(200, [{ revision: 'R0', subject, amount, amountWhole, sentDate, state: 'sent' }]);
    }
    const quote = options.quote() as { id: string };
    return path === `/api/quotes/${quote.id}` ? json(200, quote) : problem(404, 'Bulunamadı');
  };
  return { handler: withOrganization(role, handler), requests };
}

function transitions(requests: Recorded[]) {
  return requests.filter((r) => r.method === 'POST' && r.path.endsWith('/transitions'));
}

/** Panel (section) — yükleme iskeleti değil, başlığı gelmiş teklif paneli. */
async function findPanel(subject: string, text?: string) {
  let panel: HTMLElement | null = null;
  await waitFor(() => {
    const heading = screen.getByRole('heading', { level: 3, name: subject });
    panel = heading.closest('section');
    expect(panel).not.toBeNull();
    if (text !== undefined) expect(panel).toHaveTextContent(text);
  });
  return panel as unknown as HTMLElement;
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

async function openSent(role: Role, transition?: Handler) {
  let current: unknown = QUOTE_041_SENT;
  const fake = transitionApi(role, {
    quote: () => current,
    ...(transition === undefined
      ? {}
      : {
          transition: async (request) => {
            const response = await transition(request);
            if (response.ok) current = await response.clone().json();
            return response;
          },
        }),
  });
  mockFetch(fake.handler);
  renderAt(`${LIST_PATH}/${QUOTE_041_SENT.id}`);
  const panel = await findPanel(QUOTE_041_SENT.subject);
  return { panel, requests: fake.requests };
}

async function openLoseDialog(transition: Handler) {
  const opened = await openSent('owner', transition);
  const user = userEvent.setup();
  const trigger = within(opened.panel).getByRole('button', { name: 'Kaybedildi' });
  await user.click(trigger);
  const dialog = await screen.findByRole('dialog', { name: 'Kaybedildi olarak kapat' });
  return { ...opened, user, trigger, dialog };
}

const LOST_RESULT = {
  ...QUOTE_041_SENT,
  status: 'lost',
  closedDate: '2026-12-06',
  lossReason: 'price',
  closingNote: 'Rakip daha ucuz.',
  ageDays: undefined,
  version: 6,
};

describe('QuoteTransitions', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('TASLAK teklifte iken Kaydet yanında "Gönder" ve "Vazgeçildi" gösterir', async () => {
    mockFetch(transitionApi('sales', { quote: () => QUOTE_041 }).handler);
    renderAt(`${LIST_PATH}/${QUOTE_041.id}`);

    const form = await screen.findByRole('form', { name: QUOTE_041.subject });
    const buttons = within(form)
      .getAllByRole('button')
      .map((button) => button.textContent);
    expect(buttons.slice(buttons.indexOf('Kaydet'))).toEqual([
      'Kaydet',
      'Gönder',
      'Vazgeçildi',
      'Vazgeç',
    ]);
  });

  it('TASLAK formu değiştirildiğinde iken "Gönder" ve "Vazgeçildi" pasif, "Önce değişiklikleri kaydedin." ipucuna bağlı; kaydedince etkin', async () => {
    const saved = { ...QUOTE_041, subject: 'Yeni konu', version: QUOTE_041.version + 1 };
    let current: unknown = QUOTE_041;
    const fake = transitionApi('sales', {
      quote: () => current,
      save: () => {
        current = saved;
        return json(200, saved);
      },
    });
    mockFetch(fake.handler);
    renderAt(`${LIST_PATH}/${QUOTE_041.id}`);
    const form = await screen.findByRole('form', { name: QUOTE_041.subject });
    await within(form).findByRole('option', { name: SELIM.name });
    const user = userEvent.setup();
    const send = () => within(screen.getByRole('form')).getByRole('button', { name: 'Gönder' });
    const abandon = () =>
      within(screen.getByRole('form')).getByRole('button', { name: 'Vazgeçildi' });
    expect(send()).toBeEnabled();
    expect(abandon()).toBeEnabled();
    expect(screen.queryByText(UNSAVED_CHANGES_HINT)).not.toBeInTheDocument();

    const subject = within(form).getByLabelText('Konu (zorunlu)');
    await user.clear(subject);
    await user.type(subject, 'Yeni konu');

    expect(send()).toBeDisabled();
    expect(abandon()).toBeDisabled();
    expect(send()).toHaveAccessibleDescription(UNSAVED_CHANGES_HINT);
    expect(abandon()).toHaveAccessibleDescription(UNSAVED_CHANGES_HINT);

    await user.click(within(form).getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(send()).toBeEnabled();
    });
    expect(abandon()).toBeEnabled();
    expect(send()).not.toHaveAccessibleDescription(UNSAVED_CHANGES_HINT);
    expect(screen.queryByText(UNSAVED_CHANGES_HINT)).not.toBeInTheDocument();
  });

  it('"Gönder" onaylandığında iken bugünü ve sürümü gönderir, paneli GÖNDERİLDİ olarak gösterir, liste ve özeti yeniler', async () => {
    let current: unknown = QUOTE_041;
    const sent = { ...QUOTE_041_SENT, sentDate: '2026-12-06', ageDays: 0 };
    const fake = transitionApi('owner', {
      quote: () => current,
      transition: () => {
        current = sent;
        return json(200, sent);
      },
    });
    mockFetch(fake.handler);
    renderAt(`${LIST_PATH}/${QUOTE_041.id}`);
    const form = await screen.findByRole('form', { name: QUOTE_041.subject });
    const user = userEvent.setup();

    await user.click(within(form).getByRole('button', { name: 'Gönder' }));
    const dialog = await screen.findByRole('dialog', { name: 'Teklifi gönder' });
    expect(dialog).toHaveAttribute('aria-modal', 'true');
    const date = within(dialog).getByLabelText('Gönderim tarihi (zorunlu)');
    expect(date).toHaveValue('2026-12-06');
    expect(date).toHaveFocus();
    expect(dialog).toHaveTextContent(
      'Gönderildikten sonra teklif düzenlenemez. Bu işlem geri alınamaz.',
    );
    expect(within(dialog).getByRole('button', { name: 'İptal' })).toBeEnabled();
    const listLoads = fake.requests.filter((r) => r.path === '/api/quotes').length;
    const summaryLoads = fake.requests.filter((r) => r.path === '/api/quotes/summary').length;

    await user.click(within(dialog).getByRole('button', { name: 'Gönder' }));

    const panel = await findPanel(QUOTE_041.subject, 'GÖNDERİLDİ');
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(panel).toHaveAttribute('aria-label', 'Teklif');
    expect(transitions(fake.requests).map((r) => [r.path, r.body])).toEqual([
      [
        `/api/quotes/${QUOTE_041.id}/transitions`,
        { target: 'sent', date: '2026-12-06', version: QUOTE_041.version },
      ],
    ]);
    expect(panel).toHaveTextContent('TKF-2026-041 · R0 · GÖNDERİLDİ');
    expect(terms(panel)).toEqual({
      Müşteri: 'Dorukkaya İnşaat A.Ş.',
      Tutar: '₺1.250.000,50',
      'Teklif tarihi': '06.12.2026',
      'Gönderim tarihi': '06.12.2026',
      Yaş: '0 gün',
      Sorumlu: 'Gizem Yalın',
    });
    expect(within(panel).queryByRole('textbox')).not.toBeInTheDocument();
    expect(within(panel).getByRole('button', { name: 'Kaybedildi' })).toBeEnabled();
    expect(within(panel).getByRole('button', { name: 'Vazgeçildi' })).toBeEnabled();
    await waitFor(() => {
      expect(fake.requests.filter((r) => r.path === '/api/quotes').length).toBeGreaterThan(
        listLoads,
      );
    });
    expect(fake.requests.filter((r) => r.path === '/api/quotes/summary').length).toBeGreaterThan(
      summaryLoads,
    );
  });

  it('GÖNDERİLDİ teklifte iken ayrıntıları salt okunur, tutarı kuruşlu gösterir ve "Kaybedildi", "Vazgeçildi" verir', async () => {
    const { panel } = await openSent('sales');

    expect(terms(panel)).toEqual({
      Müşteri: 'Dorukkaya İnşaat A.Ş.',
      Tutar: '₺1.250.000,50',
      'Teklif tarihi': '06.12.2026',
      'Gönderim tarihi': '03.12.2026',
      Yaş: '3 gün',
      Sorumlu: 'Gizem Yalın',
    });
    expect(within(panel).getByText('GÖNDERİLDİ')).toHaveClass('sk-badge-info');
    await within(panel).findByRole('list', { name: 'Sürümler' });
    await within(panel).findByRole('button', { name: 'Bağlantı oluştur' });
    expect(
      within(panel)
        .getAllByRole('button')
        .map((button) => button.textContent),
    ).toEqual([
      '×',
      'PDF indir',
      'Kazanıldı',
      'Revize et',
      'Kaybedildi',
      'Vazgeçildi',
      'Bağlantı oluştur',
      'R0₺1.250.000,50 · gönderim 03.12.2026gönderildi',
    ]);
    expect(screen.queryByText('Bu teklifi yalnız görüntüleyebilirsiniz.')).not.toBeInTheDocument();
  });

  it('kaybedildi formu açıldığında iken kayıp nedeni radyo grubunu, açıklama ipucunu ve kapanış tarihini gösterir; gönderince kapalı teklifi gösterir', async () => {
    const { dialog, user, panel, requests } = await openLoseDialog(() => json(200, LOST_RESULT));

    const group = within(dialog).getByRole('group', { name: 'Kayıp nedeni (zorunlu)' });
    expect(group.tagName).toBe('FIELDSET');
    expect(
      within(group)
        .getAllByRole('radio')
        .map((radio) => radio.parentElement?.textContent.trim()),
    ).toEqual(['Fiyat', 'Rakip', 'Zamanlama', 'Diğer']);
    expect(within(group).getByRole('radio', { name: 'Fiyat' })).toHaveFocus();
    const note = within(dialog).getByLabelText('Açıklama');
    expect(note).toHaveAccessibleDescription('"Diğer" seçilirse zorunlu; en çok 500 karakter.');
    expect(within(dialog).getByLabelText('Kapanış tarihi (zorunlu)')).toHaveValue('2026-12-06');
    expect(dialog).toHaveTextContent('Bu işlem geri alınamaz.');

    await user.click(within(group).getByRole('radio', { name: 'Fiyat' }));
    await user.type(note, 'Rakip daha ucuz.');
    await user.click(within(dialog).getByRole('button', { name: 'Kaybedildi olarak kapat' }));

    await waitFor(() => {
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    });
    expect(transitions(requests).map((r) => r.body)).toEqual([
      {
        target: 'lost',
        date: '2026-12-06',
        lossReason: 'price',
        note: 'Rakip daha ucuz.',
        version: QUOTE_041_SENT.version,
      },
    ]);
    expect(panel).toHaveTextContent('GÖNDERİLDİ');
    const closed = await findPanel(QUOTE_041_SENT.subject, 'KAYBEDİLDİ');
    expect(terms(closed)).toEqual({
      Müşteri: 'Dorukkaya İnşaat A.Ş.',
      Tutar: '₺1.250.000,50',
      'Gönderim tarihi': '03.12.2026',
      'Kapanış tarihi': '06.12.2026',
      'Kayıp nedeni': 'Fiyat',
      Açıklama: 'Rakip daha ucuz.',
      Sorumlu: 'Gizem Yalın',
    });
    expect(within(closed).queryByRole('button', { name: 'Kaybedildi' })).not.toBeInTheDocument();
    expect(within(closed).queryByRole('button', { name: 'Vazgeçildi' })).not.toBeInTheDocument();
  });

  it('kapalı teklifte iken salt okunur ayrıntıları gösterir, geçiş düğmesi yok', async () => {
    mockFetch(transitionApi('owner', { quote: () => QUOTE_037_LOST }).handler);
    renderAt(`${LIST_PATH}/${QUOTE_037_LOST.id}`);

    const panel = await findPanel(QUOTE_037_LOST.subject);
    expect(within(panel).getByText('KAYBEDİLDİ')).toHaveClass('sk-badge-danger');
    expect(terms(panel)).toEqual({
      Müşteri: 'Çınar Mimarlık',
      Tutar: '₺148.750,00',
      'Gönderim tarihi': '20.11.2026',
      'Kapanış tarihi': '02.12.2026',
      'Kayıp nedeni': 'Fiyat',
      Açıklama: 'Rakip yüzde on daha ucuz verdi.',
      Sorumlu: 'Selim Boreas',
    });
    await within(panel).findByRole('list', { name: 'Sürümler' });
    expect(
      within(panel)
        .getAllByRole('button')
        .map((button) => button.textContent),
    ).toEqual(['×', 'PDF indir', 'R0₺148.750,00 · gönderim 20.11.2026gönderildi']);
  });

  it('taslaktan vazgeçilmiş teklifte iken gönderim tarihi ve açıklama satırı yoktur', async () => {
    const abandoned = {
      ...QUOTE_041,
      status: 'abandoned',
      closedDate: '2026-12-06',
      version: 5,
    };
    mockFetch(transitionApi('owner', { quote: () => abandoned }).handler);
    renderAt(`${LIST_PATH}/${QUOTE_041.id}`);

    const panel = await findPanel(QUOTE_041.subject);
    expect(Object.keys(terms(panel))).toEqual(['Müşteri', 'Tutar', 'Kapanış tarihi', 'Sorumlu']);
    expect(within(panel).getByText('VAZGEÇİLDİ')).toHaveClass('sk-badge');
  });

  it.each(['finance', 'viewer'] as const)(
    '%s rolünde GÖNDERİLDİ teklifte iken düğme yok, "Bu teklifi yalnız görüntüleyebilirsiniz." gösterir',
    async (role) => {
      const { panel, requests } = await openSent(role);

      expect(panel).toHaveTextContent('Bu teklifi yalnız görüntüleyebilirsiniz.');
      expect(terms(panel)['Gönderim tarihi']).toBe('03.12.2026');
      expect(within(panel).queryByRole('button', { name: 'Kaybedildi' })).not.toBeInTheDocument();
      expect(within(panel).queryByRole('button', { name: 'Vazgeçildi' })).not.toBeInTheDocument();
      expect(transitions(requests)).toHaveLength(0);
    },
  );

  it.each(['finance', 'viewer'] as const)(
    '%s rolünde TASLAK teklifte iken "Gönder" ve "Vazgeçildi" yok',
    async (role) => {
      mockFetch(transitionApi(role, { quote: () => QUOTE_041 }).handler);
      renderAt(`${LIST_PATH}/${QUOTE_041.id}`);

      const panel = await findPanel(QUOTE_041.subject);
      expect(panel).toHaveTextContent('Bu teklifi yalnız görüntüleyebilirsiniz.');
      expect(screen.queryByRole('button', { name: 'Gönder' })).not.toBeInTheDocument();
      expect(screen.queryByRole('button', { name: 'Vazgeçildi' })).not.toBeInTheDocument();
    },
  );

  it('vazgeçildi formu açıldığında iken kayıp nedeni sormaz, açıklama isteğe bağlıdır; boş açıklama gönderilmez', async () => {
    let current: unknown = QUOTE_041;
    const abandoned = { ...QUOTE_041, status: 'abandoned', closedDate: '2026-12-06', version: 5 };
    const fake = transitionApi('owner', {
      quote: () => current,
      transition: () => {
        current = abandoned;
        return json(200, abandoned);
      },
    });
    mockFetch(fake.handler);
    renderAt(`${LIST_PATH}/${QUOTE_041.id}`);
    const form = await screen.findByRole('form', { name: QUOTE_041.subject });
    const user = userEvent.setup();

    await user.click(within(form).getByRole('button', { name: 'Vazgeçildi' }));
    const dialog = await screen.findByRole('dialog', { name: 'Vazgeçildi olarak kapat' });
    expect(within(dialog).queryByRole('radio')).not.toBeInTheDocument();
    const note = within(dialog).getByLabelText('Açıklama');
    expect(note).toHaveFocus();
    expect(note).toHaveAccessibleDescription('İsteğe bağlı; en çok 500 karakter.');
    expect(within(dialog).getByLabelText('Kapanış tarihi (zorunlu)')).toHaveValue('2026-12-06');
    expect(dialog).toHaveTextContent('Bu işlem geri alınamaz.');

    await user.click(within(dialog).getByRole('button', { name: 'Vazgeçildi olarak kapat' }));
    await findPanel(QUOTE_041.subject, 'VAZGEÇİLDİ');
    expect(transitions(fake.requests).map((r) => r.body)).toEqual([
      { target: 'abandoned', date: '2026-12-06', version: QUOTE_041.version },
    ]);
  });

  it('sunucu alanları reddettiğinde iken mesajları alanların altında gösterir, alanları bağlar ve ilk hatalı alana odaklanır', async () => {
    const { dialog, user } = await openLoseDialog(() =>
      json(400, {
        title: 'Doğrulama hatası',
        status: 400,
        errors: {
          LossReason: ['Kayıp nedenini seçin.'],
          note: ['Açıklama zorunludur.'],
          Date: ['Kapanış tarihi gönderim tarihinden önce olamaz.'],
        },
      }),
    );

    await user.click(within(dialog).getByRole('button', { name: 'Kaybedildi olarak kapat' }));

    const group = within(dialog).getByRole('group', { name: 'Kayıp nedeni (zorunlu)' });
    await waitFor(() => {
      expect(within(group).getByRole('radio', { name: 'Fiyat' })).toHaveFocus();
    });
    expect(group).toHaveAccessibleDescription('Kayıp nedenini seçin.');
    expect(within(group).getByRole('radio', { name: 'Diğer' })).toHaveAttribute(
      'aria-invalid',
      'true',
    );
    const note = within(dialog).getByLabelText('Açıklama');
    expect(note).toHaveAttribute('aria-invalid', 'true');
    expect(note).toHaveAccessibleDescription('Açıklama zorunludur.');
    const date = within(dialog).getByLabelText('Kapanış tarihi (zorunlu)');
    expect(date).toHaveAttribute('aria-invalid', 'true');
    expect(date).toHaveAccessibleDescription('Kapanış tarihi gönderim tarihinden önce olamaz.');
    expect(screen.getByRole('dialog')).toBe(dialog);
  });

  it('sunucu alan dışı bir hata döndürdüğünde iken odak diyalogda kalır; Shift+Tab diyaloğun son öğesine döner', async () => {
    const { dialog, user } = await openLoseDialog(() =>
      json(400, {
        title: 'Doğrulama hatası',
        status: 400,
        errors: { $: ['Geçersiz değer.'] },
      }),
    );

    await user.click(within(dialog).getByRole('radio', { name: 'Rakip' }));
    await user.click(within(dialog).getByRole('button', { name: 'Kaybedildi olarak kapat' }));

    await waitFor(() => {
      expect(within(dialog).getByRole('button', { name: 'Kaybedildi olarak kapat' })).toBeEnabled();
    });
    // Alan hatası yok: odak kaydetmeden önce taşındığı diyalog kabında kalır (review round 3 L-1).
    expect(dialog).toHaveFocus();
    await user.tab({ shift: true });
    expect(within(dialog).getByRole('button', { name: 'İptal' })).toHaveFocus();
  });

  it('tarih boşken gönderildiğinde iken istek göndermeden "Tarih zorunludur." gösterir ve alana odaklanır', async () => {
    const { dialog, user, requests } = await openLoseDialog(() => json(200, LOST_RESULT));

    const date = within(dialog).getByLabelText('Kapanış tarihi (zorunlu)');
    await user.clear(date);
    await user.click(within(dialog).getByRole('button', { name: 'Kaybedildi olarak kapat' }));

    expect(date).toHaveAccessibleDescription('Tarih zorunludur.');
    expect(date).toHaveAttribute('aria-invalid', 'true');
    expect(date).toHaveFocus();
    expect(transitions(requests)).toHaveLength(0);
  });

  it('kaydedilirken iken düğme "Kaydediliyor…", alanlar ve düğmeler pasif, diyalog aria-busy; Esc kapatmaz', async () => {
    const pending = deferred();
    const { dialog, user } = await openLoseDialog(() => pending.promise);

    await user.click(within(dialog).getByRole('radio', { name: 'Rakip' }));
    await user.click(within(dialog).getByRole('button', { name: 'Kaybedildi olarak kapat' }));

    expect(dialog).toHaveAttribute('aria-busy', 'true');
    expect(within(dialog).getByRole('button', { name: 'Kaydediliyor…' })).toBeDisabled();
    expect(within(dialog).getByRole('button', { name: 'İptal' })).toBeDisabled();
    for (const radio of within(dialog).getAllByRole('radio')) expect(radio).toBeDisabled();
    expect(within(dialog).getByLabelText('Açıklama')).toBeDisabled();
    expect(within(dialog).getByLabelText('Kapanış tarihi (zorunlu)')).toBeDisabled();
    // Odak diyalogda kalır; Tab ve Shift+Tab sayfaya çıkmaz (VERIFY round 1 F-1).
    expect(dialog).toHaveFocus();
    await user.tab();
    expect(dialog).toHaveFocus();
    await user.tab({ shift: true });
    expect(dialog).toHaveFocus();
    await user.keyboard('{Escape}');
    expect(screen.getByRole('dialog')).toBe(dialog);

    pending.resolve(json(200, { ...LOST_RESULT, lossReason: 'competitor' }));
    await waitFor(() => {
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    });
  });

  it.each([
    ['sunucu hatası', () => problem(500, 'Sunucu hatası')],
    ['ağ hatası', () => Promise.reject(new TypeError('Failed to fetch'))],
  ])(
    'geçiş başarısız olduğunda (%s) iken "Durum değiştirilemedi…" gösterir, diyalog ve girilenler kalır',
    async (_, failure) => {
      const { dialog, user, panel } = await openLoseDialog(failure);

      await user.click(within(dialog).getByRole('radio', { name: 'Zamanlama' }));
      await user.click(within(dialog).getByRole('button', { name: 'Kaybedildi olarak kapat' }));

      const alert = await within(dialog).findByRole('alert');
      expect(alert).toHaveTextContent(TRANSITION_ERROR_MESSAGE);
      expect(alert).toHaveClass('cs-alert-danger');
      expect(alert).not.toHaveTextContent('500');
      expect(within(dialog).getByRole('radio', { name: 'Zamanlama' })).toBeChecked();
      expect(within(dialog).getByRole('button', { name: 'Kaybedildi olarak kapat' })).toBeEnabled();
      expect(panel).toHaveTextContent('GÖNDERİLDİ');
      // Odak uyarıda: Shift+Tab diyalogda kalır, Esc diyaloğu kapatır.
      expect(alert).toHaveFocus();
      await user.tab({ shift: true });
      expect(within(dialog).getByRole('button', { name: 'İptal' })).toHaveFocus();
      await user.keyboard('{Escape}');
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    },
  );

  it.each(['quote.concurrency_conflict', 'quote.invalid_transition'])(
    'teklif bu arada değiştiğinde (%s) iken çakışma uyarısı gösterir; "Teklifi yeniden aç" diyaloğu kapatıp teklifi yeniden yükler',
    async (code) => {
      const { dialog, user, requests } = await openLoseDialog(() =>
        json(409, { title: 'Çakışma', status: 409, code }),
      );

      await user.click(within(dialog).getByRole('radio', { name: 'Fiyat' }));
      await user.click(within(dialog).getByRole('button', { name: 'Kaybedildi olarak kapat' }));

      const alert = await within(dialog).findByRole('alert');
      expect(alert).toHaveTextContent(TRANSITION_CONFLICT_MESSAGE);
      expect(alert).toHaveClass('cs-alert-warning');
      expect(alert).toHaveFocus();
      await user.tab();
      expect(within(alert).getByRole('button', { name: 'Teklifi yeniden aç' })).toHaveFocus();
      const reads = () =>
        requests.filter((r) => r.method === 'GET' && r.path === `/api/quotes/${QUOTE_041_SENT.id}`);
      expect(reads()).toHaveLength(1);

      await user.click(within(alert).getByRole('button', { name: 'Teklifi yeniden aç' }));
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
      await findPanel(QUOTE_041_SENT.subject, 'Kaybedildi');
      expect(reads()).toHaveLength(2);
    },
  );

  it('TASLAK kaydı teklif bu arada gönderildiği için reddedildiğinde (quote.not_editable) iken çakışma uyarısını panelde gösterir', async () => {
    let current: unknown = QUOTE_041;
    const fake = transitionApi('owner', {
      quote: () => current,
      save: () => {
        current = QUOTE_041_SENT;
        return json(409, { title: 'Düzenlenemez', status: 409, code: 'quote.not_editable' });
      },
    });
    mockFetch(fake.handler);
    renderAt(`${LIST_PATH}/${QUOTE_041.id}`);
    const form = await screen.findByRole('form', { name: QUOTE_041.subject });
    await within(form).findByRole('option', { name: SELIM.name });
    const user = userEvent.setup();

    await user.click(within(form).getByRole('button', { name: 'Kaydet' }));
    const alert = await within(form).findByRole('alert');
    expect(alert).toHaveTextContent(TRANSITION_CONFLICT_MESSAGE);
    expect(alert).toHaveClass('cs-alert-warning');

    await user.click(within(alert).getByRole('button', { name: 'Teklifi yeniden aç' }));
    await findPanel(QUOTE_041.subject, 'GÖNDERİLDİ');
  });

  it('klavyeyle iken Esc yalnız diyaloğu kapatır ve odak tetikleyen düğmeye döner; Tab diyalog içinde kalır', async () => {
    const { dialog, user, trigger } = await openLoseDialog(() => json(200, LOST_RESULT));

    // Odak tuzağı: son öğeden (İptal) Tab ilk öğeye, ilk öğeden Shift+Tab son öğeye.
    const cancel = within(dialog).getByRole('button', { name: 'İptal' });
    cancel.focus();
    await user.tab();
    expect(within(dialog).getByRole('radio', { name: 'Fiyat' })).toHaveFocus();
    await user.tab({ shift: true });
    expect(cancel).toHaveFocus();

    await user.keyboard('{Escape}');
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(trigger).toHaveFocus();
    // Panel açık kalır.
    expect(window.location.pathname).toBe(`${LIST_PATH}/${QUOTE_041_SENT.id}`);
    expect(screen.getByRole('heading', { level: 3, name: QUOTE_041_SENT.subject })).toBeVisible();

    await user.click(trigger);
    const again = await screen.findByRole('dialog', { name: 'Kaybedildi olarak kapat' });
    await user.click(within(again).getByRole('button', { name: 'İptal' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(trigger).toHaveFocus();
  });

  it('kayıp nedeni seçiliyken iken radyo grubu tek sekme durağıdır; seçili radyodan Shift+Tab diyaloğun son öğesine döner', async () => {
    const { dialog, user } = await openLoseDialog(() => json(200, LOST_RESULT));

    const competitor = within(dialog).getByRole('radio', { name: 'Rakip' });
    await user.click(competitor);
    expect(competitor).toHaveFocus();

    await user.tab({ shift: true });
    expect(within(dialog).getByRole('button', { name: 'İptal' })).toHaveFocus();
    await user.tab();
    expect(competitor).toHaveFocus();
  });

  it('geçişten sonra iken durum süzgeci korunur ve liste süzgeçle yenilenir', async () => {
    let current: unknown = QUOTE_041_SENT;
    const fake = transitionApi('owner', {
      quote: () => current,
      transition: () => {
        current = LOST_RESULT;
        return json(200, LOST_RESULT);
      },
    });
    mockFetch(fake.handler);
    renderAt(LIST_PATH);
    const user = userEvent.setup();
    await screen.findByRole('table', { name: 'Teklifler' });
    const group = screen.getByRole('group', { name: 'Durum süzgeci' });
    await user.click(within(group).getByRole('button', { name: 'Açık' }));
    await waitFor(() => {
      expect(
        fake.requests
          .filter((r) => r.path === '/api/quotes')
          .at(-1)
          ?.search.get('status'),
      ).toBe('open');
    });

    await user.click(screen.getByText('TKF-2026-041'));
    const panel = await findPanel(QUOTE_041_SENT.subject);
    await user.click(within(panel).getByRole('button', { name: 'Kaybedildi' }));
    const dialog = await screen.findByRole('dialog', { name: 'Kaybedildi olarak kapat' });
    const listLoads = fake.requests.filter((r) => r.path === '/api/quotes').length;
    await user.click(within(dialog).getByRole('radio', { name: 'Fiyat' }));
    await user.click(within(dialog).getByRole('button', { name: 'Kaybedildi olarak kapat' }));

    await waitFor(() => {
      expect(fake.requests.filter((r) => r.path === '/api/quotes').length).toBeGreaterThan(
        listLoads,
      );
    });
    // Liste süzgeçle yenilenir; başlık toplamı ayrıca süzgeçsiz istenir.
    await waitFor(() => {
      expect(
        fake.requests
          .filter((r) => r.path === '/api/quotes')
          .slice(listLoads)
          .map((r) => r.search.get('status')),
      ).toContain('open');
    });
    expect(within(group).getByRole('button', { name: 'Açık' })).toHaveAttribute(
      'aria-pressed',
      'true',
    );
  });
});
