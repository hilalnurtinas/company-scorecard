import { act, fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { CINAR, customerPage, SELVI, withOrganization } from '../test/customers';
import { deferred, json, mockFetch, problem, type Handler } from '../test/fetch';
import {
  DORUKKAYA,
  GIZEM,
  QUOTE_040,
  QUOTE_041,
  QUOTE_041_SENT,
  quotePage,
  SELIM,
  SUMMARY_NONE,
} from '../test/quotes';
import { freezeClock, NOW, renderAt, signIn } from '../test/render';
import { PICKER_DEBOUNCE_MS } from './CustomerPicker';
import { DECISION_HINT_APPROVED } from './QuoteDecisionSection';
import {
  CONFLICT_MESSAGE,
  NOT_FOUND_MESSAGE,
  SAVE_ERROR_MESSAGE,
  UNSAVED_CHANGES_HINT,
} from './QuotePanel';

type Role = 'owner' | 'sales' | 'finance' | 'viewer';

const LIST_PATH = '/teklif-hatti/teklifler';
const NEW_PATH = `${LIST_PATH}/yeni`;
const QUOTE_PATH = `${LIST_PATH}/${QUOTE_041.id}`;
const CUSTOMERS = [DORUKKAYA, CINAR, SELVI];

const CREATED = {
  ...QUOTE_041,
  id: 'c0000042-0000-4000-8000-000000000042',
  number: 'TKF-2026-042',
  subject: 'Toplantı salonu ses sistemi',
  amount: '86500.00',
  amountWhole: '86500',
  assigneeId: SELIM.id,
  assigneeName: SELIM.name,
  version: 1,
};

interface Recorded {
  method: string;
  path: string;
  search: URLSearchParams;
  body: unknown;
}

/**
 * URL ve metoda göre yanıt veren sahte teklif API'si; giden istekleri kaydeder.
 * Müşteri araması unvanda küçük harfle arar (katlama sunucunun işi; burada yalnız süzme).
 */
function quoteApi(
  role: Role,
  options: {
    quotes?: Record<string, unknown>;
    quote?: Handler;
    write?: Handler;
    customerTotal?: number;
  } = {},
) {
  const requests: Recorded[] = [];
  const handler: Handler = async (request) => {
    const url = new URL(request.url);
    const path = url.pathname;
    const body: unknown = request.method === 'GET' ? undefined : await request.clone().json();
    requests.push({ method: request.method, path, search: url.searchParams, body });
    if (request.method !== 'GET') {
      return options.write !== undefined ? options.write(request) : problem(500, 'Sunucu hatası');
    }
    if (path === '/api/organizations/current/assignees') return json(200, [GIZEM, SELIM]);
    if (path === '/api/customers') {
      if (options.customerTotal === 0) return json(200, customerPage([]));
      const search = url.searchParams.get('search')?.toLocaleLowerCase('tr-TR') ?? '';
      const items = CUSTOMERS.filter((c) => c.title.toLocaleLowerCase('tr-TR').includes(search));
      return json(200, customerPage(items, search === '' ? 62 : items.length));
    }
    if (path === '/api/quotes') return json(200, quotePage([QUOTE_041, QUOTE_040]));
    if (path === '/api/quotes/summary') return json(200, SUMMARY_NONE);
    if (path.endsWith('/history')) return json(200, []);
    if (options.quote !== undefined) return options.quote(request);
    const id = path.split('/').at(-1) ?? '';
    const quote = options.quotes?.[id];
    return quote !== undefined ? json(200, quote) : problem(404, 'Bulunamadı');
  };
  return { handler: withOrganization(role, handler), requests };
}

function writes(requests: Recorded[]) {
  return requests.filter((r) => r.method !== 'GET');
}

/** Müşteri alanına yazar ve arama bekleme süresini sahte saatle ilerletir. */
function typeCustomer(input: HTMLElement, value: string) {
  vi.useFakeTimers({ toFake: ['Date', 'setTimeout', 'clearTimeout'] });
  vi.setSystemTime(NOW);
  fireEvent.change(input, { target: { value } });
  act(() => {
    vi.advanceTimersByTime(PICKER_DEBOUNCE_MS);
  });
  vi.useRealTimers();
  freezeClock();
}

function formValues(form: HTMLElement) {
  return {
    customer: within(form).getByLabelText('Müşteri (zorunlu)'),
    subject: within(form).getByLabelText('Konu (zorunlu)'),
    amount: within(form).getByLabelText('Tutar (₺, KDV hariç) (zorunlu)'),
    quoteDate: within(form).getByLabelText('Teklif tarihi (zorunlu)'),
    validUntil: within(form).getByLabelText('Geçerlilik tarihi'),
    assignee: within(form).getByLabelText('Sorumlu (zorunlu)'),
    note: within(form).getByLabelText('Not'),
  };
}

async function openQuoteAs(role: 'owner' | 'sales', write: Handler, quote: unknown = QUOTE_041) {
  const fake = quoteApi(role, { quotes: { [QUOTE_041.id]: quote }, write });
  mockFetch(fake.handler);
  renderAt(QUOTE_PATH);
  const form = await screen.findByRole('form', { name: QUOTE_041.subject });
  // Sorumlu listesi gelene kadar bekle.
  await within(form).findByRole('option', { name: SELIM.name });
  return { form, requests: fake.requests };
}

describe('QuotePanel', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('yeni teklif formu doldurulup kaydedildiğinde iken teklifi oluşturur, TKF numarasıyla gösterir ve listeyi yeniler', async () => {
    const fake = quoteApi('sales', {
      quotes: { [CREATED.id]: CREATED },
      write: () => json(201, CREATED),
    });
    mockFetch(fake.handler);
    renderAt(NEW_PATH);

    const form = await screen.findByRole('form', { name: 'Yeni teklif' });
    expect(within(form).getByRole('heading', { name: 'Yeni teklif' })).toBeInTheDocument();
    expect(form).toHaveTextContent('Numara kaydedince verilir · TASLAK');
    const fields = formValues(form);
    expect(fields.customer).toHaveFocus();
    expect(fields.customer).toHaveAccessibleDescription('Yazdıkça arar; en çok 50 sonuç.');
    expect(fields.amount).toHaveAttribute('inputmode', 'decimal');
    expect(fields.amount).toHaveAccessibleDescription('Örnek: 1.250.000,50');
    // Varsayılanlar: teklif tarihi kurumun bugünü, sorumlu oturumdaki kullanıcı.
    expect(fields.quoteDate).toHaveValue('2026-12-06');
    await waitFor(() => {
      expect(fields.assignee).toHaveDisplayValue(SELIM.name);
    });
    expect(within(form).getByRole('button', { name: 'Vazgeç' })).toBeEnabled();

    typeCustomer(fields.customer, 'dor');
    const option = await screen.findByRole('option', { name: DORUKKAYA.title });
    const user = userEvent.setup();
    await user.click(option);
    expect(fields.customer).toHaveValue(DORUKKAYA.title);
    await user.type(fields.subject, 'Toplantı salonu ses sistemi');
    await user.type(fields.amount, '86.500');
    const listLoadsBefore = fake.requests.filter((r) => r.path === '/api/quotes').length;
    await user.click(within(form).getByRole('button', { name: 'Kaydet' }));

    const saved = await screen.findByRole('form', { name: CREATED.subject });
    expect(saved).toHaveTextContent('TKF-2026-042 · R0 · TASLAK');
    expect(within(saved).getByText('TASLAK')).toHaveAttribute('class', 'sk-badge');
    expect(window.location.pathname).toBe(`${LIST_PATH}/${CREATED.id}`);
    expect(writes(fake.requests)).toEqual([
      {
        method: 'POST',
        path: '/api/quotes',
        search: expect.any(URLSearchParams) as unknown,
        body: {
          customerId: DORUKKAYA.id,
          subject: 'Toplantı salonu ses sistemi',
          // tr-TR dizesi olduğu gibi gider; ayrıştırma sunucuda (plan R3).
          amount: '86.500',
          // Ekrandaki teklif tarihi (varsayılan: kurumun bugünü) her zaman gider.
          quoteDate: '2026-12-06',
          assigneeId: SELIM.id,
        },
      },
    ]);
    expect(formValues(saved).amount).toHaveValue('86.500,00');
    expect(fake.requests.filter((r) => r.path === '/api/quotes').length).toBeGreaterThan(
      listLoadsBefore,
    );
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('yeni teklif paneli açıldığında iken form ekrana geldiği anda odak zaten Müşteri alanındadır', async () => {
    mockFetch(quoteApi('sales').handler);
    // Form DOM'a ilk girdiği anda (aynı commit, tarayıcı boyamadan önce) odaktaki öğeyi kaydet:
    // odaksız bir "açık panel" anı olmamalı (spec 0006 erişilebilirlik).
    let focusedWhenShown: Element | null | undefined;
    const observer = new MutationObserver(() => {
      if (focusedWhenShown !== undefined) return;
      if (document.querySelector('form[aria-label="Yeni teklif"]') === null) return;
      focusedWhenShown = document.activeElement;
    });
    observer.observe(document.body, { childList: true, subtree: true });
    let form: HTMLElement;
    try {
      renderAt(NEW_PATH);
      form = await screen.findByRole('form', { name: 'Yeni teklif' });
    } finally {
      observer.disconnect();
    }
    expect(focusedWhenShown).toBe(formValues(form).customer);
  });

  it('mevcut teklif paneli açıldığında iken panel ekrana geldiği anda odak zaten başlıktadır', async () => {
    mockFetch(quoteApi('owner', { quotes: { [QUOTE_041.id]: QUOTE_041 } }).handler);
    // Başlık DOM'a ilk girdiği anda (aynı commit, tarayıcı boyamadan önce) odaktaki öğeyi kaydet:
    // odaksız bir "açık panel" anı olmamalı (spec 0006 erişilebilirlik).
    const findHeading = () =>
      Array.from(document.querySelectorAll('h3')).find((h) => h.textContent === QUOTE_041.subject);
    let focusedWhenShown: Element | null | undefined;
    const observer = new MutationObserver(() => {
      if (focusedWhenShown !== undefined) return;
      if (findHeading() === undefined) return;
      focusedWhenShown = document.activeElement;
    });
    observer.observe(document.body, { childList: true, subtree: true });
    let heading: HTMLElement;
    try {
      renderAt(QUOTE_PATH);
      heading = await screen.findByRole('heading', { name: QUOTE_041.subject });
    } finally {
      observer.disconnect();
    }
    expect(focusedWhenShown).toBe(heading);
  });

  it('tüm alanlar doluyken iken tarihleri, sorumluyu ve notu da gönderir', async () => {
    const fake = quoteApi('owner', {
      quotes: { [CREATED.id]: CREATED },
      write: () => json(201, CREATED),
    });
    mockFetch(fake.handler);
    renderAt(NEW_PATH);

    const form = await screen.findByRole('form', { name: 'Yeni teklif' });
    const fields = formValues(form);
    await within(form).findByRole('option', { name: GIZEM.name });
    typeCustomer(fields.customer, 'çınar');
    const user = userEvent.setup();
    await user.click(await screen.findByRole('option', { name: CINAR.title }));
    await user.type(fields.subject, 'Kütüphane acil aydınlatma');
    await user.type(fields.amount, '1.250.000,50');
    fireEvent.change(fields.quoteDate, { target: { value: '2026-12-01' } });
    fireEvent.change(fields.validUntil, { target: { value: '2026-12-31' } });
    await user.selectOptions(fields.assignee, GIZEM.name);
    await user.type(fields.note, 'Keşif sonrası.');
    await user.click(within(form).getByRole('button', { name: 'Kaydet' }));

    await screen.findByRole('form', { name: CREATED.subject });
    expect(writes(fake.requests)[0]?.body).toEqual({
      customerId: CINAR.id,
      subject: 'Kütüphane acil aydınlatma',
      amount: '1.250.000,50',
      quoteDate: '2026-12-01',
      validUntil: '2026-12-31',
      assigneeId: GIZEM.id,
      note: 'Keşif sonrası.',
    });
  });

  it('mevcut teklif düzenlenip kaydedildiğinde iken kayıtlı değerleri gösterir, açıldığı sürümü gönderir', async () => {
    const saved = { ...QUOTE_041, amount: '1240000.00', amountWhole: '1240000', version: 5 };
    const { form, requests } = await openQuoteAs('owner', () => json(200, saved));

    expect(form).toHaveTextContent('TKF-2026-041 · R0 · TASLAK');
    expect(within(form).getByRole('heading', { name: QUOTE_041.subject })).toHaveFocus();
    const fields = formValues(form);
    expect(fields.customer).toHaveValue(DORUKKAYA.title);
    expect(fields.subject).toHaveValue(QUOTE_041.subject);
    // Saklanan tutar kuruşuyla, tr-TR (AC-4).
    expect(fields.amount).toHaveValue('1.250.000,50');
    expect(fields.quoteDate).toHaveValue('2026-12-06');
    expect(fields.validUntil).toHaveValue('2027-01-05');
    expect(fields.assignee).toHaveDisplayValue(GIZEM.name);
    expect(fields.note).toHaveValue(QUOTE_041.note);

    const user = userEvent.setup();
    await user.clear(fields.amount);
    await user.type(fields.amount, '1.240.000');
    await user.click(within(form).getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByDisplayValue('1.240.000,00')).toBeEnabled();
    expect(writes(requests).map((r) => [r.method, r.path, r.body])).toEqual([
      [
        'PUT',
        `/api/quotes/${QUOTE_041.id}`,
        {
          customerId: DORUKKAYA.id,
          subject: QUOTE_041.subject,
          amount: '1.240.000',
          quoteDate: '2026-12-06',
          validUntil: '2027-01-05',
          assigneeId: GIZEM.id,
          note: QUOTE_041.note,
          version: 4,
        },
      ],
    ]);
  });

  // Spec 0027 — AC-3, AC-4, AC-9 (mockup 0027 #teklif-panel-kaydedilmemis, #teklif-panel-goruntuleyici).
  it('TASLAK teklif formunda iken "PDF indir" taslak notuyla etkin; değişiklik kaydedilmeden pasif ve ipucu bağlı, kayıttan sonra yeniden etkin', async () => {
    const saved = { ...QUOTE_041, amount: '1240000.00', amountWhole: '1240000', version: 5 };
    const { form } = await openQuoteAs('owner', () => json(200, saved));
    const pdf = () =>
      within(form).getByRole('button', { name: "Teklif PDF'ini indir (TKF-2026-041 R0)" });

    expect(pdf()).toBeEnabled();
    expect(form).toHaveTextContent('Taslak filigranlı iner.');

    const user = userEvent.setup();
    await user.clear(formValues(form).amount);
    await user.type(formValues(form).amount, '1.240.000');

    expect(pdf()).toBeDisabled();
    expect(pdf()).toHaveAccessibleDescription(UNSAVED_CHANGES_HINT);
    // İpucu bir kez yazılır; PDF ve durum eylemleri aynı ipucuna bağlıdır (review 1 L-2).
    expect(within(form).getAllByText(UNSAVED_CHANGES_HINT)).toHaveLength(1);

    await user.click(within(form).getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByDisplayValue('1.240.000,00')).toBeEnabled();
    // Kayıttan sonra form yeni sürümle yeniden kurulur: düğme güncel formda aranır.
    const savedForm = screen.getByRole('form', { name: QUOTE_041.subject });
    expect(
      within(savedForm).getByRole('button', { name: "Teklif PDF'ini indir (TKF-2026-041 R0)" }),
    ).toBeEnabled();
  });

  // B-35 (spec 0027 VERIFY 1 F-3; mockup 0027 #teklif-panel-kaydedilmemis): ipucu "PDF indir"in yanında, tek.
  it('TASLAK teklif formunda kaydedilmemiş değişiklik varken iken "Önce değişiklikleri kaydedin." pasif "PDF indir" düğmesinin satırında bir kez görünür; PDF ve durum eylemleri ona bağlıdır', async () => {
    const { form } = await openQuoteAs('owner', () => json(500, {}));
    const pdf = () =>
      within(form).getByRole('button', { name: "Teklif PDF'ini indir (TKF-2026-041 R0)" });

    const user = userEvent.setup();
    await user.clear(formValues(form).amount);
    await user.type(formValues(form).amount, '1.240.000');

    expect(pdf()).toBeDisabled();
    expect(within(form).getAllByText(UNSAVED_CHANGES_HINT)).toHaveLength(1);
    // "Yanında": ipucu PDF düğmesinin satırında (düğmenin üst öğesi) durur, durum eylemlerinin altında değil.
    expect(pdf().parentElement).toContainElement(within(form).getByText(UNSAVED_CHANGES_HINT));
    expect(pdf()).toHaveAccessibleDescription(UNSAVED_CHANGES_HINT);
    expect(within(form).getByRole('button', { name: 'Gönder' })).toHaveAccessibleDescription(
      UNSAVED_CHANGES_HINT,
    );
  });

  it('yeni teklif formunda iken "PDF indir" yoktur', async () => {
    mockFetch(quoteApi('sales').handler);
    renderAt(NEW_PATH);

    const form = await screen.findByRole('form', { name: 'Yeni teklif' });
    expect(within(form).queryByRole('button', { name: /PDF/ })).not.toBeInTheDocument();
  });

  it.each(['finance', 'viewer'] as const)(
    '%s rolünde iken salt okunur panelde "PDF indir" vardır, yazma isteği yoktur',
    async (role) => {
      const fake = quoteApi(role, { quotes: { [QUOTE_041_SENT.id]: QUOTE_041_SENT } });
      mockFetch(fake.handler);
      renderAt(QUOTE_PATH);

      await screen.findByRole('heading', { name: QUOTE_041.subject });
      const panel = screen.getByRole('region', { name: 'Teklif' });
      const pdf = await within(panel).findByRole('button', {
        name: "Teklif PDF'ini indir (TKF-2026-041 R0)",
      });
      expect(pdf).toBeEnabled();
      expect(panel).not.toHaveTextContent('Taslak filigranlı iner.');
      expect(panel).toHaveTextContent('Bu teklifi yalnız görüntüleyebilirsiniz.');
      expect(writes(fake.requests)).toHaveLength(0);
    },
  );

  // Spec 0029 AC-2 (VERIFY 1 F-2): rol panelde bölüme doğru bağlanır — Finans ve Görüntüleyici etkin bağlantının
  // durumunu görür ama oluşturma, yenileme, geri alma düğmesi görmez; Sahip görür (karşı örnek).
  it.each([
    ['finance', false],
    ['viewer', false],
    ['owner', true],
  ] as const)(
    '%s rolünde GÖNDERİLDİ panelde iken müşteri bağlantısı düğmeleri: %s',
    async (role, writer) => {
      const active = {
        revision: 'R0',
        createdAt: '2026-12-05T07:00:00Z',
        expiresAt: '2027-01-04T07:00:00Z',
        createdByName: 'Gizem Yalın',
      };
      const fake = quoteApi(role, {
        quote: (request) =>
          new URL(request.url).pathname.endsWith('/share-link')
            ? json(200, active)
            : json(200, QUOTE_041_SENT),
      });
      mockFetch(fake.handler);
      renderAt(QUOTE_PATH);

      await screen.findByRole('heading', { name: QUOTE_041.subject });
      const panel = screen.getByRole('region', { name: 'Teklif' });
      expect(await within(panel).findByText('Etkin · R0')).toBeVisible();
      const buttons = ['Bağlantı oluştur', 'Yeni bağlantı', 'Bağlantıyı geri al'].filter(
        (name) => within(panel).queryByRole('button', { name }) !== null,
      );
      expect(buttons).toEqual(writer ? ['Yeni bağlantı', 'Bağlantıyı geri al'] : []);
      expect(writes(fake.requests)).toHaveLength(0);
    },
  );

  // Spec 0030 Req 6 (VERIFY 1 F-2): rol panelde "Müşteri kararı" bölümüne doğru bağlanır — dört rol kararı görür,
  // yol gösterici metni yalnız Sahip ve Satış görür.
  it.each([
    ['owner', true],
    ['sales', true],
    ['finance', false],
    ['viewer', false],
  ] as const)(
    '%s rolünde müşteri onaylamış GÖNDERİLDİ panelde iken yol gösterici metin: %s',
    async (role, hint) => {
      const decisions = {
        decisions: [
          {
            kind: 'approved',
            revision: QUOTE_041_SENT.currentRevision,
            name: 'Can Yıldız',
            decidedAt: '2026-12-13T11:20:00Z',
          },
        ],
      };
      const fake = quoteApi(role, {
        quote: (request) =>
          new URL(request.url).pathname.endsWith('/customer-decisions')
            ? json(200, decisions)
            : json(200, QUOTE_041_SENT),
      });
      mockFetch(fake.handler);
      renderAt(QUOTE_PATH);

      await screen.findByRole('heading', { name: QUOTE_041.subject });
      const panel = screen.getByRole('region', { name: 'Teklif' });
      expect(await within(panel).findByText('Can Yıldız')).toBeVisible();
      expect(within(panel).queryByText(DECISION_HINT_APPROVED) !== null).toBe(hint);
      expect(writes(fake.requests)).toHaveLength(0);
    },
  );

  it('kayıtlı sorumlu artık Satış değilken iken seçenek korunur ve sorumlu değiştirilmeden kaydedilir', async () => {
    const former = { id: 'dddddddd-dddd-4ddd-8ddd-dddddddddddd', name: 'Eski Satışçı' };
    const quote = { ...QUOTE_041, assigneeId: former.id, assigneeName: former.name };
    const { form, requests } = await openQuoteAs(
      'sales',
      () => json(200, { ...quote, version: 5 }),
      quote,
    );

    expect(formValues(form).assignee).toHaveDisplayValue(former.name);
    const user = userEvent.setup();
    await user.type(formValues(form).subject, ' 2');
    await user.click(within(form).getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(writes(requests)).toHaveLength(1);
    });
    expect(writes(requests)[0]?.body).toMatchObject({ assigneeId: former.id, version: 4 });
  });

  it('kurumda müşteri kartı yokken iken "Teklif için önce müşteri kartı açın" ve Müşteriler bağlantısı gösterir', async () => {
    const fake = quoteApi('owner', { customerTotal: 0 });
    mockFetch(fake.handler);
    renderAt(NEW_PATH);

    await screen.findByRole('heading', { name: 'Teklif için önce müşteri kartı açın' });
    const panel = screen.getByRole('region', { name: 'Yeni teklif' });
    expect(within(panel).getByRole('heading', { name: 'Yeni teklif' })).toBeInTheDocument();
    expect(within(panel).getByRole('button', { name: 'Paneli kapat' })).toBeEnabled();
    expect(panel).toHaveTextContent(
      'Teklif bir müşteri kartına bağlanır. Kurumunuzda henüz müşteri kartı yok.',
    );
    expect(within(panel).queryByRole('textbox')).not.toBeInTheDocument();
    expect(within(panel).queryByRole('button', { name: 'Kaydet' })).not.toBeInTheDocument();

    const user = userEvent.setup();
    await user.click(within(panel).getByRole('link', { name: 'Müşteriler sekmesine git' }));
    expect(window.location.pathname).toBe('/teklif-hatti/musteriler');
  });

  it('alanlar reddedildiğinde iken mesajı alanın altında gösterir, alanı bağlar ve ilk hatalı alana odaklanır', async () => {
    const fake = quoteApi('sales', {
      write: () =>
        json(400, {
          title: 'Doğrulama hatası',
          status: 400,
          errors: {
            Amount: ['Tutarı 1.250.000,50 biçiminde girin.'],
            Subject: ['Konu zorunludur.'],
            ValidUntil: ['Geçerlilik tarihi teklif tarihinden önce olamaz.'],
          },
        }),
    });
    mockFetch(fake.handler);
    renderAt(NEW_PATH);

    const form = await screen.findByRole('form', { name: 'Yeni teklif' });
    const fields = formValues(form);
    const user = userEvent.setup();
    fireEvent.keyDown(fields.customer, { key: 'ArrowDown' });
    await screen.findByRole('option', { name: DORUKKAYA.title });
    fireEvent.keyDown(fields.customer, { key: 'Enter' });
    await user.type(fields.amount, '1,250,000.50');
    fireEvent.change(fields.validUntil, { target: { value: '2026-12-01' } });
    await user.click(within(form).getByRole('button', { name: 'Kaydet' }));

    expect(await within(form).findByText('Konu zorunludur.')).toBeVisible();
    expect(fields.customer).not.toHaveAttribute('aria-invalid');
    expect(fields.subject).toHaveAttribute('aria-invalid', 'true');
    expect(fields.subject).toHaveAccessibleDescription('Konu zorunludur.');
    expect(fields.amount).toHaveAccessibleDescription('Tutarı 1.250.000,50 biçiminde girin.');
    expect(fields.validUntil).toHaveAccessibleDescription(
      'Geçerlilik tarihi teklif tarihinden önce olamaz.',
    );
    expect(fields.quoteDate).not.toHaveAttribute('aria-invalid');
    await waitFor(() => {
      expect(fields.subject).toHaveFocus();
    });
    // Girilen değerler korunur.
    expect(fields.amount).toHaveValue('1,250,000.50');
    expect(fields.customer).toHaveValue(DORUKKAYA.title);
  });

  it('müşteri seçilmeden ve konu boşken kaydedildiğinde iken iki alan hatasını tek sunucu yanıtıyla gösterir', async () => {
    const fake = quoteApi('sales', {
      write: () =>
        json(400, {
          title: 'Doğrulama hatası',
          status: 400,
          errors: {
            CustomerId: ['Müşteri seçin.'],
            Subject: ['Konu zorunludur.'],
          },
        }),
    });
    mockFetch(fake.handler);
    renderAt(NEW_PATH);

    const form = await screen.findByRole('form', { name: 'Yeni teklif' });
    const fields = formValues(form);
    const user = userEvent.setup();
    await user.click(within(form).getByRole('button', { name: 'Kaydet' }));

    expect(await within(form).findByText('Müşteri seçin.')).toBeVisible();
    expect(fields.customer).toHaveAttribute('aria-invalid', 'true');
    expect(fields.customer).toHaveAccessibleDescription('Müşteri seçin.');
    expect(fields.subject).toHaveAttribute('aria-invalid', 'true');
    expect(fields.subject).toHaveAccessibleDescription('Konu zorunludur.');
    await waitFor(() => {
      expect(fields.customer).toHaveFocus();
    });
    // Tek istek: seçilmemiş müşteri boş kimlikle gider, karar sunucuda.
    expect(writes(fake.requests)).toHaveLength(1);
    expect(writes(fake.requests)[0]?.body).toMatchObject({
      customerId: '00000000-0000-0000-0000-000000000000',
      subject: '',
    });
  });

  it('teklif tarihi boşken kaydedildiğinde iken istek göndermeden "Teklif tarihi zorunludur." gösterir ve alana odaklanır', async () => {
    const fake = quoteApi('sales', { write: () => json(201, CREATED) });
    mockFetch(fake.handler);
    renderAt(NEW_PATH);

    const form = await screen.findByRole('form', { name: 'Yeni teklif' });
    const fields = formValues(form);
    fireEvent.change(fields.quoteDate, { target: { value: '' } });
    const user = userEvent.setup();
    await user.click(within(form).getByRole('button', { name: 'Kaydet' }));

    expect(await within(form).findByText('Teklif tarihi zorunludur.')).toBeVisible();
    expect(fields.quoteDate).toHaveAttribute('aria-invalid', 'true');
    expect(fields.quoteDate).toHaveAccessibleDescription('Teklif tarihi zorunludur.');
    await waitFor(() => {
      expect(fields.quoteDate).toHaveFocus();
    });
    // Boş tarih sessizce sunucunun bugününe dönmez: istek gitmez.
    expect(writes(fake.requests)).toHaveLength(0);
  });

  it('teklif tarihi ekranda bugünken kaydedildiğinde iken gösterilen tarihi gönderir', async () => {
    const fake = quoteApi('sales', {
      quotes: { [CREATED.id]: CREATED },
      write: () => json(201, CREATED),
    });
    mockFetch(fake.handler);
    renderAt(NEW_PATH);

    const form = await screen.findByRole('form', { name: 'Yeni teklif' });
    const fields = formValues(form);
    expect(fields.quoteDate).toHaveValue('2026-12-06');
    typeCustomer(fields.customer, 'dor');
    const user = userEvent.setup();
    await user.click(await screen.findByRole('option', { name: DORUKKAYA.title }));
    await user.type(fields.subject, 'Toplantı salonu ses sistemi');
    await user.type(fields.amount, '86.500');
    await user.click(within(form).getByRole('button', { name: 'Kaydet' }));

    await screen.findByRole('form', { name: CREATED.subject });
    expect(writes(fake.requests)[0]?.body).toMatchObject({ quoteDate: '2026-12-06' });
  });

  it('kaydedilirken iken alanlar ve düğmeler pasif, düğme "Kaydediliyor…" ve form aria-busy olur', async () => {
    const pending = deferred();
    const { form } = await openQuoteAs('owner', () => pending.promise);

    const user = userEvent.setup();
    await user.click(within(form).getByRole('button', { name: 'Kaydet' }));

    expect(form).toHaveAttribute('aria-busy', 'true');
    expect(within(form).getByRole('button', { name: 'Kaydediliyor…' })).toBeDisabled();
    expect(within(form).getByRole('button', { name: 'Vazgeç' })).toBeDisabled();
    expect(within(form).getByRole('button', { name: 'Paneli kapat' })).toBeDisabled();
    for (const field of Object.values(formValues(form))) expect(field).toBeDisabled();

    pending.resolve(json(200, { ...QUOTE_041, version: 5 }));
    const saved = await screen.findByRole('form', { name: QUOTE_041.subject, busy: false });
    expect(within(saved).getByRole('button', { name: 'Kaydet' })).toBeEnabled();
    expect(saved).toHaveAttribute('aria-busy', 'false');
  });

  it('kayıt başarısız olduğunda iken "Teklif kaydedilemedi…" gösterir ve girilenleri korur', async () => {
    const { form } = await openQuoteAs('owner', () => problem(500, 'Sunucu hatası'));

    const user = userEvent.setup();
    const amount = formValues(form).amount;
    await user.clear(amount);
    await user.type(amount, '1.300.000');
    await user.click(within(form).getByRole('button', { name: 'Kaydet' }));

    const alert = await within(form).findByRole('alert');
    expect(alert).toHaveTextContent(SAVE_ERROR_MESSAGE);
    expect(alert).toHaveClass('cs-alert-danger');
    expect(alert).not.toHaveTextContent('500');
    expect(amount).toHaveValue('1.300.000');
    expect(within(form).getByRole('button', { name: 'Kaydet' })).toBeEnabled();
  });

  it('müşteri ya da sorumlu bulunamadığında (404) iken hangisinin olmadığını söylemeden form üstünde uyarır', async () => {
    const { form } = await openQuoteAs('owner', () => problem(404, 'Bulunamadı'));

    const user = userEvent.setup();
    await user.click(within(form).getByRole('button', { name: 'Kaydet' }));

    const alert = await within(form).findByRole('alert');
    expect(alert).toHaveTextContent(NOT_FOUND_MESSAGE);
    expect(formValues(form).subject).toHaveValue(QUOTE_041.subject);
    expect(window.location.pathname).toBe(QUOTE_PATH);
  });

  it('teklif bu arada değiştiğinde iken çakışma uyarısı gösterir, girilenleri korur ve "Teklifi yeniden aç" teklifi yeniler', async () => {
    let current = QUOTE_041;
    const fake = quoteApi('owner', {
      quote: () => json(200, current),
      write: () => {
        current = { ...QUOTE_041, subject: 'Şantiye aydınlatma projesi (rev)', version: 5 };
        return json(409, {
          title: 'Teklif değişti',
          status: 409,
          code: 'quote.concurrency_conflict',
        });
      },
    });
    mockFetch(fake.handler);
    renderAt(QUOTE_PATH);

    const form = await screen.findByRole('form', { name: QUOTE_041.subject });
    const user = userEvent.setup();
    const amount = formValues(form).amount;
    await user.clear(amount);
    await user.type(amount, '1.240.000');
    await user.click(within(form).getByRole('button', { name: 'Kaydet' }));

    const alert = await within(form).findByRole('alert');
    expect(alert).toHaveTextContent(CONFLICT_MESSAGE);
    expect(alert).toHaveClass('cs-alert-warning');
    expect(amount).toHaveValue('1.240.000');
    // Kaydedilmemiş değer varken Esc paneli kapatmaz.
    await user.keyboard('{Escape}');
    expect(window.location.pathname).toBe(QUOTE_PATH);

    await user.click(within(alert).getByRole('button', { name: 'Teklifi yeniden aç' }));
    const reopened = await screen.findByRole('form', { name: 'Şantiye aydınlatma projesi (rev)' });
    expect(formValues(reopened).amount).toHaveValue('1.250.000,50');
    expect(within(reopened).queryByRole('alert')).not.toBeInTheDocument();
    const reads = fake.requests.filter((r) => r.method === 'GET' && r.path.endsWith(QUOTE_041.id));
    expect(reads).toHaveLength(2);
  });

  it.each(['finance', 'viewer'] as const)(
    '%s rolünde iken teklif salt okunurdur: değerler metin, tutar kuruşlu, alan ve düğme yok',
    async (role) => {
      const fake = quoteApi(role, { quotes: { [QUOTE_041.id]: QUOTE_041 } });
      mockFetch(fake.handler);
      renderAt(QUOTE_PATH);

      expect(await screen.findByRole('heading', { name: QUOTE_041.subject })).toBeVisible();
      const panel = screen.getByRole('region', { name: 'Teklif' });
      expect(panel).toHaveTextContent('TKF-2026-041 · R0 · TASLAK');
      const terms = within(panel)
        .getAllByRole('term')
        .map((dt) => dt.textContent);
      const definitions = within(panel)
        .getAllByRole('definition')
        .map((dd) => dd.textContent);
      expect(terms).toEqual(['Müşteri', 'Tutar', 'Teklif tarihi', 'Geçerlilik', 'Sorumlu', 'Not']);
      expect(definitions).toEqual([
        'Dorukkaya İnşaat A.Ş.',
        '₺1.250.000,50',
        '06.12.2026',
        '05.01.2027',
        'Gizem Yalın',
        'Gece çalışması fiyata dahil.',
      ]);
      expect(panel).toHaveTextContent('Bu teklifi yalnız görüntüleyebilirsiniz.');
      expect(within(panel).queryByRole('textbox')).not.toBeInTheDocument();
      expect(within(panel).queryByRole('combobox')).not.toBeInTheDocument();
      expect(screen.queryByRole('button', { name: 'Kaydet' })).not.toBeInTheDocument();
      expect(screen.queryByRole('button', { name: 'Yeni teklif' })).not.toBeInTheDocument();
      expect(writes(fake.requests)).toHaveLength(0);
    },
  );

  it.each([
    ['finance', 'Finans'],
    ['viewer', 'Görüntüleyici'],
  ] as const)(
    '%s rolü yeni teklif adresindeyken iken "Teklif oluşturamazsınız" gösterir, düğme yok',
    async (role, label) => {
      const fake = quoteApi(role);
      mockFetch(fake.handler);
      renderAt(NEW_PATH);

      const heading = await screen.findByRole('heading', { name: 'Teklif oluşturamazsınız' });
      const panel = screen.getByRole('region', { name: 'Yeni teklif' });
      expect(panel).toContainElement(heading);
      expect(panel).toHaveTextContent(
        `Rolünüz (${label}) teklif oluşturmaya ya da değiştirmeye izin vermiyor. Sahip ya da Satış rolündeki bir kullanıcıdan isteyin.`,
      );
      expect(within(panel).queryByRole('button')).not.toBeInTheDocument();
      expect(within(panel).queryByRole('textbox')).not.toBeInTheDocument();
      expect(writes(fake.requests)).toHaveLength(0);
    },
  );

  it('teklif yüklenirken iken panel aria-busy, başlık ve altı alan iskeleti gösterir; "Paneli kapat" kapatır', async () => {
    const pending = deferred();
    const fake = quoteApi('owner', { quote: () => pending.promise });
    mockFetch(fake.handler);
    renderAt(QUOTE_PATH);

    await screen.findByText('TKF-2026-041');
    const panel = screen.getByRole('region', { name: 'Teklif' });
    expect(panel).toHaveAttribute('aria-busy', 'true');
    expect(panel.querySelectorAll('.cs-panel-head .sk-skeleton')).toHaveLength(1);
    expect(panel.querySelectorAll(':scope > div:not(.cs-panel-head) > .sk-skeleton')).toHaveLength(
      12,
    );
    expect(within(panel).queryByRole('textbox')).not.toBeInTheDocument();

    const user = userEvent.setup();
    await user.click(within(panel).getByRole('button', { name: 'Paneli kapat' }));
    expect(window.location.pathname).toBe(LIST_PATH);
    expect(screen.queryByRole('region', { name: 'Teklif' })).not.toBeInTheDocument();
  });

  it('teklif yüklenemediğinde iken "Teklif yüklenemedi" uyarısı gösterir; "Yeniden dene" teklifi yeniden ister', async () => {
    let fail = true;
    const fake = quoteApi('owner', {
      quote: () => (fail ? problem(500, 'Sunucu hatası') : json(200, QUOTE_041)),
    });
    mockFetch(fake.handler);
    renderAt(QUOTE_PATH);

    const alert = await screen.findByRole('alert');
    expect(within(alert).getByRole('heading', { name: 'Teklif yüklenemedi' })).toBeVisible();
    expect(alert).toHaveTextContent('Sunucuya ulaşılamadı. Verileriniz güvende.');
    expect(alert).not.toHaveTextContent('500');
    const panel = screen.getByRole('region', { name: 'Teklif' });
    expect(within(panel).getByRole('heading', { name: 'Teklif', level: 3 })).toBeVisible();
    expect(within(panel).getByRole('button', { name: 'Paneli kapat' })).toBeEnabled();

    fail = false;
    const user = userEvent.setup();
    await user.click(within(alert).getByRole('button', { name: 'Yeniden dene' }));
    expect(await screen.findByRole('form', { name: QUOTE_041.subject })).toBeInTheDocument();
    const reads = fake.requests.filter((r) => r.method === 'GET' && r.path.endsWith(QUOTE_041.id));
    expect(reads).toHaveLength(2);
  });

  it('teklif bulunamadığında iken panel kapanır, liste açık kalır ve teklifin varlığı söylenmez', async () => {
    const fake = quoteApi('owner', { quotes: {} });
    mockFetch(fake.handler);
    renderAt(`${LIST_PATH}/eeeeeeee-eeee-4eee-8eee-eeeeeeeeeeee`);

    await waitFor(() => {
      expect(window.location.pathname).toBe(LIST_PATH);
    });
    expect(await screen.findByRole('table', { name: 'Teklifler' })).toBeVisible();
    expect(screen.queryByRole('region', { name: 'Teklif' })).not.toBeInTheDocument();
    expect(screen.queryByRole('form')).not.toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(screen.queryByText(/bulunamadı|yüklenemedi|yetkiniz|erişim/i)).not.toBeInTheDocument();
  });

  it('değişiklik yokken iken Esc paneli kapatır; "Vazgeç" kaydetmeden kapatır', async () => {
    const { requests } = await openQuoteAs('owner', () => json(200, QUOTE_041));
    const user = userEvent.setup();

    await user.keyboard('{Escape}');
    expect(window.location.pathname).toBe(LIST_PATH);
    expect(screen.queryByRole('form')).not.toBeInTheDocument();

    await user.click(await screen.findByText(QUOTE_041.subject));
    const form = await screen.findByRole('form', { name: QUOTE_041.subject });
    await user.type(formValues(form).note, ' Ek.');
    await user.click(within(form).getByRole('button', { name: 'Vazgeç' }));
    expect(window.location.pathname).toBe(LIST_PATH);
    expect(writes(requests)).toHaveLength(0);
  });

  it('müşteri seçimi klavyeyle iken arar, oklarla gezer, Enter seçer, Esc listeyi kapatır ve seçili müşteri görünür kalır', async () => {
    const { form, requests } = await openQuoteAs('owner', () => json(200, QUOTE_041));
    const combo = formValues(form).customer;
    expect(combo).toHaveAttribute('aria-expanded', 'false');
    expect(combo).toHaveAttribute('aria-autocomplete', 'list');

    // Seçili müşteriyle eşleşmeyen arama: seçili müşteri yine listede (başta, seçili).
    typeCustomer(combo, 'selvi');
    const listbox = await screen.findByRole('listbox', { name: 'Müşteriler' });
    expect(combo).toHaveAttribute('aria-expanded', 'true');
    expect(combo).toHaveAttribute('aria-controls', listbox.id);
    const options = within(listbox).getAllByRole('option');
    expect(options.map((o) => o.textContent)).toEqual([DORUKKAYA.title, SELVI.title]);
    expect(options[0]).toHaveAttribute('aria-selected', 'true');
    const searches = requests.filter((r) => r.path === '/api/customers');
    expect(searches.at(-1)?.search.get('search')).toBe('selvi');

    // Esc listeyi kapatır, paneli kapatmaz; metin seçili müşteriye döner.
    fireEvent.keyDown(combo, { key: 'Escape' });
    expect(combo).toHaveAttribute('aria-expanded', 'false');
    expect(combo).toHaveValue(DORUKKAYA.title);
    expect(window.location.pathname).toBe(QUOTE_PATH);

    // Klavyeyle açılış: alanda seçili unvan durduğu için liste süzülmeden yüklenir.
    fireEvent.keyDown(combo, { key: 'ArrowDown' });
    const active = await screen.findByRole('option', { name: SELVI.title });
    expect(
      within(screen.getByRole('listbox', { name: 'Müşteriler' }))
        .getAllByRole('option')
        .map((o) => o.textContent),
    ).toEqual([DORUKKAYA.title, CINAR.title, SELVI.title]);
    expect(
      requests
        .filter((r) => r.path === '/api/customers')
        .at(-1)
        ?.search.has('search'),
    ).toBe(false);
    expect(combo).toHaveAttribute(
      'aria-activedescendant',
      screen.getByRole('option', { name: DORUKKAYA.title }).id,
    );
    fireEvent.keyDown(combo, { key: 'ArrowDown' });
    fireEvent.keyDown(combo, { key: 'ArrowDown' });
    expect(combo).toHaveAttribute('aria-activedescendant', active.id);
    fireEvent.keyDown(combo, { key: 'Enter' });
    expect(combo).toHaveValue(SELVI.title);
    expect(combo).toHaveAttribute('aria-expanded', 'false');
    // Enter seçimi formu göndermez.
    expect(writes(requests)).toHaveLength(0);
  });
});
