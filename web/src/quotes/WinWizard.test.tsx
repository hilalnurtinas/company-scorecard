// Spec 0011 — "Kazanıldı" düğmesi ve Teklifi kazan sihirbazı (AC-2, AC-8, AC-12, AC-13; mockup 0011
// #teklif-gonderildi-kazan, #teklif-revizyonda-kazan, #kazan-*). Önizleme tutarları sahte sunucudan
// gelir; önyüz yalnız biçimlendirir.
import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { withOrganization } from '../test/customers';
import { deferred, json, mockFetch, problem, type Handler } from '../test/fetch';
import {
  GIZEM,
  JOB_001,
  PREVIEW_ONE_TIME,
  PREVIEW_OPEN_ENDED_12,
  PREVIEW_RECURRING_12,
  PREVIEW_THREE,
  QUOTE_040_REVISED,
  QUOTE_041,
  QUOTE_041_MONTHLY,
  QUOTE_041_SENT,
  QUOTE_041_WON,
  quotePage,
  REVISION_040_R0,
  REVISION_040_R1,
  REVISION_040_R2_DRAFT,
  SELIM,
  SUMMARY_OPEN,
} from '../test/quotes';
import { freezeClock, renderAt, signIn } from '../test/render';
import { formatAmountFull } from './formatAmount';
import { UNSAVED_CHANGES_HINT } from './QuotePanel';
import { TRANSITION_CONFLICT_MESSAGE } from './QuoteTransitions';
import {
  PREVIEW_ERROR_MESSAGE,
  MANUAL_LIMIT_MESSAGE,
  MANUAL_SORT_NOTE,
  PREVIEW_INVALID_MESSAGE,
  RECURRING_INVALID_MESSAGE,
  REMAINDER_NOTE,
  WIN_CONFIRM_MESSAGE,
  WIN_ERROR_MESSAGE,
} from './WinWizard';

type Role = 'owner' | 'sales' | 'finance' | 'viewer';

const LIST_PATH = '/teklif-hatti/teklifler';

/** Adım 1 tutarının açıklaması (spec 0032 Req 1). */
const STEP_ONE_AMOUNT_NOTE =
  'Sözleşme tutarı 2. adımda şablona göre gösterilir; aylık tekrarlıda bu tutar aylık bedeldir.';

/** Sahte sunucunun hesabı: 2 eşit taksit. */
const PREVIEW_TWO = {
  contractAmount: '1250000.50',
  lines: [
    { period: '2026-12', amount: '625000.25' },
    { period: '2027-01', amount: '625000.25' },
  ],
  total: '1250000.50',
};

/** Sahte sunucunun hesabı: 4 eşit taksit. */
const PREVIEW_FOUR = {
  contractAmount: '1250000.50',
  lines: [
    { period: '2026-12', amount: '312500.13' },
    { period: '2027-01', amount: '312500.13' },
    { period: '2027-02', amount: '312500.13' },
    { period: '2027-03', amount: '312500.11' },
  ],
  total: '1250000.50',
};

interface Recorded {
  method: string;
  path: string;
  search: URLSearchParams;
  body: unknown;
}

/**
 * Teklif API sahtesi: `quote` GET yanıtı (değiştirilebilir), `preview` önizleme yanıtı (varsayılan:
 * şablona göre tek seferlik ya da 3 taksit), `win` POST yanıtı.
 */
function winApi(
  role: Role,
  options: {
    quote: () => unknown;
    revisions?: () => unknown[];
    preview?: Handler;
    win?: Handler;
  },
) {
  const requests: Recorded[] = [];
  const handler: Handler = async (request) => {
    const url = new URL(request.url);
    const path = url.pathname;
    const body: unknown = request.method === 'GET' ? undefined : await request.clone().json();
    requests.push({ method: request.method, path, search: url.searchParams, body });
    if (request.method === 'POST' && path.endsWith('/win')) {
      return options.win !== undefined ? options.win(request) : problem(500, 'Hata');
    }
    if (path.endsWith('/win-preview')) {
      if (options.preview !== undefined) return options.preview(request);
      // Önizleme POST gövdeyle (spec 0032 plan R2).
      return json(
        200,
        (body as { template?: string } | undefined)?.template === 'equal_installments'
          ? PREVIEW_THREE
          : PREVIEW_ONE_TIME,
      );
    }
    if (path === '/api/organizations/current/assignees') return json(200, [GIZEM, SELIM]);
    if (path === '/api/quotes/summary') return json(200, SUMMARY_OPEN);
    if (path === '/api/quotes') return json(200, quotePage([QUOTE_041_SENT, QUOTE_040_REVISED]));
    if (path.endsWith('/history')) return json(200, []);
    if (path.endsWith('/job')) return json(200, JOB_001);
    const quote = options.quote() as Record<string, string> & { id: string };
    if (path.endsWith('/revisions')) {
      if (options.revisions !== undefined) return json(200, options.revisions());
      const { amount, amountWhole, subject, sentDate } = quote;
      return json(200, [{ revision: 'R0', subject, amount, amountWhole, sentDate, state: 'sent' }]);
    }
    return path === `/api/quotes/${quote.id}` ? json(200, quote) : problem(404, 'Bulunamadı');
  };
  return { handler: withOrganization(role, handler), requests };
}

/** Önizleme isteğinin alanları (POST gövdesi — spec 0032 plan R2), sorgu dizesi gibi okunur. */
async function previewParams(request: Request): Promise<URLSearchParams> {
  const body = (await request.clone().json()) as Record<string, unknown>;
  return new URLSearchParams(Object.entries(body).map(([k, v]) => [k, String(v)]));
}

/** Yazan istekler: GET ve önizleme (POST, hiçbir şey yazmaz — spec 0032 plan R2) dışındakiler. */
function writes(requests: Recorded[]) {
  return requests.filter((r) => r.method !== 'GET' && !r.path.endsWith('/win-preview'));
}

function previews(requests: Recorded[]) {
  return requests
    .filter((r) => r.path.endsWith('/win-preview'))
    .map((r) =>
      Object.fromEntries(
        Object.entries((r.body ?? {}) as Record<string, unknown>).map(([k, v]) => [k, String(v)]),
      ),
    );
}

/** Panel (section) — yükleme iskeleti değil, başlığı gelmiş teklif paneli. */
async function findPanel(subject: string) {
  const heading = await screen.findByRole('heading', { level: 3, name: subject });
  return heading.closest('section, form') as HTMLElement;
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

/** Tablo satırları (başlık hariç) hücre metinleriyle. */
function rows(table: HTMLElement) {
  return within(table)
    .getAllByRole('row')
    .slice(1)
    .map((row) => [...row.querySelectorAll('th, td')].map((cell) => cell.textContent));
}

interface OpenOptions {
  role?: Role;
  preview?: Handler;
  win?: Handler;
  /** Açılan teklif (varsayılan GÖNDERİLDİ 041). */
  quote?: unknown;
}

/** GÖNDERİLDİ 041'i açar ve "Kazanıldı" ile sihirbazı açar (adım 1). */
async function openWizard(options: OpenOptions = {}) {
  let current: unknown = options.quote ?? QUOTE_041_SENT;
  const fake = winApi(options.role ?? 'owner', {
    quote: () => current,
    ...(options.preview === undefined ? {} : { preview: options.preview }),
    ...(options.win === undefined
      ? {}
      : {
          win: async (request) => {
            const response = await (options.win as Handler)(request);
            if (response.ok) current = await response.clone().json();
            return response;
          },
        }),
  });
  mockFetch(fake.handler);
  renderAt(`${LIST_PATH}/${QUOTE_041_SENT.id}`);
  const panel = await findPanel(QUOTE_041_SENT.subject);
  const user = userEvent.setup();
  const trigger = within(panel).getByRole('button', { name: 'Kazanıldı' });
  await user.click(trigger);
  const dialog = await screen.findByRole('dialog', { name: 'Teklifi kazan · TKF-2026-041' });
  return { dialog, panel, trigger, user, requests: fake.requests };
}

/** Sihirbazı açar ve "Devam" ile adım 2'ye geçer (varsayılan önizleme gelmiş). */
async function openStepTwo(options: OpenOptions = {}) {
  const opened = await openWizard(options);
  await opened.user.click(within(opened.dialog).getByRole('button', { name: 'Devam' }));
  await within(opened.dialog).findByRole('heading', { description: 'Adım 2/2' });
  return opened;
}

describe('Kazanıldı düğmesi', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it.each(['owner', 'sales'] as const)(
    '%s rolünde GÖNDERİLDİ teklifte iken "Kazanıldı" geçiş düğmelerinin başında gösterilir',
    async (role) => {
      mockFetch(winApi(role, { quote: () => QUOTE_041_SENT }).handler);
      renderAt(`${LIST_PATH}/${QUOTE_041_SENT.id}`);
      const panel = await findPanel(QUOTE_041_SENT.subject);

      const win = within(panel).getByRole('button', { name: 'Kazanıldı' });
      expect(
        within(win.parentElement as HTMLElement)
          .getAllByRole('button')
          .map((button) => button.textContent),
      ).toEqual(['Kazanıldı', 'Revize et', 'Kaybedildi', 'Vazgeçildi']);
    },
  );

  it.each(['finance', 'viewer'] as const)(
    '%s rolünde GÖNDERİLDİ ve REVİZYONDA teklifte iken "Kazanıldı" gösterilmez',
    async (role) => {
      mockFetch(winApi(role, { quote: () => QUOTE_041_SENT }).handler);
      renderAt(`${LIST_PATH}/${QUOTE_041_SENT.id}`);
      const panel = await findPanel(QUOTE_041_SENT.subject);
      expect(panel).toHaveTextContent('Bu teklifi yalnız görüntüleyebilirsiniz.');
      expect(screen.queryByRole('button', { name: 'Kazanıldı' })).not.toBeInTheDocument();
    },
  );

  it.each(['finance', 'viewer'] as const)(
    '%s rolünde REVİZYONDA teklifte iken "Kazanıldı" gösterilmez',
    async (role) => {
      mockFetch(
        winApi(role, {
          quote: () => QUOTE_040_REVISED,
          revisions: () => [REVISION_040_R0, REVISION_040_R1, REVISION_040_R2_DRAFT],
        }).handler,
      );
      renderAt(`${LIST_PATH}/${QUOTE_040_REVISED.id}`);
      const panel = await findPanel(QUOTE_040_REVISED.subject);
      expect(panel).toHaveTextContent('Bu teklifi yalnız görüntüleyebilirsiniz.');
      expect(screen.queryByRole('button', { name: 'Kazanıldı' })).not.toBeInTheDocument();
    },
  );

  it('TASLAK teklifte iken "Kazanıldı" gösterilmez', async () => {
    mockFetch(winApi('owner', { quote: () => QUOTE_041 }).handler);
    renderAt(`${LIST_PATH}/${QUOTE_041.id}`);
    await screen.findByRole('form', { name: QUOTE_041.subject });
    expect(screen.getByRole('button', { name: 'Gönder' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Kazanıldı' })).not.toBeInTheDocument();
  });

  it('REVİZYONDA formu değiştirildiğinde iken "Kazanıldı" pasif ve "Önce değişiklikleri kaydedin." ipucuna bağlı', async () => {
    mockFetch(
      winApi('sales', {
        quote: () => QUOTE_040_REVISED,
        revisions: () => [REVISION_040_R0, REVISION_040_R1, REVISION_040_R2_DRAFT],
      }).handler,
    );
    renderAt(`${LIST_PATH}/${QUOTE_040_REVISED.id}`);
    const form = await screen.findByRole('form', { name: 'Teklif' });
    const subject = await within(form).findByLabelText('Konu (zorunlu)');
    await waitFor(() => {
      expect(subject).toHaveValue(REVISION_040_R2_DRAFT.subject);
    });
    const win = within(form).getByRole('button', { name: 'Kazanıldı' });
    expect(win).toBeEnabled();
    const user = userEvent.setup();

    await user.type(subject, ' ek');

    expect(win).toBeDisabled();
    expect(win).toHaveAccessibleDescription(UNSAVED_CHANGES_HINT);
  });
});

describe('Teklifi kazan sihirbazı', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('açıldığında iken adım 1 odak tuzaklı diyalogdur: başlık "Adım 1/2" ile okunur ve odakta; müşteri, salt okunur teklif tutarı ve bugünkü kazanma tarihi gösterilir (spec 0032 Req 1: "Teklif tutarı" ve açıklaması)', async () => {
    const { dialog, requests } = await openWizard();

    expect(dialog).toHaveAttribute('aria-modal', 'true');
    const heading = within(dialog).getByRole('heading', { name: 'Teklifi kazan · TKF-2026-041' });
    expect(heading).toHaveAccessibleDescription('Adım 1/2');
    expect(heading).toHaveFocus();
    expect(terms(dialog)).toEqual({
      Müşteri: 'Dorukkaya İnşaat A.Ş.',
      // Spec 0032 Req 1 (Supersedes 0011 adım 1 "Sözleşme tutarı"; plan R7).
      'Teklif tutarı': `₺1.250.000,50Geçerli tutar (R0, gönderim 03.12.2026). ${STEP_ONE_AMOUNT_NOTE}`,
    });
    // Teklif tutarı alan değil: değiştirilemez (Req 3).
    expect(within(dialog).queryByRole('textbox')).not.toBeInTheDocument();
    const date = within(dialog).getByLabelText('Kazanma tarihi (zorunlu)');
    expect(date).toHaveValue('2026-12-06');
    expect(date).toHaveAccessibleDescription('Bugün ya da 03.12.2026 ile bugün arası.');
    expect(within(dialog).queryByRole('note')).not.toBeInTheDocument();
    expect(
      within(dialog)
        .getAllByRole('button')
        .map((button) => button.textContent),
    ).toEqual(['Devam', 'İptal']);
    expect(previews(requests)).toEqual([]);
  });

  it('REVİZYONDA teklifte iken adım 1 taslak sürümün gönderilmediğini ve sözleşme tutarının geçerli sürümden geldiğini söyler', async () => {
    mockFetch(
      winApi('owner', {
        quote: () => QUOTE_040_REVISED,
        revisions: () => [REVISION_040_R0, REVISION_040_R1, REVISION_040_R2_DRAFT],
      }).handler,
    );
    renderAt(`${LIST_PATH}/${QUOTE_040_REVISED.id}`);
    const form = await screen.findByRole('form', { name: 'Teklif' });
    const user = userEvent.setup();

    await user.click(await within(form).findByRole('button', { name: 'Kazanıldı' }));

    const dialog = await screen.findByRole('dialog', { name: 'Teklifi kazan · TKF-2026-040' });
    expect(within(dialog).getByRole('note')).toHaveTextContent(
      'R2 gönderilmedi; sözleşme tutarı R1\'in tutarıdır. Kazanınca R2 "gönderilmedi" olarak kalır.',
    );
    expect(terms(dialog)).toEqual({
      Müşteri: 'Çınar Mimarlık',
      // Spec 0032 Req 1 (Supersedes 0011 adım 1 "Sözleşme tutarı"; plan R7).
      'Teklif tutarı': `₺100.000,00Geçerli tutar (R1, gönderim 03.12.2026). ${STEP_ONE_AMOUNT_NOTE}`,
    });
    expect(within(dialog).getByLabelText('Kazanma tarihi (zorunlu)')).toHaveAccessibleDescription(
      'Bugün ya da 03.12.2026 ile bugün arası.',
    );
  });

  it('"Devam" iken önizlemeyi varsayılanlarla ister; adım 2 başlığı odakta, tek seferlik önizleme sunucunun tutarı ve toplamıyla gösterilir', async () => {
    const { dialog, requests } = await openStepTwo();

    expect(previews(requests)).toEqual([
      { date: '2026-12-06', template: 'one_time', startPeriod: '2026-12' },
    ]);
    const heading = within(dialog).getByRole('heading', { name: 'Teklifi kazan · TKF-2026-041' });
    expect(heading).toHaveAccessibleDescription('Adım 2/2');
    expect(heading).toHaveFocus();
    const group = within(dialog).getByRole('group', { name: 'Dağıtım şablonu' });
    expect(group.tagName).toBe('FIELDSET');
    expect(
      within(group)
        .getAllByRole('radio')
        .map((radio) => radio.parentElement?.textContent.trim()),
    ).toEqual(['Tek seferlik', 'Eşit aylık taksit', 'Aylık tekrarlı', 'Elle']);
    expect(within(group).getByRole('radio', { name: 'Tek seferlik' })).toBeChecked();
    expect(within(dialog).queryByLabelText('Taksit sayısı (2–12)')).not.toBeInTheDocument();
    const period = within(dialog).getByLabelText('Başlangıç dönemi');
    expect(period).toHaveValue('2026-12');
    expect(period).toHaveAccessibleDescription(
      'Kazanma ayı (Aralık 2026) ile en fazla 12 ay ilerisi.',
    );
    const table = within(dialog).getByRole('table', { name: 'Gelir planı önizlemesi' });
    expect(
      within(table)
        .getAllByRole('columnheader')
        .map((th) => [th.textContent, th.getAttribute('scope')]),
    ).toEqual([
      ['Dönem', 'col'],
      ['Tutar', 'col'],
    ]);
    expect(rows(table)).toEqual([
      ['Aralık 2026 2026-12', '₺1.250.000,50'],
      ['Toplam', '₺1.250.000,50'],
    ]);
    // Toplamın canlı bölgesi tablo dışında, her durumda DOM'da (review round 1 F-6).
    const live = dialog.querySelector('[aria-live="polite"]') as HTMLElement;
    expect(live).toHaveTextContent('Toplam ₺1.250.000,50');
    expect(within(table).getByText('₺1.250.000,50', { selector: 'tfoot td' })).not.toHaveAttribute(
      'aria-live',
    );
    expect(dialog).toHaveTextContent('Sözleşme tutarı ₺1.250.000,50 · toplam eşit');
    expect(dialog).not.toHaveTextContent(REMAINDER_NOTE);
    expect(dialog).toHaveTextContent(WIN_CONFIRM_MESSAGE);
    expect(
      within(dialog)
        .getAllByRole('button')
        .map((button) => button.textContent),
    ).toEqual(['Kazan ve iş aç', 'Geri', 'İptal']);
  });

  it('adım 2 iken dağıtım şablonu dört seçenekli radyo grubudur (Tek seferlik · Eşit aylık taksit · Aylık tekrarlı · Elle), varsayılan tek seferlik (spec 0032 Req 1, AC-1)', async () => {
    const { dialog, requests } = await openStepTwo();

    const group = within(dialog).getByRole('group', { name: 'Dağıtım şablonu' });
    expect(group.tagName).toBe('FIELDSET');
    const radios = within(group).getAllByRole('radio');
    expect(radios.map((radio) => radio.parentElement?.textContent.trim())).toEqual([
      'Tek seferlik',
      'Eşit aylık taksit',
      'Aylık tekrarlı',
      'Elle',
    ]);
    expect(radios.filter((radio) => (radio as HTMLInputElement).checked)).toEqual([
      within(group).getByRole('radio', { name: 'Tek seferlik' }),
    ]);
    expect(new Set(radios.map((radio) => radio.getAttribute('name'))).size).toBe(1);
    expect(previews(requests)).toEqual([
      { date: '2026-12-06', template: 'one_time', startPeriod: '2026-12' },
    ]);
  });

  it('eşit aylık taksit seçildiğinde iken taksit sayısını gösterir, önizlemeyi bekleyip yeniden ister ve kuruş farkı son taksitte olan satırları gösterir', async () => {
    const { dialog, requests, user } = await openStepTwo();

    await user.click(within(dialog).getByRole('radio', { name: 'Eşit aylık taksit' }));
    // İstek hemen gitmez: PREVIEW_DEBOUNCE_MS sonra.
    expect(previews(requests)).toHaveLength(1);

    const table = within(dialog).getByRole('table', { name: 'Gelir planı önizlemesi' });
    await waitFor(() => {
      expect(rows(table)).toEqual([
        ['Aralık 2026 2026-12', '₺416.666,83'],
        ['Ocak 2027 2027-01', '₺416.666,83'],
        ['Şubat 2027 2027-02', '₺416.666,84'],
        ['Toplam', '₺1.250.000,50'],
      ]);
    });
    expect(previews(requests).at(-1)).toEqual({
      date: '2026-12-06',
      template: 'equal_installments',
      installments: '3',
      startPeriod: '2026-12',
    });
    expect(within(dialog).getByLabelText('Taksit sayısı (2–12)')).toHaveValue(3);
    expect(dialog).toHaveTextContent(REMAINDER_NOTE);
    expect(dialog).toHaveTextContent('Sözleşme tutarı ₺1.250.000,50 · toplam eşit');
  });

  it('girdiler art arda değiştiğinde iken son isteğin yanıtı kazanır; geç gelen eski yanıt atılır', async () => {
    const four = deferred();
    const two = deferred();
    const { dialog, requests, user } = await openStepTwo({
      preview: async (request) => {
        const search = await previewParams(request);
        if (search.get('installments') === '4') return four.promise;
        if (search.get('installments') === '2') return two.promise;
        return json(
          200,
          search.get('template') === 'equal_installments' ? PREVIEW_THREE : PREVIEW_ONE_TIME,
        );
      },
    });
    await user.click(within(dialog).getByRole('radio', { name: 'Eşit aylık taksit' }));
    const table = within(dialog).getByRole('table', { name: 'Gelir planı önizlemesi' });
    await waitFor(() => {
      expect(rows(table)).toHaveLength(4);
    });
    const installments = within(dialog).getByLabelText('Taksit sayısı (2–12)');

    fireEvent.change(installments, { target: { value: '4' } });
    await waitFor(() => {
      expect(previews(requests).at(-1)?.installments).toBe('4');
    });
    fireEvent.change(installments, { target: { value: '2' } });
    await waitFor(() => {
      expect(previews(requests).at(-1)?.installments).toBe('2');
    });
    two.resolve(json(200, PREVIEW_TWO));
    await waitFor(() => {
      expect(rows(table)).toEqual([
        ['Aralık 2026 2026-12', '₺625.000,25'],
        ['Ocak 2027 2027-01', '₺625.000,25'],
        ['Toplam', '₺1.250.000,50'],
      ]);
    });
    four.resolve(json(200, PREVIEW_FOUR));
    await new Promise((resolve) => setTimeout(resolve, 50));

    expect(rows(table)).toHaveLength(3);
    expect(within(table).queryByText('₺312.500,11')).not.toBeInTheDocument();
  });

  it('girdi değişip önizleme henüz gelmediğinde iken "Kazan ve iş aç" pasif; ekranda olmayan planla kayıt isteği gitmez, yeni önizleme gelince etkinleşir', async () => {
    const six = deferred();
    const { dialog, requests, user } = await openStepTwo({
      preview: async (request) => {
        const search = await previewParams(request);
        if (search.get('installments') === '6') return six.promise;
        return json(
          200,
          search.get('template') === 'equal_installments' ? PREVIEW_THREE : PREVIEW_ONE_TIME,
        );
      },
    });
    await user.click(within(dialog).getByRole('radio', { name: 'Eşit aylık taksit' }));
    await within(dialog).findByText('₺416.666,84');
    const win = within(dialog).getByRole('button', { name: 'Kazan ve iş aç' });
    expect(win).not.toHaveAttribute('aria-disabled');

    // Debounce penceresi: ekranda hâlâ 3 taksitlik önizleme var.
    fireEvent.change(within(dialog).getByLabelText('Taksit sayısı (2–12)'), {
      target: { value: '6' },
    });
    expect(win).toHaveAttribute('aria-disabled', 'true');
    await user.click(win);
    // İstek yolda.
    await waitFor(() => {
      expect(previews(requests).at(-1)?.installments).toBe('6');
    });
    expect(win).toHaveAttribute('aria-disabled', 'true');
    await user.click(win);
    expect(writes(requests)).toHaveLength(0);

    six.resolve(json(200, PREVIEW_TWO));
    await within(dialog).findAllByText('₺625.000,25');
    await waitFor(() => {
      expect(win).not.toHaveAttribute('aria-disabled');
    });
  });

  it('önizleme alınamadığında iken "Kazan ve iş aç" pasif; plan gösterilmeden kayıt isteği gitmez, yeniden deneme başarılı olunca etkinleşir', async () => {
    let fail = false;
    const { dialog, requests, user } = await openStepTwo({
      preview: async (request) => {
        const search = await previewParams(request);
        if (fail) return problem(500, 'Hata');
        return json(
          200,
          search.get('template') === 'equal_installments' ? PREVIEW_THREE : PREVIEW_ONE_TIME,
        );
      },
    });
    fail = true;
    await user.click(within(dialog).getByRole('radio', { name: 'Eşit aylık taksit' }));
    await within(dialog).findByText(PREVIEW_ERROR_MESSAGE);
    // Toplamın canlı bölgesi hata durumunda da DOM'da ve boş; düzelince duyurulur (round 2 F-1).
    const live = dialog.querySelector('[aria-live="polite"]');
    expect(live).toBeInTheDocument();
    expect(live).toBeEmptyDOMElement();
    const win = within(dialog).getByRole('button', { name: 'Kazan ve iş aç' });
    expect(win).toHaveAttribute('aria-disabled', 'true');
    await user.click(win);
    expect(writes(requests)).toHaveLength(0);

    fail = false;
    await user.click(within(dialog).getByRole('button', { name: 'Önizlemeyi yeniden dene' }));
    await within(dialog).findByText('₺416.666,84');
    expect(dialog.querySelector('[aria-live="polite"]')).toBe(live);
    expect(live).toHaveTextContent('Toplam ₺1.250.000,50');
    await waitFor(() => {
      expect(win).not.toHaveAttribute('aria-disabled');
    });
  });

  it("kazanma tarihi sunucuda reddedildiğinde iken adım 1'de kalır, mesaj tarih alanının altında ve odak alanda", async () => {
    const message = 'Kazanma tarihi gönderim tarihinden (03.12.2026) önce olamaz.';
    const { dialog, user } = await openWizard({
      preview: () =>
        json(400, { title: 'Doğrulama hatası', status: 400, errors: { Date: [message] } }),
    });
    const date = within(dialog).getByLabelText('Kazanma tarihi (zorunlu)');
    fireEvent.change(date, { target: { value: '2026-12-02' } });

    await user.click(within(dialog).getByRole('button', { name: 'Devam' }));

    await waitFor(() => {
      expect(date).toHaveAttribute('aria-invalid', 'true');
    });
    expect(date).toHaveAccessibleDescription(message);
    expect(date).toHaveClass('is-invalid');
    expect(date).toHaveFocus();
    expect(within(dialog).getByRole('heading', { description: 'Adım 1/2' })).toBeInTheDocument();
    expect(within(dialog).queryByRole('table')).not.toBeInTheDocument();
  });

  it('adım 2 alanları reddedildiğinde iken hatalar alanların altında, önizleme yerine "Önizleme için hataları düzeltin."; "Kazan ve iş aç" istek göndermez', async () => {
    const installmentsError = 'Taksit sayısı 2 ile 12 arasında olmalı.';
    const periodError = 'Başlangıç dönemi kazanma ayından önce olamaz.';
    const { dialog, requests, user } = await openStepTwo({
      preview: async (request) => {
        const search = await previewParams(request);
        if (search.get('installments') === '13') {
          return json(400, {
            title: 'Doğrulama hatası',
            status: 400,
            errors: { Installments: [installmentsError], StartPeriod: [periodError] },
          });
        }
        return json(
          200,
          search.get('template') === 'equal_installments' ? PREVIEW_THREE : PREVIEW_ONE_TIME,
        );
      },
    });
    await user.click(within(dialog).getByRole('radio', { name: 'Eşit aylık taksit' }));
    const installments = within(dialog).getByLabelText('Taksit sayısı (2–12)');
    const period = within(dialog).getByLabelText('Başlangıç dönemi');

    fireEvent.change(installments, { target: { value: '13' } });
    fireEvent.change(period, { target: { value: '2026-11' } });

    await waitFor(() => {
      expect(installments).toHaveAttribute('aria-invalid', 'true');
    });
    expect(installments).toHaveAccessibleDescription(installmentsError);
    expect(period).toHaveAttribute('aria-invalid', 'true');
    expect(period).toHaveAccessibleDescription(periodError);
    expect(dialog).toHaveTextContent(PREVIEW_INVALID_MESSAGE);
    expect(within(dialog).queryByRole('table')).not.toBeInTheDocument();
    const confirm = within(dialog).getByRole('button', { name: 'Kazan ve iş aç' });
    expect(confirm).toHaveAttribute('aria-disabled', 'true');

    await user.click(confirm);

    expect(writes(requests)).toEqual([]);
    expect(screen.getByRole('dialog')).toBeInTheDocument();
  });

  it('başlangıç dönemi elle seçilmediğinde iken kazanma tarihinin ayını izler; elle seçilince tarih değişse de korunur', async () => {
    const { dialog, requests, user } = await openWizard();
    fireEvent.change(within(dialog).getByLabelText('Kazanma tarihi (zorunlu)'), {
      target: { value: '2026-11-20' },
    });
    await user.click(within(dialog).getByRole('button', { name: 'Devam' }));
    await within(dialog).findByRole('heading', { description: 'Adım 2/2' });
    expect(previews(requests).at(-1)?.startPeriod).toBe('2026-11');
    const period = within(dialog).getByLabelText('Başlangıç dönemi');
    expect(period).toHaveValue('2026-11');
    expect(period).toHaveAccessibleDescription(
      'Kazanma ayı (Kasım 2026) ile en fazla 12 ay ilerisi.',
    );

    fireEvent.change(period, { target: { value: '2027-01' } });
    await waitFor(() => {
      expect(previews(requests).at(-1)?.startPeriod).toBe('2027-01');
    });
    await user.click(within(dialog).getByRole('button', { name: 'Geri' }));
    const date = within(dialog).getByLabelText('Kazanma tarihi (zorunlu)');
    // Geri: girdiler korunur.
    expect(date).toHaveValue('2026-11-20');
    fireEvent.change(date, { target: { value: '2026-12-04' } });
    await user.click(within(dialog).getByRole('button', { name: 'Devam' }));
    await within(dialog).findByRole('heading', { description: 'Adım 2/2' });

    expect(previews(requests).at(-1)).toEqual({
      date: '2026-12-04',
      template: 'one_time',
      startPeriod: '2027-01',
    });
    expect(within(dialog).getByLabelText('Başlangıç dönemi')).toHaveValue('2027-01');
  });

  it('"Kazan ve iş aç" iken "Kaydediliyor…" gösterir ve düğmeleri kapatır; başarıda paneli KAZANILDI açar, liste ve özeti yeniler', async () => {
    const response = deferred();
    const { dialog, requests, user } = await openStepTwo({ win: () => response.promise });
    await user.click(within(dialog).getByRole('radio', { name: 'Eşit aylık taksit' }));
    await waitFor(() => {
      expect(previews(requests).at(-1)?.template).toBe('equal_installments');
    });
    await within(dialog).findByText('₺416.666,84');
    const listLoads = requests.filter((r) => r.path === '/api/quotes').length;
    const summaryLoads = requests.filter((r) => r.path === '/api/quotes/summary').length;

    await user.click(within(dialog).getByRole('button', { name: 'Kazan ve iş aç' }));

    expect(within(dialog).getByRole('button', { name: 'Kaydediliyor…' })).toBeDisabled();
    expect(within(dialog).getByRole('button', { name: 'Geri' })).toBeDisabled();
    expect(within(dialog).getByRole('button', { name: 'İptal' })).toBeDisabled();
    expect(within(dialog).getByLabelText('Taksit sayısı (2–12)')).toBeDisabled();
    expect(dialog).toHaveAttribute('aria-busy', 'true');
    // Kaydedilirken Esc sihirbazı kapatmaz.
    await user.keyboard('{Escape}');
    expect(screen.getByRole('dialog')).toBeInTheDocument();
    expect(writes(requests).map((r) => [r.path, r.body])).toEqual([
      [
        `/api/quotes/${QUOTE_041_SENT.id}/win`,
        {
          date: '2026-12-06',
          template: 'equal_installments',
          startPeriod: '2026-12',
          installments: 3,
          version: QUOTE_041_SENT.version,
        },
      ],
    ]);

    response.resolve(json(200, QUOTE_041_WON));

    await waitFor(() => {
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    });
    const panel = await findPanel(QUOTE_041_SENT.subject);
    expect(within(panel).getByText(/^KAZANILDI/)).toHaveClass('sk-badge-success');
    expect(within(panel).queryByRole('button', { name: 'Kazanıldı' })).not.toBeInTheDocument();
    await waitFor(() => {
      expect(requests.filter((r) => r.path === '/api/quotes').length).toBeGreaterThan(listLoads);
    });
    expect(requests.filter((r) => r.path === '/api/quotes/summary').length).toBeGreaterThan(
      summaryLoads,
    );
  });

  it('kayıt başarısız olduğunda iken "Teklif kazanılamadı…" uyarısı odakta; girdiler korunur ve yeniden denenebilir', async () => {
    const { dialog, requests, user } = await openStepTwo({ win: () => problem(500, 'Hata') });
    await user.click(within(dialog).getByRole('radio', { name: 'Eşit aylık taksit' }));
    await within(dialog).findByText('₺416.666,84');

    await user.click(within(dialog).getByRole('button', { name: 'Kazan ve iş aç' }));

    const alert = await within(dialog).findByRole('alert');
    expect(alert).toHaveTextContent(WIN_ERROR_MESSAGE);
    expect(alert).toHaveClass('cs-alert-danger');
    expect(alert).toHaveFocus();
    expect(alert).not.toHaveTextContent('500');
    expect(within(dialog).getByRole('radio', { name: 'Eşit aylık taksit' })).toBeChecked();
    expect(within(dialog).getByLabelText('Taksit sayısı (2–12)')).toHaveValue(3);
    expect(within(dialog).getByLabelText('Başlangıç dönemi')).toHaveValue('2026-12');
    expect(within(dialog).getByRole('button', { name: 'Kazan ve iş aç' })).toBeEnabled();
    expect(writes(requests)).toHaveLength(1);
  });

  it('teklif bu arada değiştiğinde iken çakışma uyarısı ve "Teklifi yeniden aç" gösterir; düğmeler kapanır, yeniden açınca teklif sunucudan yüklenir', async () => {
    const { dialog, requests, user } = await openStepTwo({
      win: () =>
        json(409, {
          title: 'Çakışma',
          status: 409,
          code: 'quote.concurrency_conflict',
        }),
    });

    await user.click(within(dialog).getByRole('button', { name: 'Kazan ve iş aç' }));

    const alert = await within(dialog).findByRole('alert');
    expect(alert).toHaveTextContent(TRANSITION_CONFLICT_MESSAGE);
    expect(alert).toHaveClass('cs-alert-warning');
    expect(alert).toHaveFocus();
    for (const name of ['Kazan ve iş aç', 'Geri', 'İptal']) {
      expect(within(dialog).getByRole('button', { name })).toBeDisabled();
    }
    const quoteLoads = requests.filter((r) => r.path === `/api/quotes/${QUOTE_041_SENT.id}`).length;

    await user.click(within(alert).getByRole('button', { name: 'Teklifi yeniden aç' }));

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    await waitFor(() => {
      expect(
        requests.filter((r) => r.path === `/api/quotes/${QUOTE_041_SENT.id}`).length,
      ).toBeGreaterThan(quoteLoads);
    });
  });

  it.each(['quote.invalid_transition', 'quote.concurrency_conflict'])(
    "önizleme %s ile reddedildiğinde iken adım 1'de çakışma uyarısı gösterir",
    async (code) => {
      const { dialog, user } = await openWizard({
        preview: () => json(409, { title: 'Çakışma', status: 409, code }),
      });

      await user.click(within(dialog).getByRole('button', { name: 'Devam' }));

      const alert = await within(dialog).findByRole('alert');
      expect(alert).toHaveTextContent(TRANSITION_CONFLICT_MESSAGE);
      expect(within(alert).getByRole('button', { name: 'Teklifi yeniden aç' })).toBeVisible();
      expect(within(dialog).getByRole('heading', { description: 'Adım 1/2' })).toBeInTheDocument();
    },
  );

  it('İptal edildiğinde iken hiçbir şey yazılmaz; odak "Kazanıldı" düğmesine döner, teklif GÖNDERİLDİ kalır', async () => {
    const { dialog, panel, trigger, requests, user } = await openStepTwo();
    await user.click(within(dialog).getByRole('radio', { name: 'Eşit aylık taksit' }));

    await user.click(within(dialog).getByRole('button', { name: 'İptal' }));

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(trigger).toHaveFocus();
    expect(within(panel).getByText('GÖNDERİLDİ')).toBeInTheDocument();
    expect(writes(requests)).toEqual([]);
    expect(requests.some((r) => r.path.endsWith('/win'))).toBe(false);
  });

  it('Esc tuşunda iken yalnız sihirbaz kapanır (panel açık kalır), hiçbir şey yazılmaz ve odak "Kazanıldı" düğmesine döner', async () => {
    const { trigger, requests, user } = await openWizard();

    await user.keyboard('{Escape}');

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(trigger).toHaveFocus();
    expect(
      screen.getByRole('heading', { level: 3, name: QUOTE_041_SENT.subject }),
    ).toBeInTheDocument();
    expect(writes(requests)).toEqual([]);
  });

  it('klavyeyle iken baştan sona tamamlanır: Tab diyalog içinde döner, adım değişince odak başlığa gider', async () => {
    const { dialog, requests, user } = await openWizard({ win: () => json(200, QUOTE_041_WON) });
    const date = within(dialog).getByLabelText('Kazanma tarihi (zorunlu)');
    const next = within(dialog).getByRole('button', { name: 'Devam' });
    const cancel = within(dialog).getByRole('button', { name: 'İptal' });

    // Adım 1: başlık → tarih → Devam → İptal → (başa) tarih; Shift+Tab sondan döner.
    await user.tab();
    expect(date).toHaveFocus();
    await user.tab();
    expect(next).toHaveFocus();
    await user.tab();
    expect(cancel).toHaveFocus();
    await user.tab();
    expect(date).toHaveFocus();
    await user.tab({ shift: true });
    expect(cancel).toHaveFocus();
    await user.tab({ shift: true });
    expect(next).toHaveFocus();

    await user.keyboard('{Enter}');

    const heading = await within(dialog).findByRole('heading', { description: 'Adım 2/2' });
    expect(heading).toHaveFocus();
    // Başlıktan Shift+Tab diyalogdan çıkmaz: son düğmeye gider.
    await user.tab({ shift: true });
    expect(within(dialog).getByRole('button', { name: 'İptal' })).toHaveFocus();
    await user.tab();
    expect(within(dialog).getByRole('radio', { name: 'Tek seferlik' })).toHaveFocus();
    await user.tab();
    expect(within(dialog).getByLabelText('Başlangıç dönemi')).toHaveFocus();
    await user.tab();
    const confirm = within(dialog).getByRole('button', { name: 'Kazan ve iş aç' });
    expect(confirm).toHaveFocus();

    await user.keyboard('{Enter}');

    await waitFor(() => {
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    });
    expect(writes(requests).map((r) => r.path)).toEqual([`/api/quotes/${QUOTE_041_SENT.id}/win`]);
    expect(
      await screen.findByRole('heading', { level: 3, name: QUOTE_041_SENT.subject }),
    ).toHaveFocus();
  });
});

/** Sahte sunucu: aylık tekrarlıda 12 ay önizlemesi, diğerlerinde varsayılanlar. */
async function recurringPreview(request: Request) {
  const search = await previewParams(request);
  if (search.get('template') === 'recurring') return json(200, PREVIEW_RECURRING_12);
  return json(
    200,
    search.get('template') === 'equal_installments' ? PREVIEW_THREE : PREVIEW_ONE_TIME,
  );
}

describe('Teklifi kazan sihirbazı · aylık tekrarlı (spec 0032)', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('aylık tekrarlı seçildiğinde iken aylık bedel bilgi kutusu, "Ay sayısı (2–24)" varsayılan 12 ve başlangıç dönemi gösterilir; önizleme sunucunun satırları, "Toplam · sözleşme tutarı" ve "12 ay × ₺45.000,00 = ₺540.000,00" ile görünür (Req 2, 3, 7; AC-2)', async () => {
    const { dialog, requests, user } = await openStepTwo({
      quote: QUOTE_041_MONTHLY,
      preview: recurringPreview,
    });

    await user.click(within(dialog).getByRole('radio', { name: 'Aylık tekrarlı' }));

    expect(dialog).toHaveTextContent(
      'Aylık bedel ₺45.000,00 — teklifin geçerli tutarı (R0). Sözleşme tutarı = aylık bedel × ay sayısı.',
    );
    const months = within(dialog).getByLabelText('Ay sayısı (2–24)');
    expect(months).toHaveValue(12);
    expect(months).toHaveAttribute('min', '2');
    expect(months).toHaveAttribute('max', '24');
    expect(within(dialog).queryByLabelText('Taksit sayısı (2–12)')).not.toBeInTheDocument();
    expect(within(dialog).getByLabelText('Başlangıç dönemi')).toHaveValue('2026-12');
    const table = within(dialog).getByRole('table', { name: 'Gelir planı önizlemesi' });
    await waitFor(() => {
      expect(rows(table)).toHaveLength(13);
    });
    expect(rows(table)[0]).toEqual(['Aralık 2026 2026-12', '₺45.000,00']);
    expect(rows(table)[11]).toEqual(['Kasım 2027 2027-11', '₺45.000,00']);
    expect(rows(table)[12]).toEqual(['Toplam · sözleşme tutarı', '₺540.000,00']);
    expect(dialog).toHaveTextContent('12 ay × ₺45.000,00 = ₺540.000,00');
    expect(dialog).not.toHaveTextContent(REMAINDER_NOTE);
    expect(previews(requests).at(-1)).toEqual({
      date: '2026-12-06',
      template: 'recurring',
      installments: '12',
      startPeriod: '2026-12',
    });
    expect(dialog.querySelector('[aria-live="polite"]')).toHaveTextContent('Toplam ₺540.000,00');
    await waitFor(() => {
      expect(within(dialog).getByRole('button', { name: 'Kazan ve iş aç' })).not.toHaveAttribute(
        'aria-disabled',
      );
    });
  });

  it('aylık tekrarlı girdileri reddedildiğinde iken mesajlar ay sayısı ve başlangıç dönemi alanlarının altında (aria-invalid, aria-describedby), önizleme yerine "Hataları düzeltince önizleme görünür."; "Kazan ve iş aç" istek göndermez (Req 3, 7; AC-3)', async () => {
    const monthsError = 'Ay sayısı 2 ile 24 arasında olmalı.';
    const periodError = 'Başlangıç dönemi kazanma ayından önce olamaz.';
    const { dialog, requests, user } = await openStepTwo({
      quote: QUOTE_041_MONTHLY,
      preview: async (request) => {
        const search = await previewParams(request);
        if (search.get('installments') === '25') {
          return json(400, {
            title: 'Doğrulama hatası',
            status: 400,
            errors: { '$.installments': [monthsError], startPeriod: [periodError] },
          });
        }
        return recurringPreview(request);
      },
    });
    await user.click(within(dialog).getByRole('radio', { name: 'Aylık tekrarlı' }));
    const months = within(dialog).getByLabelText('Ay sayısı (2–24)');
    const period = within(dialog).getByLabelText('Başlangıç dönemi');

    fireEvent.change(months, { target: { value: '25' } });
    fireEvent.change(period, { target: { value: '2026-11' } });

    await waitFor(() => {
      expect(months).toHaveAttribute('aria-invalid', 'true');
    });
    expect(months).toHaveAccessibleDescription(monthsError);
    expect(months).toHaveClass('is-invalid');
    expect(period).toHaveAttribute('aria-invalid', 'true');
    expect(period).toHaveAccessibleDescription(periodError);
    const table = within(dialog).getByRole('table', { name: 'Gelir planı önizlemesi' });
    expect(rows(table)).toEqual([[RECURRING_INVALID_MESSAGE]]);
    expect(dialog).not.toHaveTextContent('× ₺45.000,00 =');
    const confirm = within(dialog).getByRole('button', { name: 'Kazan ve iş aç' });
    expect(confirm).toHaveAttribute('aria-disabled', 'true');

    await user.click(confirm);

    expect(writes(requests)).toEqual([]);
    expect(screen.getByRole('dialog')).toBeInTheDocument();
  });
});

/** Süresiz bilgi kutusu (spec 0033 Req 1). */
const OPEN_ENDED_INFO =
  'Aylık bedel ₺45.000,00 — teklifin geçerli tutarı (R0). Süresiz: her ay plana bir ay eklenir; sözleşme tutarı planlanan tutardır.';

/** Sahte sunucu: süresizde ilk plan (12 ay), diğerlerinde aylık tekrarlı sahtesi. */
async function openEndedPreview(request: Request) {
  const search = await previewParams(request);
  if (search.get('template') === 'recurring_open_ended') return json(200, PREVIEW_OPEN_ENDED_12);
  return recurringPreview(request);
}

/** Adım 2'de "Aylık tekrarlı"yı seçer (Süre varsayılan Bitişli) ve önizlemesini bekler. */
async function openRecurring(options: OpenOptions = {}) {
  const opened = await openStepTwo({
    quote: QUOTE_041_MONTHLY,
    preview: openEndedPreview,
    ...options,
  });
  await opened.user.click(within(opened.dialog).getByRole('radio', { name: 'Aylık tekrarlı' }));
  await waitFor(() => {
    expect(previews(opened.requests).at(-1)?.template).toBe('recurring');
  });
  return opened;
}

describe('Teklifi kazan sihirbazı · aylık tekrarlı Süre: Bitişli · Süresiz (spec 0033)', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('aylık tekrarlı seçildiğinde iken "Süre" radyo grubu (Bitişli · Süresiz) görünür, varsayılan Bitişli; Bitişli 0032 ekranı ve isteğidir (ay sayısı, bilgi kutusu, "Toplam · sözleşme tutarı"); diğer şablonlarda Süre grubu yok (Req 1; AC-1)', async () => {
    const { dialog, requests, user } = await openStepTwo({
      quote: QUOTE_041_MONTHLY,
      preview: openEndedPreview,
    });
    expect(within(dialog).queryByRole('group', { name: 'Süre' })).not.toBeInTheDocument();

    await user.click(within(dialog).getByRole('radio', { name: 'Aylık tekrarlı' }));

    const group = within(dialog).getByRole('group', { name: 'Süre' });
    expect(group.tagName).toBe('FIELDSET');
    expect(
      within(group)
        .getAllByRole('radio')
        .map((radio) => [
          radio.parentElement?.textContent.trim(),
          (radio as HTMLInputElement).checked,
        ]),
    ).toEqual([
      ['Bitişli', true],
      ['Süresiz', false],
    ]);
    expect(dialog).toHaveTextContent(
      'Aylık bedel ₺45.000,00 — teklifin geçerli tutarı (R0). Sözleşme tutarı = aylık bedel × ay sayısı.',
    );
    expect(within(dialog).getByLabelText('Ay sayısı (2–24)')).toHaveValue(12);
    const table = within(dialog).getByRole('table', { name: 'Gelir planı önizlemesi' });
    await waitFor(() => {
      expect(rows(table).at(-1)).toEqual(['Toplam · sözleşme tutarı', '₺540.000,00']);
    });
    expect(dialog).toHaveTextContent('12 ay × ₺45.000,00 = ₺540.000,00');
    expect(dialog).not.toHaveTextContent('sonra her ay');
    expect(dialog).not.toHaveTextContent('(planlanan)');
    expect(previews(requests).at(-1)).toEqual({
      date: '2026-12-06',
      template: 'recurring',
      installments: '12',
      startPeriod: '2026-12',
    });

    for (const name of ['Tek seferlik', 'Eşit aylık taksit', 'Elle']) {
      await user.click(within(dialog).getByRole('radio', { name }));
      expect(within(dialog).queryByRole('group', { name: 'Süre' })).not.toBeInTheDocument();
    }
  });

  it('Süresiz seçildiğinde iken ay sayısı alanı DOM\'dan kalkar, bilgi kutusu süresiz metnini söyler; önizleme sunucunun ilk plan satırlarını, "Toplam · ilk 12 ay (planlanan)" ve "12 ay × ₺45.000,00 = ₺540.000,00 · sonra her ay +₺45.000,00" ile gösterir; istek ay sayısı taşımaz (Req 1, 2; AC-1)', async () => {
    const { dialog, requests, user } = await openRecurring();

    await user.click(within(dialog).getByRole('radio', { name: 'Süresiz' }));

    expect(within(dialog).getByRole('radio', { name: 'Süresiz' })).toBeChecked();
    expect(within(dialog).getByRole('radio', { name: 'Bitişli' })).not.toBeChecked();
    expect(within(dialog).getByRole('radio', { name: 'Aylık tekrarlı' })).toBeChecked();
    expect(within(dialog).queryByLabelText('Ay sayısı (2–24)')).not.toBeInTheDocument();
    expect(within(dialog).queryByRole('spinbutton')).not.toBeInTheDocument();
    expect(dialog).toHaveTextContent(OPEN_ENDED_INFO);
    expect(dialog).not.toHaveTextContent('Sözleşme tutarı = aylık bedel × ay sayısı.');
    expect(within(dialog).getByLabelText('Başlangıç dönemi')).toHaveValue('2026-12');
    const table = within(dialog).getByRole('table', { name: 'Gelir planı önizlemesi' });
    await waitFor(() => {
      expect(rows(table).at(-1)).toEqual(['Toplam · ilk 12 ay (planlanan)', '₺540.000,00']);
    });
    expect(rows(table)).toHaveLength(13);
    expect(rows(table)[0]).toEqual(['Aralık 2026 2026-12', '₺45.000,00']);
    expect(rows(table)[11]).toEqual(['Kasım 2027 2027-11', '₺45.000,00']);
    expect(dialog).toHaveTextContent('12 ay × ₺45.000,00 = ₺540.000,00 · sonra her ay +₺45.000,00');
    expect(dialog).not.toHaveTextContent('Toplam · sözleşme tutarı');
    await waitFor(() => {
      expect(previews(requests).at(-1)).toEqual({
        date: '2026-12-06',
        template: 'recurring_open_ended',
        startPeriod: '2026-12',
      });
    });
    expect(dialog.querySelector('p[aria-live="polite"]')).toHaveTextContent('Toplam ₺540.000,00');
    await waitFor(() => {
      expect(within(dialog).getByRole('button', { name: 'Kazan ve iş aç' })).not.toHaveAttribute(
        'aria-disabled',
      );
    });
  });

  it('Süresizde iken ay sayısı ve planlanan tutar sunucunun yanıtından gelir: geçen ay başlangıçlı 13 satırlık planda "Toplam · ilk 13 ay (planlanan)" ve "13 ay × ₺45.000,00 = ₺585.000,00" (önyüz çarpmaz; Req 2–3, yasak 7)', async () => {
    const periods = ['2026-11', ...PREVIEW_OPEN_ENDED_12.lines.map((line) => line.period)];
    const thirteen = {
      contractAmount: '585000.00',
      lines: periods.map((period) => ({ period, amount: '45000.00' })),
      total: '585000.00',
      difference: '0.00',
    };
    const { dialog, user } = await openRecurring({
      preview: async (request) => {
        const search = await previewParams(request);
        return search.get('template') === 'recurring_open_ended'
          ? json(200, thirteen)
          : recurringPreview(request);
      },
    });

    await user.click(within(dialog).getByRole('radio', { name: 'Süresiz' }));

    const table = within(dialog).getByRole('table', { name: 'Gelir planı önizlemesi' });
    await waitFor(() => {
      expect(rows(table).at(-1)).toEqual(['Toplam · ilk 13 ay (planlanan)', '₺585.000,00']);
    });
    expect(rows(table)[0]).toEqual(['Kasım 2026 2026-11', '₺45.000,00']);
    expect(dialog).toHaveTextContent('13 ay × ₺45.000,00 = ₺585.000,00 · sonra her ay +₺45.000,00');
  });

  it('Süresiz seçiliyken kaydedilince iken kazanma isteği şablonu recurring_open_ended olarak, ay sayısı olmadan taşır (bitişlide girilmiş ay sayısı gitmez) (Req 1, 10; AC-1)', async () => {
    const { dialog, requests, user } = await openRecurring({
      win: () => json(200, QUOTE_041_WON),
    });
    fireEvent.change(within(dialog).getByLabelText('Ay sayısı (2–24)'), {
      target: { value: '18' },
    });
    await user.click(within(dialog).getByRole('radio', { name: 'Süresiz' }));
    const confirm = within(dialog).getByRole('button', { name: 'Kazan ve iş aç' });
    await waitFor(() => {
      expect(previews(requests).at(-1)?.template).toBe('recurring_open_ended');
    });
    await waitFor(() => {
      expect(confirm).not.toHaveAttribute('aria-disabled');
    });

    await user.click(confirm);

    await waitFor(() => {
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    });
    expect(writes(requests).map((r) => [r.path, r.body])).toEqual([
      [
        `/api/quotes/${QUOTE_041_SENT.id}/win`,
        {
          date: '2026-12-06',
          template: 'recurring_open_ended',
          startPeriod: '2026-12',
          version: QUOTE_041_SENT.version,
        },
      ],
    ]);
  });

  it('Bitişli/Süresiz ve şablon değiştirip dönünce ve "Geri" ile adım 1\'e gidip gelince girdiler korunur (ay sayısı, başlangıç dönemi, Süre seçimi) (Req 1; 0032 Req 8 deseni)', async () => {
    const { dialog, user } = await openRecurring();
    const radio = (name: string) => within(dialog).getByRole('radio', { name });
    fireEvent.change(within(dialog).getByLabelText('Ay sayısı (2–24)'), {
      target: { value: '18' },
    });
    fireEvent.change(within(dialog).getByLabelText('Başlangıç dönemi'), {
      target: { value: '2027-02' },
    });

    await user.click(radio('Süresiz'));
    expect(within(dialog).queryByLabelText('Ay sayısı (2–24)')).not.toBeInTheDocument();
    expect(within(dialog).getByLabelText('Başlangıç dönemi')).toHaveValue('2027-02');
    await user.click(radio('Bitişli'));
    expect(within(dialog).getByLabelText('Ay sayısı (2–24)')).toHaveValue(18);
    expect(within(dialog).getByLabelText('Başlangıç dönemi')).toHaveValue('2027-02');

    await user.click(radio('Süresiz'));
    await user.click(radio('Eşit aylık taksit'));
    expect(within(dialog).getByLabelText('Taksit sayısı (2–12)')).toHaveValue(3);
    await user.click(radio('Aylık tekrarlı'));
    expect(radio('Süresiz')).toBeChecked();
    expect(within(dialog).queryByLabelText('Ay sayısı (2–24)')).not.toBeInTheDocument();

    await user.click(within(dialog).getByRole('button', { name: 'Geri' }));
    await within(dialog).findByRole('heading', { description: 'Adım 1/2' });
    await user.click(within(dialog).getByRole('button', { name: 'Devam' }));
    await within(dialog).findByRole('heading', { description: 'Adım 2/2' });

    expect(radio('Aylık tekrarlı')).toBeChecked();
    expect(radio('Süresiz')).toBeChecked();
    expect(within(dialog).getByLabelText('Başlangıç dönemi')).toHaveValue('2027-02');
    await user.click(radio('Bitişli'));
    expect(within(dialog).getByLabelText('Ay sayısı (2–24)')).toHaveValue(18);
  });

  it('klavyeyle iken Süre grubu ok tuşlarıyla seçilir; Süresizde Tab ay sayısını atlayıp başlangıç dönemine gider, Bitişlide ay sayısı odak sırasındadır (Accessibility; AC-1, AC-8)', async () => {
    const { dialog, user } = await openRecurring();
    const fixed = within(dialog).getByRole('radio', { name: 'Bitişli' });
    const open = within(dialog).getByRole('radio', { name: 'Süresiz' });

    // Şablon grubundan Tab Süre grubunun seçili radyosuna, oradan ay sayısına.
    within(dialog).getByRole('radio', { name: 'Aylık tekrarlı' }).focus();
    await user.tab();
    expect(fixed).toHaveFocus();
    await user.tab();
    expect(within(dialog).getByLabelText('Ay sayısı (2–24)')).toHaveFocus();
    await user.tab({ shift: true });
    expect(fixed).toHaveFocus();

    await user.keyboard('{ArrowRight}');

    expect(open).toBeChecked();
    expect(open).toHaveFocus();
    expect(within(dialog).queryByLabelText('Ay sayısı (2–24)')).not.toBeInTheDocument();
    await user.tab();
    expect(within(dialog).getByLabelText('Başlangıç dönemi')).toHaveFocus();
    await user.tab({ shift: true });
    expect(open).toHaveFocus();

    await user.keyboard('{ArrowLeft}');

    expect(fixed).toBeChecked();
    expect(within(dialog).getByLabelText('Ay sayısı (2–24)')).toHaveValue(12);
  });
});

/** Elle şablon: sözleşme tutarı (041'in geçerli tutarı, ₺1.250.000,50). */
const CONTRACT = '1250000.50';
const AMOUNT_MIN = 'Tutar en az ₺0,01 olmalı.';
const PERIOD_BEFORE = 'Dönem kazanma ayından önce olamaz.';
const PERIOD_DUPLICATE = 'Her dönem bir kez kullanılabilir.';

function totalMessage(word: 'kalan' | 'fazla', amount: string) {
  return `Satırların toplamı sözleşme tutarına eşit olmalı (${word} ${amount}).`;
}

/** Sunucunun elle önizlemesi (200; satır hataları `errors`'ta — plan R3). */
function manualPreview(total: string, difference: string, errors?: Record<string, string[]>) {
  return {
    contractAmount: CONTRACT,
    lines: [],
    total,
    difference,
    ...(errors === undefined ? {} : { errors }),
  };
}

/** İlk satır (dönem kazanma ayı, tutar boş): toplam 0, kalanın tamamı ve satır hatası. */
const MANUAL_INITIAL = manualPreview('0.00', CONTRACT, {
  'lines[0].amount': [AMOUNT_MIN],
  lines: [totalMessage('kalan', '₺1.250.000,50')],
});

/**
 * Elle önizleme sahtesi: satırlar (`dönem=tutar|…`) → sunucunun yanıtı; tabloda olmayan girdide
 * ilk durumun yanıtı. Diğer şablonlar varsayılan önizlemeler.
 */
function manualServer(table: Record<string, unknown>): Handler {
  return async (request) => {
    const body = (await request.clone().json()) as {
      template: string;
      lines?: { period: string; amount: string }[];
    };
    if (body.template !== 'manual') {
      return json(200, body.template === 'equal_installments' ? PREVIEW_THREE : PREVIEW_ONE_TIME);
    }
    const key = (body.lines ?? []).map((line) => `${line.period}=${line.amount}`).join('|');
    return json(200, table[key] ?? MANUAL_INITIAL);
  };
}

/** Adım 2'de "Elle"yi seçer ve ilk önizlemeyi bekler. */
async function openManual(options: OpenOptions = {}) {
  const opened = await openStepTwo(options);
  await opened.user.click(within(opened.dialog).getByRole('radio', { name: 'Elle' }));
  await waitFor(() => {
    expect(previews(opened.requests).at(-1)?.template).toBe('manual');
  });
  const summary = opened.dialog.querySelector('[aria-live="polite"]') as HTMLElement;
  await waitFor(() => {
    expect(summary).toHaveTextContent('Satır toplamı');
  });
  return { ...opened, summary };
}

/** Elle satır tablosunun satırları: dönem ve tutar alanlarının değerleri. */
function manualRows(dialog: HTMLElement) {
  const table = within(dialog).getByRole('table', { name: 'Gelir planı satırları' });
  return within(table)
    .getAllByRole('row')
    .slice(1)
    .map((row) => [...row.querySelectorAll('input')].map((input) => input.value));
}

describe('Teklifi kazan sihirbazı · elle (spec 0032)', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('elle seçildiğinde iken ipucu ve "Gelir planı satırları" tablosu bir satırla açılır (dönem kazanma ayı, tutar boş); alanlar satır numarasıyla etiketli, tek satırda "Sil" kapalı; önizleme isteği yalnız satırları taşır; özet sunucunun toplamını ve kalanını gösterir (Req 4, 6, 7)', async () => {
    const { dialog, requests, summary } = await openManual({
      preview: manualServer({}),
    });

    expect(dialog).toHaveTextContent(
      'Her satıra bir dönem ve kuruşlu tutar girin. Dönem kazanma ayı (Aralık 2026) ile en fazla 23 ay ilerisi; her dönem bir kez. En fazla 24 satır.',
    );
    const table = within(dialog).getByRole('table', { name: 'Gelir planı satırları' });
    expect(
      within(table)
        .getAllByRole('columnheader')
        .map((th) => th.textContent),
    ).toEqual(['Dönem', 'Tutar', 'İşlem']);
    expect(manualRows(dialog)).toEqual([['2026-12', '']]);
    const period = within(dialog).getByLabelText('1. satır dönemi');
    expect(period).toHaveAttribute('type', 'month');
    const amount = within(dialog).getByLabelText('1. satır tutarı');
    expect(amount).toHaveAttribute('inputmode', 'decimal');
    expect(within(dialog).getByRole('button', { name: '1. satırı sil' })).toBeDisabled();
    expect(within(dialog).getByRole('button', { name: 'Satır ekle' })).toBeEnabled();
    // Elle şablonda başlangıç dönemi ve önizleme tablosu yok: satır tablosu önizlemenin yerini tutar.
    expect(within(dialog).queryByLabelText('Başlangıç dönemi')).not.toBeInTheDocument();
    expect(
      within(dialog).queryByRole('table', { name: 'Gelir planı önizlemesi' }),
    ).not.toBeInTheDocument();
    const body = requests.filter((r) => r.path.endsWith('/win-preview')).at(-1)?.body;
    expect(body).toEqual({
      date: '2026-12-06',
      template: 'manual',
      lines: [{ period: '2026-12', amount: '' }],
    });
    expect(summary.tagName).toBe('DL');
    expect(terms(summary)).toEqual({
      'Satır toplamı': '₺0,00',
      'Sözleşme tutarı': '₺1.250.000,50',
      Kalan: '₺1.250.000,50',
    });
    // Alan değiştirilmeden ve kayıt denenmeden satır hatası ve toplam uyarısı görünmez.
    expect(amount).not.toHaveAttribute('aria-invalid');
    expect(dialog).not.toHaveTextContent(AMOUNT_MIN);
    expect(within(dialog).queryByRole('alert')).not.toBeInTheDocument();
    expect(dialog).toHaveTextContent(MANUAL_SORT_NOTE);
    expect(within(dialog).getByRole('button', { name: 'Kazan ve iş aç' })).toHaveAttribute(
      'aria-disabled',
      'true',
    );
  });

  it('"Satır ekle" iken yeni satır önceki satırın sonraki ayı ve sunucunun pozitif kalanıyla ("500.000,20") gelir, odak yeni satırın dönem alanında; silince odak bir önceki satırın dönem alanına gider ve tek satırda "Sil" yeniden kapanır (Req 4, AC-7, Accessibility)', async () => {
    const { dialog, requests, summary, user } = await openManual({
      preview: manualServer({
        '2026-12=750.000,30': manualPreview('750000.30', '500000.20', {
          lines: [totalMessage('kalan', '₺500.000,20')],
        }),
        '2026-12=750.000,30|2027-01=500.000,20': manualPreview(CONTRACT, '0.00'),
      }),
    });
    fireEvent.change(within(dialog).getByLabelText('1. satır tutarı'), {
      target: { value: '750.000,30' },
    });
    await waitFor(() => {
      expect(terms(summary).Kalan).toBe('₺500.000,20');
    });

    await user.click(within(dialog).getByRole('button', { name: 'Satır ekle' }));

    expect(manualRows(dialog)).toEqual([
      ['2026-12', '750.000,30'],
      ['2027-01', '500.000,20'],
    ]);
    expect(within(dialog).getByLabelText('2. satır dönemi')).toHaveFocus();
    expect(within(dialog).getByLabelText('2. satır tutarı')).toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: '1. satırı sil' })).toBeEnabled();
    expect(within(dialog).getByRole('button', { name: '2. satırı sil' })).toBeEnabled();
    await waitFor(() => {
      expect(terms(summary)).toEqual({
        'Satır toplamı': '₺1.250.000,50',
        'Sözleşme tutarı': '₺1.250.000,50',
        Kalan: '₺0,00 · toplam eşit',
      });
    });
    expect(requests.filter((r) => r.path.endsWith('/win-preview')).at(-1)?.body).toEqual({
      date: '2026-12-06',
      template: 'manual',
      lines: [
        { period: '2026-12', amount: '750.000,30' },
        { period: '2027-01', amount: '500.000,20' },
      ],
    });

    await user.click(within(dialog).getByRole('button', { name: '2. satırı sil' }));

    expect(manualRows(dialog)).toEqual([['2026-12', '750.000,30']]);
    expect(within(dialog).getByLabelText('1. satır dönemi')).toHaveFocus();
    expect(within(dialog).getByRole('button', { name: '1. satırı sil' })).toBeDisabled();
  });

  it('"Satır ekle" iken önizleme henüz yeni girdilerle gelmediyse eski kalan önerilmez, tutar boş gelir; yeni önizleme gelince özet güncellenir (Req 4; review round 1 L-3)', async () => {
    const late = deferred();
    const server = manualServer({});
    const { dialog, summary, user } = await openManual({
      preview: async (request) => {
        const body = (await request.clone().json()) as {
          template: string;
          lines?: { period: string; amount: string }[];
        };
        if (body.template === 'manual' && body.lines?.[0]?.amount === '750.000,30') {
          return late.promise;
        }
        return server(request);
      },
    });
    expect(terms(summary).Kalan).toBe('₺1.250.000,50');

    fireEvent.change(within(dialog).getByLabelText('1. satır tutarı'), {
      target: { value: '750.000,30' },
    });
    await user.click(within(dialog).getByRole('button', { name: 'Satır ekle' }));

    expect(manualRows(dialog)).toEqual([
      ['2026-12', '750.000,30'],
      ['2027-01', ''],
    ]);
    late.resolve(
      new Response(
        JSON.stringify(
          manualPreview('750000.30', '500000.20', {
            'lines[1].amount': [AMOUNT_MIN],
            lines: [totalMessage('kalan', '₺500.000,20')],
          }),
        ),
        { status: 200, headers: { 'Content-Type': 'application/json' } },
      ),
    );
    await waitFor(() => {
      expect(terms(summary).Kalan).toBe('₺500.000,20');
    });
    expect(manualRows(dialog)[1]).toEqual(['2027-01', '']);
  });

  it('"Satır ekle" iken sonraki ay kazanma ayından 23 aydan fazla ileriyse ya da önceki dönem boşsa yeni satırın dönemi boş; kalan pozitif değilse (fazla) tutar boş gelir (Req 4, AC-7)', async () => {
    const { dialog, summary, user } = await openManual({
      preview: manualServer({
        '2028-11=1.350.000,50': manualPreview('1350000.50', '-100000.00', {
          lines: [totalMessage('fazla', '₺100.000,00')],
        }),
      }),
    });
    // Kazanma ayı 2026-12: +23 ay 2028-11 (sınırda), sonraki ay sınır dışı.
    fireEvent.change(within(dialog).getByLabelText('1. satır dönemi'), {
      target: { value: '2028-11' },
    });
    fireEvent.change(within(dialog).getByLabelText('1. satır tutarı'), {
      target: { value: '1.350.000,50' },
    });
    await waitFor(() => {
      expect(terms(summary).Fazla).toBe('₺100.000,00');
    });

    await user.click(within(dialog).getByRole('button', { name: 'Satır ekle' }));
    await user.click(within(dialog).getByRole('button', { name: 'Satır ekle' }));

    expect(manualRows(dialog)).toEqual([
      ['2028-11', '1.350.000,50'],
      ['', ''],
      ['', ''],
    ]);
    expect(within(dialog).getByLabelText('3. satır dönemi')).toHaveFocus();
  });

  it('24 satırda iken "Satır ekle" kapalı ve "En fazla 24 satır eklenebilir." açıklamasına bağlı; dönemler kazanma ayından ardışık ilerler (Req 4, AC-6; mockup #kazan-elle-24-satir)', async () => {
    const { dialog, user } = await openManual({ preview: manualServer({}) });
    const add = within(dialog).getByRole('button', { name: 'Satır ekle' });
    expect(add).not.toHaveAccessibleDescription();
    expect(dialog).not.toHaveTextContent(MANUAL_LIMIT_MESSAGE);

    for (let i = 0; i < 23; i += 1) await user.click(add);

    const values = manualRows(dialog);
    expect(values).toHaveLength(24);
    expect(values[0]?.[0]).toBe('2026-12');
    expect(values[1]?.[0]).toBe('2027-01');
    expect(values[23]?.[0]).toBe('2028-11');
    expect(add).toBeDisabled();
    expect(add).toHaveAccessibleDescription(MANUAL_LIMIT_MESSAGE);
    expect(within(dialog).getByLabelText('24. satır dönemi')).toHaveFocus();
    expect(within(dialog).getByRole('button', { name: '24. satırı sil' })).toBeEnabled();

    await user.click(within(dialog).getByRole('button', { name: '24. satırı sil' }));

    expect(add).toBeEnabled();
    expect(dialog).not.toHaveTextContent(MANUAL_LIMIT_MESSAGE);
    expect(within(dialog).getByLabelText('23. satır dönemi')).toHaveFocus();
  });

  it.each([
    ['eksik', '750000.30', '500000.20', 'Kalan', '₺500.000,20', 'kalan'],
    ['fazla', '1350000.50', '-100000.00', 'Fazla', '₺100.000,00', 'fazla'],
  ] as const)(
    'toplam %s iken özet sunucunun farkını gösterir; kayıt denenince toplam uyarısı role="alert" ile görünür ve kazanma isteği gitmez (Req 6, AC-5)',
    async (_case, total, difference, term, shown, word) => {
      const message = totalMessage(word, shown);
      const { dialog, requests, summary, user } = await openManual({
        preview: manualServer({
          '2026-12=1': manualPreview(total, difference, { lines: [message] }),
        }),
        win: () => json(200, QUOTE_041_WON),
      });
      fireEvent.change(within(dialog).getByLabelText('1. satır tutarı'), {
        target: { value: '1' },
      });
      await waitFor(() => {
        expect(terms(summary)).toEqual({
          'Satır toplamı': formatAmountFull(total),
          'Sözleşme tutarı': '₺1.250.000,50',
          [term]: shown,
        });
      });
      expect(summary).toHaveAttribute('aria-live', 'polite');
      expect(within(dialog).queryByRole('alert')).not.toBeInTheDocument();
      const confirm = within(dialog).getByRole('button', { name: 'Kazan ve iş aç' });
      expect(confirm).toHaveAttribute('aria-disabled', 'true');

      await user.click(confirm);

      const alert = await within(dialog).findByRole('alert');
      expect(alert).toHaveTextContent(message);
      expect(alert).toHaveClass('cs-alert-danger');
      expect(writes(requests)).toEqual([]);
      expect(screen.getByRole('dialog')).toBeInTheDocument();
    },
  );

  it('satır hataları iken mesaj alan değiştirilince ya da kayıt denenince ilgili satır alanının altında görünür (aria-invalid, aria-describedby); anahtarlar büyük/küçük harf duyarsız eşlenir; "Kazan ve iş aç" istek göndermez, odak ilk hatalı alana (Req 5, AC-6; mockup #kazan-elle-hata)', async () => {
    const rowsError = manualPreview(CONTRACT, '0.00', {
      'Lines[0].Period': [PERIOD_BEFORE],
      '$.lines[2].period': [PERIOD_DUPLICATE],
      'lines[2].amount': [AMOUNT_MIN],
    });
    const { dialog, requests, summary, user } = await openManual({
      preview: manualServer({
        '2026-11=375.000,15': rowsError,
        '2026-11=375.000,15|2027-01=875.000,35|2027-01=0,00': rowsError,
      }),
    });
    const period1 = within(dialog).getByLabelText('1. satır dönemi');
    fireEvent.change(period1, { target: { value: '2026-11' } });
    fireEvent.change(within(dialog).getByLabelText('1. satır tutarı'), {
      target: { value: '375.000,15' },
    });
    await waitFor(() => {
      expect(period1).toHaveAttribute('aria-invalid', 'true');
    });
    expect(period1).toHaveAccessibleDescription(PERIOD_BEFORE);
    expect(period1).toHaveClass('is-invalid');
    await user.click(within(dialog).getByRole('button', { name: 'Satır ekle' }));
    await user.click(within(dialog).getByRole('button', { name: 'Satır ekle' }));
    // 3. satırın önerilen dönemi 2027-01; 2. satır aynı döneme çekilir (tekrarlanan dönem).
    fireEvent.change(within(dialog).getByLabelText('2. satır dönemi'), {
      target: { value: '2027-01' },
    });
    fireEvent.change(within(dialog).getByLabelText('2. satır tutarı'), {
      target: { value: '875.000,35' },
    });
    fireEvent.change(within(dialog).getByLabelText('3. satır tutarı'), {
      target: { value: '0,00' },
    });
    const period3 = within(dialog).getByLabelText('3. satır dönemi');
    const amount3 = within(dialog).getByLabelText('3. satır tutarı');
    await waitFor(() => {
      expect(amount3).toHaveAccessibleDescription(AMOUNT_MIN);
    });
    // 3. satırın dönemi önerildi, kullanıcı değiştirmedi: hata kayıt denenene kadar gizli.
    expect(period3).toHaveValue('2027-01');
    expect(period3).not.toHaveAttribute('aria-invalid');
    expect(dialog).not.toHaveTextContent(PERIOD_DUPLICATE);
    expect(within(dialog).getByLabelText('2. satır dönemi')).not.toHaveAttribute('aria-invalid');

    await user.click(within(dialog).getByRole('button', { name: 'Kazan ve iş aç' }));

    expect(period3).toHaveAttribute('aria-invalid', 'true');
    expect(period3).toHaveAccessibleDescription(PERIOD_DUPLICATE);
    expect(amount3).toHaveAttribute('aria-invalid', 'true');
    expect(amount3).toHaveClass('is-invalid');
    expect(period1).toHaveFocus();
    expect(writes(requests)).toEqual([]);
    expect(screen.getByRole('dialog')).toBeInTheDocument();
    // Satır hatası varken fark 0 olsa da "· toplam eşit" onayı yok (mockup #kazan-elle-hata; review round 1 L-4).
    expect(terms(summary).Kalan).toBe('₺0,00');
  });

  it('kazanma sunucuda satır hatasıyla reddedildiğinde iken mesaj ilgili satırın alanının altında, odak o alanda; satır tablosu ve girdiler yerinde kalır (Req 9)', async () => {
    const amountError = 'Tutar en çok 2 ondalık olabilir.';
    const { dialog, requests, user } = await openManual({
      preview: manualServer({
        '2026-12=1.250.000,50': manualPreview(CONTRACT, '0.00'),
      }),
      win: () =>
        json(400, {
          title: 'Doğrulama hatası',
          status: 400,
          errors: { 'Lines[0].Amount': [amountError] },
        }),
    });
    const amount = within(dialog).getByLabelText('1. satır tutarı');
    fireEvent.change(amount, { target: { value: '1.250.000,50' } });
    const confirm = within(dialog).getByRole('button', { name: 'Kazan ve iş aç' });
    await waitFor(() => {
      expect(confirm).not.toHaveAttribute('aria-disabled');
    });

    await user.click(confirm);

    await waitFor(() => {
      expect(amount).toHaveAttribute('aria-invalid', 'true');
    });
    expect(amount).toHaveAccessibleDescription(amountError);
    await waitFor(() => {
      expect(amount).toHaveFocus();
    });
    expect(manualRows(dialog)).toEqual([['2026-12', '1.250.000,50']]);
    expect(writes(requests)).toHaveLength(1);
  });

  it('klavyeyle iken elle satır tablosu baştan sona doldurulup kaydedilir: şablon, dönem, tutar, "Satır ekle", yeni satır, "Kazan ve iş aç" (AC-11)', async () => {
    const { dialog, requests, user } = await openStepTwo({
      preview: manualServer({
        '2026-12=375.000,15': manualPreview('375000.15', '875000.35', {
          lines: [totalMessage('kalan', '₺875.000,35')],
        }),
        '2026-12=375.000,15|2027-01=875.000,35': manualPreview(CONTRACT, '0.00'),
      }),
      win: () => json(200, QUOTE_041_WON),
    });
    const oneTime = within(dialog).getByRole('radio', { name: 'Tek seferlik' });
    await user.tab();
    expect(oneTime).toHaveFocus();
    // Radyo grubunda ok tuşları seçimi değiştirir: Tek seferlik → … → Elle.
    await user.keyboard('{ArrowDown}{ArrowDown}{ArrowDown}');
    const manualRadio = within(dialog).getByRole('radio', { name: 'Elle' });
    expect(manualRadio).toBeChecked();
    await user.tab();
    expect(within(dialog).getByLabelText('1. satır dönemi')).toHaveFocus();
    await user.tab();
    expect(within(dialog).getByLabelText('1. satır tutarı')).toHaveFocus();
    await user.keyboard('375.000,15');
    // Tek satırın "Sil"i kapalı: Tab onu atlar.
    await user.tab();
    const add = within(dialog).getByRole('button', { name: 'Satır ekle' });
    expect(add).toHaveFocus();
    await waitFor(() => {
      expect(dialog.querySelector('[aria-live="polite"]')).toHaveTextContent('Kalan₺875.000,35');
    });
    await user.keyboard('{Enter}');
    expect(within(dialog).getByLabelText('2. satır dönemi')).toHaveFocus();
    expect(manualRows(dialog)).toEqual([
      ['2026-12', '375.000,15'],
      ['2027-01', '875.000,35'],
    ]);
    const confirm = within(dialog).getByRole('button', { name: 'Kazan ve iş aç' });
    await waitFor(() => {
      expect(confirm).not.toHaveAttribute('aria-disabled');
    });
    await user.tab();
    expect(within(dialog).getByLabelText('2. satır tutarı')).toHaveFocus();
    await user.tab();
    expect(within(dialog).getByRole('button', { name: '2. satırı sil' })).toHaveFocus();
    await user.tab();
    expect(add).toHaveFocus();
    await user.tab();
    expect(confirm).toHaveFocus();

    await user.keyboard('{Enter}');

    await waitFor(() => {
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    });
    expect(writes(requests).map((r) => [r.path, r.body])).toEqual([
      [
        `/api/quotes/${QUOTE_041_SENT.id}/win`,
        {
          date: '2026-12-06',
          template: 'manual',
          lines: [
            { period: '2026-12', amount: '375.000,15' },
            { period: '2027-01', amount: '875.000,35' },
          ],
          version: QUOTE_041_SENT.version,
        },
      ],
    ]);
  });
});

/** Dört şablonun önizlemesi: elle şablonda tek satır tam tutarla toplam eşit. */
const allTemplates: Handler = async (request) => {
  const search = await previewParams(request);
  if (search.get('template') === 'manual') {
    return manualServer({ '2026-12=1.250.000,50': manualPreview(CONTRACT, '0.00') })(request);
  }
  return recurringPreview(request);
};

describe('Teklifi kazan sihirbazı · şablon geçişi ve kayıt isteği (spec 0032)', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('şablon değiştirip geri dönünce ve "Geri" ile adım 1\'e gidip gelince her şablonun girdileri korunur (taksit, ay sayısı, başlangıç dönemi, elle satırlar) (Req 8, AC-7)', async () => {
    const { dialog, user } = await openStepTwo({ preview: allTemplates });
    const radio = (name: string) => within(dialog).getByRole('radio', { name });

    await user.click(radio('Eşit aylık taksit'));
    fireEvent.change(within(dialog).getByLabelText('Taksit sayısı (2–12)'), {
      target: { value: '5' },
    });
    fireEvent.change(within(dialog).getByLabelText('Başlangıç dönemi'), {
      target: { value: '2027-02' },
    });
    await user.click(radio('Aylık tekrarlı'));
    const months = within(dialog).getByLabelText('Ay sayısı (2–24)');
    expect(months).toHaveValue(12);
    fireEvent.change(months, { target: { value: '18' } });
    await user.click(radio('Elle'));
    fireEvent.change(within(dialog).getByLabelText('1. satır tutarı'), {
      target: { value: '1.250.000,50' },
    });
    await user.click(within(dialog).getByRole('button', { name: 'Satır ekle' }));
    fireEvent.change(within(dialog).getByLabelText('2. satır dönemi'), {
      target: { value: '2027-06' },
    });

    await user.click(radio('Eşit aylık taksit'));
    expect(within(dialog).getByLabelText('Taksit sayısı (2–12)')).toHaveValue(5);
    expect(within(dialog).getByLabelText('Başlangıç dönemi')).toHaveValue('2027-02');
    await user.click(radio('Aylık tekrarlı'));
    expect(within(dialog).getByLabelText('Ay sayısı (2–24)')).toHaveValue(18);
    await user.click(radio('Elle'));
    expect(manualRows(dialog)).toEqual([
      ['2026-12', '1.250.000,50'],
      ['2027-06', ''],
    ]);

    await user.click(within(dialog).getByRole('button', { name: 'Geri' }));
    await within(dialog).findByRole('heading', { description: 'Adım 1/2' });
    await user.click(within(dialog).getByRole('button', { name: 'Devam' }));
    await within(dialog).findByRole('heading', { description: 'Adım 2/2' });

    expect(radio('Elle')).toBeChecked();
    expect(manualRows(dialog)).toEqual([
      ['2026-12', '1.250.000,50'],
      ['2027-06', ''],
    ]);
    await user.click(radio('Aylık tekrarlı'));
    expect(within(dialog).getByLabelText('Ay sayısı (2–24)')).toHaveValue(18);
    await user.click(radio('Eşit aylık taksit'));
    expect(within(dialog).getByLabelText('Taksit sayısı (2–12)')).toHaveValue(5);
  });

  it.each([
    ['Tek seferlik', { date: '2026-12-06', template: 'one_time', startPeriod: '2026-12' }],
    [
      'Eşit aylık taksit',
      {
        date: '2026-12-06',
        template: 'equal_installments',
        startPeriod: '2026-12',
        installments: 3,
      },
    ],
    [
      'Aylık tekrarlı',
      { date: '2026-12-06', template: 'recurring', startPeriod: '2026-12', installments: 12 },
    ],
    [
      'Elle',
      {
        date: '2026-12-06',
        template: 'manual',
        lines: [{ period: '2026-12', amount: '1.250.000,50' }],
      },
    ],
  ] as const)(
    '"%s" seçiliyken kaydedilince iken kazanma isteği yalnız seçili şablonun alanlarını taşır (taksit/ay sayısı yalnız eşit taksit ve aylık tekrarlıda, satırlar yalnız elle şablonda) (Req 8, AC-7)',
    async (label, expected) => {
      const { dialog, requests, user } = await openStepTwo({
        preview: allTemplates,
        win: () => json(200, QUOTE_041_WON),
      });
      // Her şablonun girdisi dolu: kaydedilen yalnız seçili olanınki.
      await user.click(within(dialog).getByRole('radio', { name: 'Elle' }));
      fireEvent.change(within(dialog).getByLabelText('1. satır tutarı'), {
        target: { value: '1.250.000,50' },
      });
      await user.click(within(dialog).getByRole('radio', { name: 'Aylık tekrarlı' }));
      await user.click(within(dialog).getByRole('radio', { name: 'Eşit aylık taksit' }));
      await user.click(within(dialog).getByRole('radio', { name: label }));
      const confirm = within(dialog).getByRole('button', { name: 'Kazan ve iş aç' });
      await waitFor(() => {
        expect(previews(requests).at(-1)?.template).toBe(expected.template);
      });
      await waitFor(() => {
        expect(confirm).not.toHaveAttribute('aria-disabled');
      });

      await user.click(confirm);

      await waitFor(() => {
        expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
      });
      expect(writes(requests).map((r) => [r.path, r.body])).toEqual([
        [`/api/quotes/${QUOTE_041_SENT.id}/win`, { ...expected, version: QUOTE_041_SENT.version }],
      ]);
    },
  );
});
