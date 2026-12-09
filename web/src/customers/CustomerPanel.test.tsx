import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { customerPage, MAVIKENT, SELVI, withOrganization } from '../test/customers';
import { deferred, json, mockFetch, problem, type Handler } from '../test/fetch';
import { QUOTE_038, quotePage } from '../test/quotes';
import { freezeClock, renderAt, signIn } from '../test/render';
import { CONFLICT_MESSAGE, SAVE_ERROR_MESSAGE } from './CustomerPanel';

const LIST_PATH = '/teklif-hatti/musteriler';
const NEW_PATH = `${LIST_PATH}/yeni`;
const SELVI_PATH = `${LIST_PATH}/${SELVI.id}`;

const CREATED = {
  id: '44444444-4444-4444-8444-444444444444',
  title: 'Poyraz Elektrik',
  contactName: 'Hakan Poyraz',
  email: 'hakan@poyraz.example',
  phone: '0212 555 11 22',
  tags: ['elektrik', 'taahhüt'],
  version: 1,
};

interface Recorded {
  method: string;
  path: string;
  body: unknown;
}

/**
 * URL ve metoda göre yanıt veren sahte müşteri API'si; giden yazma isteklerini kaydeder.
 * Liste her zaman Mavikent + Selvi döner; kart istekleri `cards`'tan.
 */
function customerApi(options: {
  cards?: Record<string, unknown>;
  write?: Handler;
  card?: Handler;
}) {
  const requests: Recorded[] = [];
  const handler: Handler = async (request) => {
    const path = new URL(request.url).pathname;
    const body: unknown = request.method === 'GET' ? undefined : await request.clone().json();
    requests.push({ method: request.method, path, body });
    if (request.method === 'GET' && path === '/api/customers') {
      return json(200, customerPage([MAVIKENT, SELVI]));
    }
    if (request.method === 'GET') {
      if (options.card !== undefined) return options.card(request);
      const id = path.split('/').at(-1) ?? '';
      const card = options.cards?.[id];
      return card !== undefined ? json(200, card) : problem(404, 'Bulunamadı');
    }
    return options.write !== undefined ? options.write(request) : problem(500, 'Sunucu hatası');
  };
  return { handler, requests };
}

function fieldValues() {
  return ['Unvan (zorunlu)', 'Yetkili kişi', 'E-posta', 'Telefon', 'Etiketler'].map(
    (label) => screen.getByLabelText<HTMLInputElement>(label).value,
  );
}

async function openSelviAs(role: 'owner' | 'sales', write: Handler) {
  const fake = customerApi({ cards: { [SELVI.id]: SELVI }, write });
  const spy = mockFetch(withOrganization(role, fake.handler));
  renderAt(SELVI_PATH);
  const form = await screen.findByRole('form', { name: SELVI.title });
  return { form, spy, requests: fake.requests };
}

describe('CustomerPanel', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('yeni kart formu doldurulup kaydedildiğinde iken kartı oluşturur, kaydedilen kartı gösterir ve listeyi yeniler', async () => {
    const fake = customerApi({
      cards: { [CREATED.id]: CREATED },
      write: () => json(201, CREATED),
    });
    mockFetch(withOrganization('sales', fake.handler));
    renderAt(NEW_PATH);

    const form = await screen.findByRole('form', { name: 'Yeni müşteri' });
    expect(within(form).getByRole('heading', { name: 'Yeni müşteri' })).toBeInTheDocument();
    expect(within(form).getByText('(zorunlu)')).toBeInTheDocument();
    const title = within(form).getByLabelText('Unvan (zorunlu)');
    await screen.findByText('Selvi Yapı Ltd. Şti.');
    expect(title).toHaveFocus();
    const tags = within(form).getByLabelText('Etiketler');
    expect(tags).toHaveAccessibleDescription('Virgülle ayırın; en çok 10 etiket.');
    expect(within(form).getByRole('button', { name: 'Paneli kapat' })).toBeEnabled();
    expect(within(form).getByRole('button', { name: 'Vazgeç' })).toBeEnabled();

    const user = userEvent.setup();
    await user.type(title, 'Poyraz Elektrik');
    await user.type(within(form).getByLabelText('Yetkili kişi'), 'Hakan Poyraz');
    await user.type(within(form).getByLabelText('E-posta'), 'hakan@poyraz.example');
    await user.type(within(form).getByLabelText('Telefon'), '0212 555 11 22');
    await user.type(tags, 'elektrik, taahhüt');
    const listLoadsBefore = fake.requests.filter((r) => r.path === '/api/customers').length;
    await user.click(within(form).getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByRole('form', { name: 'Poyraz Elektrik' })).toBeInTheDocument();
    expect(window.location.pathname).toBe(`${LIST_PATH}/${CREATED.id}`);
    const create = fake.requests.find((r) => r.method === 'POST');
    expect(create).toEqual({
      method: 'POST',
      path: '/api/customers',
      body: {
        title: 'Poyraz Elektrik',
        contactName: 'Hakan Poyraz',
        email: 'hakan@poyraz.example',
        phone: '0212 555 11 22',
        tags: ['elektrik', 'taahhüt'],
      },
    });
    expect(fieldValues()).toEqual([
      'Poyraz Elektrik',
      'Hakan Poyraz',
      'hakan@poyraz.example',
      '0212 555 11 22',
      'elektrik, taahhüt',
    ]);
    expect(fake.requests.filter((r) => r.path === '/api/customers').length).toBeGreaterThan(
      listLoadsBefore,
    );
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('mevcut kart düzenlenip kaydedildiğinde iken açıldığı sürümü gönderir ve kaydedilen kartı gösterir', async () => {
    const saved = { ...SELVI, phone: '0232 555 09 91', version: 8 };
    const { form, requests } = await openSelviAs('owner', () => json(200, saved));

    const user = userEvent.setup();
    const phone = within(form).getByLabelText('Telefon');
    await user.clear(phone);
    await user.type(phone, '0232 555 09 91');
    await user.click(within(form).getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByDisplayValue('0232 555 09 91')).toBeEnabled();
    expect(requests.find((r) => r.method === 'PUT')).toEqual({
      method: 'PUT',
      path: `/api/customers/${SELVI.id}`,
      body: {
        title: SELVI.title,
        contactName: SELVI.contactName,
        email: SELVI.email,
        phone: '0232 555 09 91',
        tags: ['inşaat'],
        version: 7,
      },
    });
  });

  it('mevcut kart paneli açıldığında iken panel ekrana geldiği anda odak zaten başlıktadır', async () => {
    mockFetch(withOrganization('owner', customerApi({ cards: { [SELVI.id]: SELVI } }).handler));
    // Başlık DOM'a ilk girdiği anda (aynı commit, tarayıcı boyamadan önce) odaktaki öğeyi kaydet:
    // odaksız bir "açık panel" anı olmamalı (spec 0005 erişilebilirlik).
    const findHeading = () =>
      Array.from(document.querySelectorAll('h3')).find((h) => h.textContent === SELVI.title);
    let focusedWhenShown: Element | null | undefined;
    const observer = new MutationObserver(() => {
      if (focusedWhenShown !== undefined) return;
      if (findHeading() === undefined) return;
      focusedWhenShown = document.activeElement;
    });
    observer.observe(document.body, { childList: true, subtree: true });
    let heading: HTMLElement;
    try {
      renderAt(SELVI_PATH);
      heading = await screen.findByRole('heading', { name: SELVI.title });
    } finally {
      observer.disconnect();
    }
    expect(focusedWhenShown).toBe(heading);
  });

  it('sunucu alanları reddettiğinde iken mesajı alanın altında gösterir, alanı bağlar ve ilk hatalı alana odaklanır', async () => {
    const fake = customerApi({
      write: () =>
        json(400, {
          title: 'Geçersiz istek',
          status: 400,
          errors: {
            Title: ['Unvan zorunludur.'],
            Email: ['Geçerli bir e-posta adresi girin (ör. ad@alan.com).'],
            Phone: [
              'Telefon en az 7 rakam içermeli; yalnız rakam, boşluk, + ( ) - kullanılabilir.',
            ],
          },
        }),
    });
    mockFetch(withOrganization('owner', fake.handler));
    renderAt(NEW_PATH);

    const form = await screen.findByRole('form', { name: 'Yeni müşteri' });
    const user = userEvent.setup();
    await user.type(within(form).getByLabelText('Yetkili kişi'), 'Hakan Poyraz');
    await user.type(within(form).getByLabelText('E-posta'), 'hakan@poyraz');
    await user.type(within(form).getByLabelText('Telefon'), '555 11');
    await user.click(within(form).getByRole('button', { name: 'Kaydet' }));

    const title = within(form).getByLabelText('Unvan (zorunlu)');
    expect(await within(form).findByText('Unvan zorunludur.')).toBeInTheDocument();
    expect(title).toHaveAttribute('aria-invalid', 'true');
    expect(title).toHaveAccessibleDescription('Unvan zorunludur.');
    expect(title).toHaveFocus();
    const email = within(form).getByLabelText('E-posta');
    expect(email).toHaveAttribute('aria-invalid', 'true');
    expect(email).toHaveAccessibleDescription(
      'Geçerli bir e-posta adresi girin (ör. ad@alan.com).',
    );
    expect(within(form).getByLabelText('Telefon')).toHaveAccessibleDescription(
      'Telefon en az 7 rakam içermeli; yalnız rakam, boşluk, + ( ) - kullanılabilir.',
    );
    expect(within(form).getByLabelText('Yetkili kişi')).not.toHaveAttribute('aria-invalid');
    expect(fieldValues()).toEqual(['', 'Hakan Poyraz', 'hakan@poyraz', '555 11', '']);
    expect(window.location.pathname).toBe(NEW_PATH);
  });

  it('aynı unvanla kart varken iken mevcut kartın unvanını söyler ve "Kartı aç" o karta gider', async () => {
    const fake = customerApi({
      cards: { [SELVI.id]: SELVI },
      write: () =>
        json(409, {
          title: 'Aynı unvanla müşteri var',
          status: 409,
          code: 'customer.duplicate_title',
          existingCustomerId: SELVI.id,
          existingTitle: SELVI.title,
        }),
    });
    mockFetch(withOrganization('owner', fake.handler));
    renderAt(NEW_PATH);

    const form = await screen.findByRole('form', { name: 'Yeni müşteri' });
    const user = userEvent.setup();
    const title = within(form).getByLabelText('Unvan (zorunlu)');
    await user.type(title, 'selvi yapı  ltd. şti.');
    await user.click(within(form).getByRole('button', { name: 'Kaydet' }));

    const alert = await within(form).findByRole('alert');
    expect(alert).toHaveTextContent('Bu unvanla bir müşteri zaten var: Selvi Yapı Ltd. Şti.');
    expect(title).toHaveAttribute('aria-invalid', 'true');
    expect(title).toHaveAccessibleDescription('Bu unvanla bir müşteri zaten var.');
    expect(title).toHaveValue('selvi yapı  ltd. şti.');

    await user.click(within(alert).getByRole('button', { name: 'Kartı aç' }));
    expect(window.location.pathname).toBe(SELVI_PATH);
    expect(await screen.findByRole('form', { name: SELVI.title })).toBeInTheDocument();
  });

  it('kaydedilirken iken alanlar ve düğmeler pasif, düğme "Kaydediliyor…" ve form aria-busy olur', async () => {
    const pending = deferred();
    const { form } = await openSelviAs('sales', () => pending.promise);

    const user = userEvent.setup();
    await user.click(within(form).getByRole('button', { name: 'Kaydet' }));

    expect(form).toHaveAttribute('aria-busy', 'true');
    for (const input of within(form).getAllByRole('textbox')) expect(input).toBeDisabled();
    expect(within(form).getByLabelText('Telefon')).toBeDisabled();
    expect(within(form).getByRole('button', { name: 'Kaydediliyor…' })).toBeDisabled();
    expect(within(form).getByRole('button', { name: 'Vazgeç' })).toBeDisabled();
    expect(within(form).getByRole('button', { name: 'Paneli kapat' })).toBeDisabled();

    pending.resolve(json(200, SELVI));
    expect(await within(form).findByRole('button', { name: 'Kaydet' })).toBeEnabled();
  });

  it.each([
    ['ağ hatası', () => Promise.reject(new TypeError('Failed to fetch'))],
    ['sunucu hatası', () => problem(500, 'Sunucu hatası')],
  ] as const)(
    'kayıt %s ile düştüğünde iken "Müşteri kaydedilemedi…" gösterir ve girilenleri korur',
    async (_, write) => {
      const { form } = await openSelviAs('owner', write);

      const user = userEvent.setup();
      const email = within(form).getByLabelText('E-posta');
      await user.clear(email);
      await user.type(email, 'burak.selvi@selvi.example');
      await user.click(within(form).getByRole('button', { name: 'Kaydet' }));

      const alert = await within(form).findByRole('alert');
      expect(alert).toHaveTextContent(SAVE_ERROR_MESSAGE);
      expect(alert).not.toHaveTextContent('500');
      expect(fieldValues()).toEqual([
        SELVI.title,
        SELVI.contactName,
        'burak.selvi@selvi.example',
        SELVI.phone,
        'inşaat',
      ]);
      expect(within(form).getByRole('button', { name: 'Kaydet' })).toBeEnabled();
      expect(email).toBeEnabled();
    },
  );

  it('kart bu arada değiştiğinde iken çakışma uyarısı gösterir, girilenleri korur ve "Kartı yeniden aç" kartı yeniler', async () => {
    let cardVersion = SELVI;
    const fake = customerApi({
      card: () => json(200, cardVersion),
      write: () => {
        cardVersion = { ...SELVI, contactName: 'Burak Selvi Yılmaz', version: 8 };
        return json(409, {
          title: 'Kart değişti',
          status: 409,
          code: 'customer.concurrency_conflict',
        });
      },
    });
    mockFetch(withOrganization('owner', fake.handler));
    renderAt(SELVI_PATH);

    const form = await screen.findByRole('form', { name: SELVI.title });
    const user = userEvent.setup();
    const phone = within(form).getByLabelText('Telefon');
    await user.clear(phone);
    await user.type(phone, '0232 555 09 91');
    await user.click(within(form).getByRole('button', { name: 'Kaydet' }));

    const alert = await within(form).findByRole('alert');
    expect(alert).toHaveTextContent(CONFLICT_MESSAGE);
    expect(alert).toHaveClass('cs-alert-warning');
    expect(phone).toHaveValue('0232 555 09 91');
    // Kaydedilmemiş değer varken Esc paneli kapatmaz.
    await user.keyboard('{Escape}');
    expect(window.location.pathname).toBe(SELVI_PATH);

    await user.click(within(alert).getByRole('button', { name: 'Kartı yeniden aç' }));
    const reopened = await screen.findByRole('form', { name: SELVI.title });
    expect(await within(reopened).findByDisplayValue('Burak Selvi Yılmaz')).toBeInTheDocument();
    expect(within(reopened).getByLabelText('Telefon')).toHaveValue(SELVI.phone);
    expect(within(reopened).queryByRole('alert')).not.toBeInTheDocument();
    const reads = fake.requests.filter((r) => r.method === 'GET' && r.path.endsWith(SELVI.id));
    expect(reads).toHaveLength(2);
  });

  it.each(['finance', 'viewer'] as const)(
    '%s rolünde iken kart salt okunurdur: değerler metin, alan ve düğme yok',
    async (role) => {
      const fake = customerApi({ cards: { [MAVIKENT.id]: MAVIKENT } });
      mockFetch(withOrganization(role, fake.handler));
      renderAt(`${LIST_PATH}/${MAVIKENT.id}`);

      expect(await screen.findByRole('heading', { name: MAVIKENT.title })).toBeVisible();
      const panel = screen.getByRole('region', { name: 'Müşteri kartı' });
      expect(panel).not.toHaveAttribute('aria-busy');
      const terms = within(panel)
        .getAllByRole('term')
        .map((dt) => dt.textContent);
      const definitions = within(panel)
        .getAllByRole('definition')
        .map((dd) => dd.textContent);
      expect(terms).toEqual(['Yetkili kişi', 'E-posta', 'Telefon', 'Etiketler']);
      expect(definitions).toEqual(['—', '—', '0242 555 08 80', 'gıda']);
      expect(panel).toHaveTextContent('Bu kartı yalnız görüntüleyebilirsiniz.');
      expect(within(panel).queryByRole('textbox')).not.toBeInTheDocument();
      expect(screen.queryByRole('button', { name: 'Kaydet' })).not.toBeInTheDocument();
      expect(screen.queryByRole('button', { name: 'Yeni müşteri' })).not.toBeInTheDocument();
      expect(fake.requests.some((r) => r.method !== 'GET')).toBe(false);
    },
  );

  it.each([
    ['finance', 'Finans'],
    ['viewer', 'Görüntüleyici'],
  ] as const)(
    '%s rolü yeni müşteri adresindeyken iken "Müşteri ekleyemezsiniz" gösterir, düğme yok',
    async (role, label) => {
      const fake = customerApi({});
      mockFetch(withOrganization(role, fake.handler));
      renderAt(NEW_PATH);

      const panel = await screen.findByRole('region', { name: 'Yeni müşteri' });
      expect(
        within(panel).getByRole('heading', { name: 'Müşteri ekleyemezsiniz' }),
      ).toBeInTheDocument();
      expect(panel).toHaveTextContent(
        `Rolünüz (${label}) müşteri kartı oluşturmaya ya da değiştirmeye izin vermiyor. Sahip ya da Satış rolündeki bir kullanıcıdan isteyin.`,
      );
      expect(within(panel).queryByRole('button')).not.toBeInTheDocument();
      expect(within(panel).queryByRole('textbox')).not.toBeInTheDocument();
      expect(fake.requests.some((r) => r.method !== 'GET')).toBe(false);
    },
  );

  it('kart yüklenirken iken panel aria-busy, başlık ve alan iskeleti gösterir; "Paneli kapat" kapatır', async () => {
    const pending = deferred();
    const fake = customerApi({ card: () => pending.promise });
    mockFetch(withOrganization('owner', fake.handler));
    renderAt(SELVI_PATH);

    await screen.findByText(SELVI.title);
    const panel = screen.getByRole('region', { name: 'Müşteri kartı' });
    expect(panel).toHaveAttribute('aria-busy', 'true');
    expect(panel.querySelectorAll('.cs-panel-head .sk-skeleton')).toHaveLength(1);
    // Başlık iskeletinin altında beş "etiket + alan" iskelet çifti (mockup #kart-yukleniyor).
    expect(panel.querySelectorAll(':scope > div:not(.cs-panel-head) > .sk-skeleton')).toHaveLength(
      10,
    );
    expect(within(panel).queryByRole('textbox')).not.toBeInTheDocument();

    const user = userEvent.setup();
    await user.click(within(panel).getByRole('button', { name: 'Paneli kapat' }));
    expect(window.location.pathname).toBe(LIST_PATH);
    expect(screen.queryByRole('region', { name: 'Müşteri kartı' })).not.toBeInTheDocument();
  });

  it('kart yüklenemediğinde iken "Müşteri kartı yüklenemedi" uyarısı gösterir; "Yeniden dene" kartı yeniden ister', async () => {
    let fail = true;
    const fake = customerApi({
      card: () => (fail ? problem(500, 'Sunucu hatası') : json(200, SELVI)),
    });
    mockFetch(withOrganization('owner', fake.handler));
    renderAt(SELVI_PATH);

    const alert = await screen.findByRole('alert');
    expect(within(alert).getByRole('heading', { name: 'Müşteri kartı yüklenemedi' })).toBeVisible();
    expect(alert).toHaveTextContent('Sunucuya ulaşılamadı. Verileriniz güvende.');
    expect(alert).not.toHaveTextContent('500');
    const panel = screen.getByRole('region', { name: 'Müşteri kartı' });
    expect(within(panel).getByRole('button', { name: 'Paneli kapat' })).toBeEnabled();

    fail = false;
    const user = userEvent.setup();
    await user.click(within(alert).getByRole('button', { name: 'Yeniden dene' }));
    expect(await screen.findByRole('form', { name: SELVI.title })).toBeInTheDocument();
    const reads = fake.requests.filter((r) => r.method === 'GET' && r.path.endsWith(SELVI.id));
    expect(reads).toHaveLength(2);
  });

  it('kart bulunamadığında iken panel kapanır, liste açık kalır ve kartın varlığı söylenmez', async () => {
    const fake = customerApi({ cards: {} });
    mockFetch(withOrganization('owner', fake.handler));
    renderAt(SELVI_PATH);

    await waitFor(() => {
      expect(window.location.pathname).toBe(LIST_PATH);
    });
    expect(await screen.findByText(SELVI.title)).toBeVisible();
    expect(screen.getByRole('table', { name: 'Müşteriler' })).toBeVisible();
    expect(screen.queryByRole('region', { name: 'Müşteri kartı' })).not.toBeInTheDocument();
    expect(screen.queryByRole('form')).not.toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(screen.queryByText(/bulunamadı|yüklenemedi|yetkiniz|erişim/i)).not.toBeInTheDocument();
    expect(fake.requests.some((r) => r.method === 'GET' && r.path.endsWith(SELVI.id))).toBe(true);
  });

  it('değişiklik yokken iken Esc paneli kapatır; "Vazgeç" kaydetmeden kapatır', async () => {
    const { requests } = await openSelviAs('owner', () => json(200, SELVI));
    const user = userEvent.setup();

    await user.keyboard('{Escape}');
    expect(window.location.pathname).toBe(LIST_PATH);
    expect(screen.queryByRole('form')).not.toBeInTheDocument();

    await user.click(await screen.findByText(SELVI.title));
    const form = await screen.findByRole('form', { name: SELVI.title });
    await user.type(within(form).getByLabelText('Telefon'), '1');
    await user.click(within(form).getByRole('button', { name: 'Vazgeç' }));
    expect(window.location.pathname).toBe(LIST_PATH);
    expect(requests.some((r) => r.method !== 'GET')).toBe(false);
  });

  it.each(['owner', 'sales', 'finance', 'viewer'] as const)(
    '%s rolünde kart açıkken iken "Bu müşterinin teklifleri" bağlantısı süzülmüş Teklifler sekmesini açar',
    async (role) => {
      const fake = customerApi({ cards: { [SELVI.id]: SELVI } });
      const spy = mockFetch(
        withOrganization(role, (request) =>
          new URL(request.url).pathname === '/api/quotes'
            ? json(200, quotePage([QUOTE_038]))
            : fake.handler(request),
        ),
      );
      renderAt(SELVI_PATH);

      expect(await screen.findByRole('heading', { name: SELVI.title })).toBeVisible();
      const link = screen.getByRole('link', { name: 'Bu müşterinin teklifleri →' });
      const quotesPath = `/teklif-hatti/teklifler/musteri/${SELVI.id}`;
      expect(link).toHaveAttribute('href', quotesPath);

      const user = userEvent.setup();
      await user.click(link);
      expect(window.location.pathname).toBe(quotesPath);
      expect(await screen.findByRole('table', { name: 'Teklifler' })).toHaveTextContent(
        QUOTE_038.subject,
      );
      const chip = screen.getByRole('button', { name: 'Müşteri süzgecini kaldır' }).parentElement;
      await waitFor(() => {
        expect(chip).toHaveTextContent(`Müşteri: ${SELVI.title}`);
      });
      const quoteRequests = spy.mock.calls
        .map(([request]) => new URL(request.url))
        .filter((url) => url.pathname === '/api/quotes');
      expect(quoteRequests.at(-1)?.searchParams.get('customerId')).toBe(SELVI.id);
    },
  );

  it('yeni kart formunda iken "Bu müşterinin teklifleri" bağlantısı yoktur', async () => {
    mockFetch(withOrganization('owner', customerApi({}).handler));
    renderAt(NEW_PATH);

    await screen.findByRole('form', { name: 'Yeni müşteri' });
    expect(screen.queryByRole('link', { name: /Bu müşterinin teklifleri/ })).toBeNull();
  });
});
