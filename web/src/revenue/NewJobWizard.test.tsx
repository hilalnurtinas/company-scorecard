// Spec 0036 — Yeni iş · doğrudan sözleşme sihirbazı (Req 2–3, 5–6, 8; AC-4 istemci tarafı, AC-7 çift
// gönderim, AC-10, AC-11 klavye yolu; mockup 0036 #yeni-is-*). Önizleme tutarları sahte sunucudan
// gelir; önyüz yalnız biçimlendirir.
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { customerPage, withOrganization } from '../test/customers';
import { deferred, json, mockFetch, problem, type Handler } from '../test/fetch';
import { freezeClock, renderAt, signIn } from '../test/render';
import {
  CREATED_DIRECT_JOB,
  DETAIL_001,
  DETAIL_009_DIRECT,
  DIRECT_PREVIEW_FOUR,
  DIRECT_PREVIEW_ONE_TIME,
  DIRECT_PREVIEW_RECURRING_12,
  DIRECT_SUBJECT,
  KARTAL,
  LINE_001,
  LINE_004,
  linePage,
  SUMMARY,
} from '../test/revenue';
import {
  AMOUNT_HINT,
  CUSTOMER_EMPTY_MESSAGE,
  NEW_JOB_CONFIRM_MESSAGE,
  NEW_JOB_ERROR_MESSAGE,
} from './NewJobWizard';

type Role = 'owner' | 'sales' | 'finance' | 'viewer';

const PATH = '/is-ve-gelir-plani';
const TITLE = 'Yeni iş · doğrudan sözleşme';

interface Recorded {
  method: string;
  path: string;
  body: unknown;
}

/**
 * Gelir planı + yeni iş API sahtesi: `preview` önizleme yanıtı (varsayılan şablona göre), `create`
 * kayıt yanıtı (varsayılan 201). Müşteri araması "yok" içeren metinde boş döner.
 */
function newJobApi(role: Role, options: { preview?: Handler; create?: Handler } = {}) {
  const requests: Recorded[] = [];
  const handler: Handler = async (request) => {
    const url = new URL(request.url);
    const path = url.pathname;
    const body: unknown = request.method === 'GET' ? undefined : await request.clone().json();
    requests.push({ method: request.method, path, body });
    if (path === '/api/revenue-lines/summary') return json(200, SUMMARY);
    if (path === '/api/revenue-lines') return json(200, linePage([LINE_001, LINE_004]));
    if (path === `/api/revenue-lines/${LINE_001.id}`) return json(200, DETAIL_001);
    if (path === `/api/revenue-lines/${DETAIL_009_DIRECT.id}`) return json(200, DETAIL_009_DIRECT);
    if (path === '/api/customers') {
      const search = url.searchParams.get('search') ?? '';
      return json(200, customerPage(search.includes('yok') ? [] : [KARTAL]));
    }
    if (path === '/api/jobs/preview') {
      if (options.preview !== undefined) return options.preview(request);
      const template = (body as { template?: string }).template;
      return json(
        200,
        template === 'equal_installments'
          ? DIRECT_PREVIEW_FOUR
          : template === 'recurring' || template === 'recurring_open_ended'
            ? DIRECT_PREVIEW_RECURRING_12
            : DIRECT_PREVIEW_ONE_TIME,
      );
    }
    if (path === '/api/jobs' && request.method === 'POST') {
      return options.create !== undefined ? options.create(request) : json(201, CREATED_DIRECT_JOB);
    }
    return problem(404, 'Bulunamadı');
  };
  return { handler: withOrganization(role, handler), requests };
}

function previews(requests: Recorded[]) {
  return requests.filter((r) => r.path === '/api/jobs/preview');
}

function creates(requests: Recorded[]) {
  return requests.filter((r) => r.path === '/api/jobs' && r.method === 'POST');
}

/** Tablo satırları (başlık hariç) hücre metinleriyle. */
function rows(table: HTMLElement) {
  return within(table)
    .getAllByRole('row')
    .slice(1)
    .map((row) => [...row.querySelectorAll('th, td')].map((cell) => cell.textContent));
}

async function openWizard(role: Role = 'finance', options: Parameters<typeof newJobApi>[1] = {}) {
  const fake = newJobApi(role, options);
  mockFetch(fake.handler);
  renderAt(PATH);
  await screen.findByRole('table', { name: 'Gelir planı satırları' });
  const user = userEvent.setup();
  const trigger = screen.getByRole('button', { name: 'Yeni iş' });
  await user.click(trigger);
  const dialog = await screen.findByRole('dialog', { name: TITLE });
  return { dialog, trigger, user, requests: fake.requests };
}

type Opened = Awaited<ReturnType<typeof openWizard>>;

/** Adım 1'i doldurur: Kartal Makine, konu, tutar (tarih varsayılan bugün). */
async function fillStepOne({ dialog, user }: Opened, amount = '360.000,00') {
  await user.type(within(dialog).getByRole('combobox', { name: /Müşteri/ }), 'Kartal');
  await user.click(await within(dialog).findByRole('option', { name: KARTAL.title }));
  await user.type(within(dialog).getByRole('textbox', { name: /Konu/ }), DIRECT_SUBJECT);
  await user.type(within(dialog).getByRole('textbox', { name: /Tutar/ }), amount);
}

async function openStepTwo(role: Role = 'finance', options: Parameters<typeof newJobApi>[1] = {}) {
  const opened = await openWizard(role, options);
  await fillStepOne(opened);
  await opened.user.click(within(opened.dialog).getByRole('button', { name: 'Devam' }));
  await within(opened.dialog).findByRole('heading', { description: 'Adım 2/2' });
  return opened;
}

describe('NewJobWizard', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('açıldığında iken adım 1 odak tuzaklı diyalogdur: başlık "Adım 1/2" ile okunur ve odakta; müşteri, konu, bugünkü sözleşme tarihi (24 ay alt sınırlı ipucu) ve tutar alanı açıklamasıyla gösterilir (Req 2–3; mockup #yeni-is-adim1)', async () => {
    const { dialog } = await openWizard();

    expect(dialog).toHaveAttribute('aria-modal', 'true');
    const heading = within(dialog).getByRole('heading', { level: 3, name: TITLE });
    expect(heading).toHaveFocus();
    expect(heading).toHaveAccessibleDescription('Adım 1/2');
    expect(within(dialog).getByRole('combobox', { name: 'Müşteri (zorunlu)' })).toHaveValue('');
    expect(within(dialog).getByRole('textbox', { name: 'Konu (zorunlu)' })).toHaveValue('');
    const date = within(dialog).getByLabelText('Sözleşme tarihi (zorunlu)');
    expect(date).toHaveValue('2026-12-06');
    expect(date).toHaveAccessibleDescription('06.12.2024 ile bugün arası.');
    expect(
      within(dialog).getByRole('textbox', { name: 'Tutar (₺, KDV hariç) (zorunlu)' }),
    ).toHaveAccessibleDescription(AMOUNT_HINT);
    expect(
      within(dialog)
        .getAllByRole('button')
        .map((button) => button.textContent),
    ).toEqual(['Devam', 'İptal']);
  });

  it('adım 1 hatalıyken iken "Devam" adım 2\'ye geçmez: müşterisiz, boş konu, ileri tarih ve boş tutar mesajları alanların yanında (aria-invalid, aria-describedby), odak ilk hatalı alanda, istek gitmez (Req 3; AC-4; mockup #yeni-is-adim1-hata)', async () => {
    const { dialog, user, requests } = await openWizard();
    const date = within(dialog).getByLabelText('Sözleşme tarihi (zorunlu)');
    await user.clear(date);
    await user.type(date, '2026-12-07');

    await user.click(within(dialog).getByRole('button', { name: 'Devam' }));

    const customer = within(dialog).getByRole('combobox', { name: /Müşteri/ });
    const subject = within(dialog).getByRole('textbox', { name: /Konu/ });
    const amount = within(dialog).getByRole('textbox', { name: /Tutar/ });
    expect(customer).toHaveAccessibleDescription('Müşteri seçin.');
    expect(subject).toHaveAccessibleDescription('Konu zorunludur.');
    expect(date).toHaveAccessibleDescription('Sözleşme tarihi bugünden ileri olamaz.');
    expect(amount).toHaveAccessibleDescription('Tutar zorunludur.');
    for (const field of [customer, subject, date, amount]) {
      expect(field).toHaveAttribute('aria-invalid', 'true');
    }
    await waitFor(() => {
      expect(customer).toHaveFocus();
    });
    expect(within(dialog).getByRole('heading', { level: 3 })).toHaveAccessibleDescription(
      'Adım 1/2',
    );
    expect(previews(requests)).toHaveLength(0);
  });

  it('konu ve tarih sınırlarında iken 201 karakter ve 24 aydan eski tarih reddedilir; 200 karakter ve alt sınır (06.12.2024) kabul edilir (Req 3; AC-3, AC-4)', async () => {
    const opened = await openWizard();
    const { dialog, user, requests } = opened;
    await fillStepOne(opened);
    const subject = within(dialog).getByRole('textbox', { name: /Konu/ });
    const date = within(dialog).getByLabelText('Sözleşme tarihi (zorunlu)');
    await user.clear(subject);
    await user.click(subject);
    await user.paste('a'.repeat(201));
    await user.clear(date);
    await user.type(date, '2024-12-05');

    await user.click(within(dialog).getByRole('button', { name: 'Devam' }));

    expect(subject).toHaveAccessibleDescription('Konu en çok 200 karakter olabilir.');
    expect(date).toHaveAccessibleDescription('Sözleşme tarihi en fazla 24 ay geriye gidebilir.');
    expect(previews(requests)).toHaveLength(0);

    await user.clear(subject);
    await user.click(subject);
    await user.paste(`  ${'a'.repeat(200)}  `);
    await user.clear(date);
    await user.type(date, '2024-12-06');
    await user.click(within(dialog).getByRole('button', { name: 'Devam' }));

    await within(dialog).findByRole('heading', { description: 'Adım 2/2' });
    expect(previews(requests)[0]?.body).toMatchObject({ date: '2024-12-06', amount: '360.000,00' });
  });

  it("tutar sunucuda reddedildiğinde iken adım 1'de kalır; mesaj tutar alanının yanında ve odak alanda (Req 3, 7; AC-4)", async () => {
    const opened = await openWizard('finance', {
      preview: () =>
        json(400, {
          title: 'Doğrulama',
          status: 400,
          errors: { Amount: ['Tutar en az ₺0,01 olmalı.'] },
        }),
    });
    await fillStepOne(opened, '0,00');

    await opened.user.click(within(opened.dialog).getByRole('button', { name: 'Devam' }));

    const amount = within(opened.dialog).getByRole('textbox', { name: /Tutar/ });
    await waitFor(() => {
      expect(amount).toHaveAccessibleDescription('Tutar en az ₺0,01 olmalı.');
    });
    expect(amount).toHaveAttribute('aria-invalid', 'true');
    await waitFor(() => {
      expect(amount).toHaveFocus();
    });
    expect(within(opened.dialog).getByRole('heading', { level: 3 })).toHaveAccessibleDescription(
      'Adım 1/2',
    );
  });

  it('müşteri aramasında sonuç yokken iken seçici "Müşteri bulunamadı. Önce Teklif Hattı › Müşteriler\'den ekleyin." gösterir (Req 3, öz-eleştiri G2; AC-4)', async () => {
    const { dialog, user } = await openWizard();

    await user.type(within(dialog).getByRole('combobox', { name: /Müşteri/ }), 'yok');

    expect(await within(dialog).findByText(CUSTOMER_EMPTY_MESSAGE)).toHaveAttribute(
      'role',
      'status',
    );
  });

  it('"Devam" iken önizlemeyi sözleşme tarihi, tutar ve varsayılan tek seferlik şablonla ister (müşteri ve konu gitmez); adım 2 başlığı odakta, "sözleşme ayı" ipucu, onay metni ve "İş aç" · "Geri" · "İptal" (Req 5–6; mockup #yeni-is-esit-taksit)', async () => {
    const { dialog, requests } = await openStepTwo();

    expect(within(dialog).getByRole('heading', { level: 3, name: TITLE })).toHaveFocus();
    expect(previews(requests)[0]?.body).toEqual({
      date: '2026-12-06',
      amount: '360.000,00',
      template: 'one_time',
      startPeriod: '2026-12',
    });
    expect(within(dialog).getByRole('radio', { name: 'Tek seferlik' })).toBeChecked();
    expect(within(dialog).getByLabelText('Başlangıç dönemi')).toHaveAccessibleDescription(
      'Sözleşme ayı (Aralık 2026) ile en fazla 12 ay ilerisi.',
    );
    expect(rows(within(dialog).getByRole('table', { name: 'Gelir planı önizlemesi' }))).toEqual([
      ['Aralık 2026 2026-12', '₺360.000,00'],
      ['Toplam', '₺360.000,00'],
    ]);
    expect(dialog).toHaveTextContent(NEW_JOB_CONFIRM_MESSAGE);
    expect(
      within(dialog)
        .getAllByRole('button')
        .map((button) => button.textContent),
    ).toEqual(['İş aç', 'Geri', 'İptal']);
  });

  it("eşit aylık taksitte iken 4 taksit ve 2027-01 başlangıçla sunucunun ₺90.000,00'lik dört satırı ve toplamı gösterilir (AC-1; mockup #yeni-is-esit-taksit)", async () => {
    const { dialog, user, requests } = await openStepTwo();

    await user.click(within(dialog).getByRole('radio', { name: 'Eşit aylık taksit' }));
    const count = within(dialog).getByRole('spinbutton', { name: /Taksit sayısı/ });
    await user.clear(count);
    await user.type(count, '4');
    const period = within(dialog).getByLabelText('Başlangıç dönemi');
    await user.clear(period);
    await user.type(period, '2027-01');

    await waitFor(() => {
      expect(previews(requests).at(-1)?.body).toEqual({
        date: '2026-12-06',
        amount: '360.000,00',
        template: 'equal_installments',
        startPeriod: '2027-01',
        installments: 4,
      });
    });
    const table = await within(dialog).findByRole('table', { name: 'Gelir planı önizlemesi' });
    await waitFor(() => {
      expect(rows(table)).toEqual([
        ['Ocak 2027 2027-01', '₺90.000,00'],
        ['Şubat 2027 2027-02', '₺90.000,00'],
        ['Mart 2027 2027-03', '₺90.000,00'],
        ['Nisan 2027 2027-04', '₺90.000,00'],
        ['Toplam', '₺360.000,00'],
      ]);
    });
    expect(dialog).toHaveTextContent('Sözleşme tutarı ₺360.000,00 · toplam eşit');
  });

  it('aylık tekrarlıda iken bilgi kutusu "Aylık bedel ₺45.000,00 — girilen tutar. Sözleşme tutarı = aylık bedel × ay sayısı." der; süresizde 0033\'ün süresiz metni (Req 5; mockup #yeni-is-aylik-tekrarli)', async () => {
    const opened = await openWizard();
    await fillStepOne(opened, '45.000,00');
    const { dialog, user } = opened;
    await user.click(within(dialog).getByRole('button', { name: 'Devam' }));
    await within(dialog).findByRole('heading', { description: 'Adım 2/2' });

    await user.click(within(dialog).getByRole('radio', { name: 'Aylık tekrarlı' }));

    await waitFor(() => {
      expect(dialog.querySelector('.qt-info')).toHaveTextContent(
        'Aylık bedel ₺45.000,00 — girilen tutar. Sözleşme tutarı = aylık bedel × ay sayısı.',
      );
    });
    expect(await within(dialog).findByText('12 ay × ₺45.000,00 = ₺540.000,00')).toBeInTheDocument();

    await user.click(within(dialog).getByRole('radio', { name: 'Süresiz' }));
    await waitFor(() => {
      expect(dialog.querySelector('.qt-info')).toHaveTextContent(
        'Aylık bedel ₺45.000,00 — girilen tutar. Süresiz: her ay plana bir ay eklenir; sözleşme tutarı planlanan tutardır.',
      );
    });
  });

  it('aylık tekrarlıda güncel önizleme yokken (400) bilgi kutusu kullanıcının yazdığı tutarı yansıtmaz; tutar cümlesi yer tutucusuz okunur (review 1 L-1, VERIFY 1 V-4; Known traps)', async () => {
    const opened = await openWizard('finance', {
      preview: async (request) => {
        const body = (await request.clone().json()) as { template?: string };
        return body.template === 'recurring'
          ? json(400, {
              title: 'Doğrulama hatası',
              status: 400,
              errors: { installments: ['Ay sayısı 2 ile 24 arasında olmalı.'] },
            })
          : json(200, DIRECT_PREVIEW_ONE_TIME);
      },
    });
    await fillStepOne(opened, '45000');
    const { dialog, user } = opened;
    await user.click(within(dialog).getByRole('button', { name: 'Devam' }));
    await within(dialog).findByRole('heading', { description: 'Adım 2/2' });

    await user.click(within(dialog).getByRole('radio', { name: 'Aylık tekrarlı' }));

    expect(
      await within(dialog).findByText('Ay sayısı 2 ile 24 arasında olmalı.'),
    ).toBeInTheDocument();
    const info = dialog.querySelector('.qt-info');
    expect(info).toHaveTextContent(
      'Aylık bedel önizleme güncellenince gösterilir. Sözleşme tutarı = aylık bedel × ay sayısı.',
    );
    expect(info).not.toHaveTextContent('45000');
    expect(info).not.toHaveTextContent('—');
  });

  it('aylık tekrarlıda önizleme yenilenirken özet satırı gösterilen önizlemenin sunucu tutarıyla okunur, tutar boş kalmaz (review 3 L-1)', async () => {
    let hold = false;
    const pending = deferred();
    const opened = await openWizard('finance', {
      preview: async (request) => {
        const body = (await request.clone().json()) as { template?: string };
        if (body.template !== 'recurring') return json(200, DIRECT_PREVIEW_ONE_TIME);
        return hold ? pending.promise : json(200, DIRECT_PREVIEW_RECURRING_12);
      },
    });
    await fillStepOne(opened, '45.000,00');
    const { dialog, user } = opened;
    await user.click(within(dialog).getByRole('button', { name: 'Devam' }));
    await within(dialog).findByRole('heading', { description: 'Adım 2/2' });
    await user.click(within(dialog).getByRole('radio', { name: 'Aylık tekrarlı' }));
    expect(await within(dialog).findByText('12 ay × ₺45.000,00 = ₺540.000,00')).toBeInTheDocument();

    hold = true;
    const months = within(dialog).getByRole('spinbutton', { name: /Ay sayısı/ });
    await user.clear(months);
    await user.type(months, '6');

    // Yeni önizleme beklerken eski tablo ve özet görünür kalır; tutar eski önizlemenin sunucu değeridir.
    await waitFor(() => {
      expect(dialog.querySelector('.qt-prev-wrap')).toHaveAttribute('aria-busy', 'true');
    });
    expect(within(dialog).getByText('12 ay × ₺45.000,00 = ₺540.000,00')).toBeInTheDocument();
    expect(dialog).not.toHaveTextContent('×  =');

    pending.resolve(json(200, DIRECT_PREVIEW_RECURRING_12));
  });

  it('elle şablonda iken ipucu dönemi "sözleşme ayı"na bağlar ve ilk satır sözleşme ayıyla açılır (Req 5)', async () => {
    const { dialog, user } = await openStepTwo();

    await user.click(within(dialog).getByRole('radio', { name: 'Elle' }));

    expect(dialog).toHaveTextContent(
      'Dönem sözleşme ayı (Aralık 2026) ile en fazla 23 ay ilerisi; her dönem bir kez.',
    );
    expect(within(dialog).getByLabelText('1. satır dönemi')).toHaveValue('2026-12');
  });

  it('"Geri" ve şablon değiştirmede iken girdiler korunur: müşteri, konu, tarih, tutar, taksit sayısı ve başlangıç dönemi (Req 2; AC-10)', async () => {
    const { dialog, user } = await openStepTwo();
    await user.click(within(dialog).getByRole('radio', { name: 'Eşit aylık taksit' }));
    const count = within(dialog).getByRole('spinbutton', { name: /Taksit sayısı/ });
    await user.clear(count);
    await user.type(count, '4');
    const period = within(dialog).getByLabelText('Başlangıç dönemi');
    await user.clear(period);
    await user.type(period, '2027-01');

    await user.click(within(dialog).getByRole('radio', { name: 'Tek seferlik' }));
    await user.click(within(dialog).getByRole('radio', { name: 'Eşit aylık taksit' }));
    expect(within(dialog).getByRole('spinbutton', { name: /Taksit sayısı/ })).toHaveValue(4);

    await user.click(within(dialog).getByRole('button', { name: 'Geri' }));
    expect(within(dialog).getByRole('heading', { level: 3, name: TITLE })).toHaveFocus();
    expect(within(dialog).getByRole('combobox', { name: /Müşteri/ })).toHaveValue(KARTAL.title);
    expect(within(dialog).getByRole('textbox', { name: /Konu/ })).toHaveValue(DIRECT_SUBJECT);
    expect(within(dialog).getByLabelText('Sözleşme tarihi (zorunlu)')).toHaveValue('2026-12-06');
    expect(within(dialog).getByRole('textbox', { name: /Tutar/ })).toHaveValue('360.000,00');

    await user.click(within(dialog).getByRole('button', { name: 'Devam' }));
    await within(dialog).findByRole('heading', { description: 'Adım 2/2' });
    expect(within(dialog).getByRole('radio', { name: 'Eşit aylık taksit' })).toBeChecked();
    expect(within(dialog).getByRole('spinbutton', { name: /Taksit sayısı/ })).toHaveValue(4);
    expect(within(dialog).getByLabelText('Başlangıç dönemi')).toHaveValue('2027-01');
  });

  it('Esc tuşunda iken sihirbaz kapanır, hiçbir şey yazılmaz ve odak "Yeni iş" düğmesine döner (Req 2; AC-10)', async () => {
    const opened = await openWizard();
    await fillStepOne(opened);

    await opened.user.keyboard('{Escape}');

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(opened.trigger).toHaveFocus();
    expect(creates(opened.requests)).toHaveLength(0);
  });

  it('adım 2\'de "İptal" iken sihirbaz kapanır, hiçbir şey yazılmaz ve odak "Yeni iş" düğmesine döner (Req 2; AC-10)', async () => {
    const { dialog, user, trigger, requests } = await openStepTwo();

    await user.click(within(dialog).getByRole('button', { name: 'İptal' }));

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(trigger).toHaveFocus();
    expect(creates(requests)).toHaveLength(0);
  });

  it('"İş aç" iken "Kaydediliyor…" gösterir, bütün düğmeleri kapatır ve ikinci gönderim ikinci iş açmaz; başarıda sihirbaz kapanır (Req 6, 8; öz-eleştiri G1; AC-7, AC-10; mockup #yeni-is-kaydediliyor)', async () => {
    const pending = deferred();
    const { dialog, user, requests } = await openStepTwo('finance', {
      create: () => pending.promise,
    });

    await user.click(within(dialog).getByRole('button', { name: 'İş aç' }));

    const saving = await within(dialog).findByRole('button', { name: 'Kaydediliyor…' });
    expect(saving).toBeDisabled();
    expect(within(dialog).getByRole('button', { name: 'Geri' })).toBeDisabled();
    expect(within(dialog).getByRole('button', { name: 'İptal' })).toBeDisabled();
    expect(dialog).toHaveAttribute('aria-busy', 'true');
    // Esc ve form gönderimi kayıt sürerken bir şey yapmaz.
    await user.keyboard('{Escape}');
    (dialog.querySelector('form') as HTMLFormElement).requestSubmit();
    expect(screen.getByRole('dialog', { name: TITLE })).toBeInTheDocument();
    expect(creates(requests)).toHaveLength(1);
    expect(creates(requests)[0]?.body).toEqual({
      date: '2026-12-06',
      amount: '360.000,00',
      template: 'one_time',
      startPeriod: '2026-12',
      customerId: KARTAL.id,
      subject: DIRECT_SUBJECT,
    });

    pending.resolve(json(201, CREATED_DIRECT_JOB));

    await waitFor(() => {
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    });
    expect(creates(requests)).toHaveLength(1);
  });

  it('kayıt başarısız olduğunda iken "İş açılamadı…" uyarısı odakta; sihirbaz açık, girdiler korunur ve yeniden denenir (Req 8; AC-10; mockup #yeni-is-hata)', async () => {
    let fail = true;
    const { dialog, user, requests } = await openStepTwo('finance', {
      create: () => (fail ? problem(500, 'Hata') : json(201, CREATED_DIRECT_JOB)),
    });
    await user.click(within(dialog).getByRole('radio', { name: 'Eşit aylık taksit' }));
    await within(dialog).findByText('Bölünemeyen kuruş farkı son taksitte.');
    await waitFor(() => {
      expect(within(dialog).getByRole('button', { name: 'İş aç' })).not.toHaveAttribute(
        'aria-disabled',
      );
    });

    await user.click(within(dialog).getByRole('button', { name: 'İş aç' }));

    const alert = await within(dialog).findByRole('alert');
    expect(alert).toHaveTextContent(NEW_JOB_ERROR_MESSAGE);
    await waitFor(() => {
      expect(alert).toHaveFocus();
    });
    expect(within(dialog).getByRole('radio', { name: 'Eşit aylık taksit' })).toBeChecked();
    expect(within(dialog).getByRole('button', { name: 'İş aç' })).toBeEnabled();

    fail = false;
    await user.click(within(dialog).getByRole('button', { name: 'İş aç' }));

    await waitFor(() => {
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    });
    expect(creates(requests)).toHaveLength(2);
    expect(creates(requests)[1]?.body).toMatchObject({ template: 'equal_installments' });
  });

  it("kayıt adım 1 alanıyla reddedildiğinde iken (ör. konu) adım 1'e dönülür, mesaj alanın yanında ve odak alanda (Req 7)", async () => {
    const { dialog, user } = await openStepTwo('finance', {
      create: () =>
        json(400, {
          title: 'Doğrulama',
          status: 400,
          errors: { Subject: ['Konu en çok 200 karakter olabilir.'] },
        }),
    });

    await user.click(within(dialog).getByRole('button', { name: 'İş aç' }));

    const subject = await within(dialog).findByRole('textbox', { name: /Konu/ });
    expect(subject).toHaveAccessibleDescription('Konu en çok 200 karakter olabilir.');
    await waitFor(() => {
      expect(subject).toHaveFocus();
    });
    expect(subject).toHaveValue(DIRECT_SUBJECT);
  });

  it('klavyeyle iken baştan sona doldurulup kaydedilir: müşteri seçici, alanlar, "Devam", şablon ve "İş aç"; Tab diyalog içinde döner (AC-11)', async () => {
    const { dialog, user, requests } = await openWizard();

    // Başlıktan Tab: müşteri seçici; yazınca liste açılır, Enter ilk sonucu seçer.
    await user.tab();
    const customer = within(dialog).getByRole('combobox', { name: /Müşteri/ });
    expect(customer).toHaveFocus();
    await user.keyboard('Kar');
    await within(dialog).findByRole('option', { name: KARTAL.title });
    await user.keyboard('{Enter}');
    expect(customer).toHaveValue(KARTAL.title);
    await user.tab();
    await user.keyboard(DIRECT_SUBJECT);
    await user.tab();
    expect(within(dialog).getByLabelText('Sözleşme tarihi (zorunlu)')).toHaveFocus();
    await user.tab();
    await user.keyboard('360.000,00{Enter}');

    await within(dialog).findByRole('heading', { description: 'Adım 2/2' });
    // Şablon grubu ok tuşlarıyla: Tek seferlik → Eşit aylık taksit.
    await user.tab();
    expect(within(dialog).getByRole('radio', { name: 'Tek seferlik' })).toHaveFocus();
    await user.keyboard('{ArrowDown}');
    expect(within(dialog).getByRole('radio', { name: 'Eşit aylık taksit' })).toBeChecked();
    await within(dialog).findByText('Bölünemeyen kuruş farkı son taksitte.');

    // Son düğmeden Tab başa döner (odak tuzağı).
    within(dialog).getByRole('button', { name: 'İptal' }).focus();
    await user.tab();
    expect(within(dialog).getByRole('heading', { level: 3 })).not.toHaveFocus();
    expect(dialog.contains(document.activeElement)).toBe(true);

    const open = within(dialog).getByRole('button', { name: 'İş aç' });
    await waitFor(() => {
      expect(open).not.toHaveAttribute('aria-disabled');
    });
    open.focus();
    await user.keyboard('{Enter}');

    await waitFor(() => {
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    });
    expect(creates(requests)[0]?.body).toMatchObject({
      customerId: KARTAL.id,
      subject: DIRECT_SUBJECT,
      amount: '360.000,00',
      template: 'equal_installments',
      installments: 3,
    });
  });
});
