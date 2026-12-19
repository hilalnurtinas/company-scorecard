// Spec 0037 — iş paneli (Req 3–11; AC-1, AC-2, AC-3, AC-4, AC-7, AC-8, AC-9, AC-10, AC-11; mockup
// 0037 #is-paneli-*). Özet, satır özeti (Tahsil edilen / Açık), satır durumları ve olaylar sahte
// sunucudan gelir; önyüz yalnız biçimlendirir.
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { withOrganization } from '../test/customers';
import { deferred, json, mockFetch, problem, type Handler } from '../test/fetch';
import { freezeClock, renderAt, signIn } from '../test/render';
import {
  JOB_005_COMPLETED_DETAIL,
  JOB_005_DIRECT_DETAIL,
  JOB_005_ID,
  JOB_006_CANCEL_REASON,
  JOB_006_CANCELLED_DETAIL,
  JOB_006_DETAIL,
  JOB_006_ID,
  JOB_007_ENDED_DETAIL,
  JOB_007_ID,
  JOB_007_OPEN_ENDED_DETAIL,
  LINE_001,
  LINE_004,
  linePage,
  SUMMARY,
} from '../test/revenue';
import { quotePath, revenueJobPath } from '../router';

type Role = 'owner' | 'sales' | 'finance' | 'viewer';

const LIST_PATH = '/is-ve-gelir-plani';

interface Recorded {
  method: string;
  path: string;
  body?: unknown;
}

/** Sahte sunucu: `jobs` iş kimliğine göre GET yanıtı (değiştirilebilir); POST'lar kaydedilir. */
function jobApi(role: Role, jobs: Record<string, Handler>, post?: Handler) {
  const requests: Recorded[] = [];
  const handler: Handler = async (request) => {
    const url = new URL(request.url);
    const entry: Recorded = { method: request.method, path: url.pathname };
    if (request.method === 'POST') entry.body = await request.clone().json();
    requests.push(entry);
    if (url.pathname === '/api/revenue-lines/summary') return json(200, SUMMARY);
    if (url.pathname === '/api/revenue-lines') return json(200, linePage([LINE_001, LINE_004]));
    // Teklif Hattı'na geçişte teklif isteği yanıtsız kalır: 404'ün listeye yönlendirmesi adres
    // denetimiyle yarışmaz.
    if (url.pathname.startsWith('/api/quotes')) return new Promise<Response>(() => undefined);
    if (request.method === 'POST' && post !== undefined) return post(request);
    const match = /^\/api\/jobs\/([^/]+)$/.exec(url.pathname);
    const job = match === null ? undefined : jobs[match[1] as string];
    if (job !== undefined) return job(request);
    return problem(404, 'Bulunamadı');
  };
  return { handler: withOrganization(role, handler), requests };
}

function jobGets(requests: Recorded[], id: string) {
  return requests.filter((r) => r.method === 'GET' && r.path === `/api/jobs/${id}`);
}

async function openJob(id: string, role: Role, jobs: Record<string, Handler>, post?: Handler) {
  const fake = jobApi(role, jobs, post);
  mockFetch(fake.handler);
  renderAt(revenueJobPath(id));
  const heading = await screen.findByRole('heading', { level: 3, name: /^İŞ-00\d / });
  const panel = heading.closest('aside') as HTMLElement;
  return { panel, heading, requests: fake.requests };
}

function terms(container: HTMLElement) {
  const list = container.querySelector('dl') as HTMLElement;
  const dts = within(list)
    .getAllByRole('term')
    .map((dt) => dt.textContent);
  const dds = within(list)
    .getAllByRole('definition')
    .map((dd) => dd.textContent);
  return Object.fromEntries(dts.map((term, index) => [term, dds[index]]));
}

function rows(table: HTMLElement) {
  return within(table)
    .getAllByRole('row')
    .slice(1)
    .map((row) => [...row.querySelectorAll('th, td')].map((cell) => cell.textContent));
}

function history(panel: HTMLElement) {
  return within(within(panel).getByRole('list', { name: 'Geçmiş' }))
    .getAllByRole('listitem')
    .map((item) => item.textContent);
}

function buttons(panel: HTMLElement) {
  return within(panel)
    .queryAllByRole('button')
    .map((button) => button.textContent)
    .filter((label) => label !== '×');
}

const ok = (body: unknown) => () => json(200, body);

describe('JobPanel', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('teklifli AKTİF işte iken başlık iş no ve AKTİF rozeti (odakta); Müşteri, Teklif, Kazanma tarihi, sözleşme, dağıtım, Tahsil edilen ve Açık sunucudan; 6 satırlı tablo ve Toplam; tahsilat düğmesi yok (AC-1, AC-3)', async () => {
    const { panel, heading } = await openJob(JOB_006_ID, 'finance', {
      [JOB_006_ID]: ok(JOB_006_DETAIL),
    });

    expect(panel).toHaveAccessibleName('İş ayrıntısı');
    expect(heading).toHaveAccessibleName('İŞ-006 AKTİF');
    expect(heading).toHaveFocus();
    expect(within(heading).getByText('AKTİF')).toHaveAttribute(
      'class',
      'sk-badge sk-badge-info jp-head-badge',
    );
    expect(terms(panel)).toEqual({
      Müşteri: 'Şimşek Elektrik Taahhüt',
      Teklif: 'TKF-2026-021',
      'Kazanma tarihi': '10.10.2026',
      'Sözleşme tutarı': '₺630.000,00',
      Dağıtım: '6 eşit aylık taksit',
      'Tahsil edilen': '₺105.000,00 · 1 satır',
      Açık: '₺525.000,00 · 5 satır',
    });
    const table = within(panel).getByRole('table', { name: 'Gelir planı' });
    expect(rows(table)).toEqual([
      ['Ekim 2026 2026-10', '₺105.000,00', 'TAHSİL EDİLDİ'],
      ['Kasım 2026 2026-11', '₺105.000,00', 'GECİKTİ · 19 g'],
      ['Aralık 2026 2026-12', '₺105.000,00', 'BEKLİYOR'],
      ['Ocak 2027 2027-01', '₺105.000,00', 'BEKLİYOR'],
      ['Şubat 2027 2027-02', '₺105.000,00', 'BEKLİYOR'],
      ['Mart 2027 2027-03', '₺105.000,00', 'BEKLİYOR'],
      ['Toplam', '₺630.000,00', ''],
    ]);
    // Her dönem satır paneline klavyeyle ulaşılan bağlantıdır; adı dönemi içerir.
    expect(within(table).getByRole('link', { name: 'Kasım 2026 satırını aç' })).toBeVisible();
    // Adresle açıldı: "← Satıra dön" yok. Tahsilat ve geri alma iş panelinde yok (Req 4).
    expect(within(panel).queryByRole('link', { name: /Satıra dön/ })).not.toBeInTheDocument();
    expect(within(panel).queryByRole('button', { name: 'Tahsil edildi' })).not.toBeInTheDocument();
    expect(
      within(panel).queryByRole('button', { name: 'Tahsilatı geri al' }),
    ).not.toBeInTheDocument();
    expect(history(panel)).toEqual([
      'Teklif kazanıldı · TKF-2026-021Selin Uçar · 10.10.2026 16:20',
    ]);
  });

  it('"Teklif" bağlantısı iken Teklif Hattı\'nda o teklifin panelini açar (AC-2)', async () => {
    const { panel } = await openJob(JOB_006_ID, 'viewer', { [JOB_006_ID]: ok(JOB_006_DETAIL) });

    await userEvent.setup().click(within(panel).getByRole('link', { name: 'TKF-2026-021' }));

    expect(window.location.pathname).toBe(quotePath(JOB_006_DETAIL.quoteId));
  });

  it('teklifsiz işte iken "Teklif: Doğrudan sözleşme", "Konu" ve "Sözleşme tarihi" görünür; Açık sıfırken "₺0,00 · 0 satır"; Geçmiş "İş açıldı · doğrudan sözleşme" (AC-2, AC-10)', async () => {
    const { panel } = await openJob(JOB_005_ID, 'finance', {
      [JOB_005_ID]: ok(JOB_005_DIRECT_DETAIL),
    });

    expect(terms(panel)).toEqual({
      Müşteri: 'Yıldız Gıda San. ve Tic.',
      Teklif: 'Doğrudan sözleşme',
      Konu: 'Soğuk oda elektrik revizyonu',
      'Sözleşme tarihi': '02.10.2026',
      'Sözleşme tutarı': '₺84.000,00',
      Dağıtım: '2 eşit aylık taksit',
      'Tahsil edilen': '₺84.000,00 · 2 satır',
      Açık: '₺0,00 · 0 satır',
    });
    expect(within(panel).queryByRole('link', { name: /TKF/ })).not.toBeInTheDocument();
    expect(history(panel)).toEqual(['İş açıldı · doğrudan sözleşmeDerya Akın · 01.12.2026 11:05']);
    // Tüm satırlar tahsil edildi: iki düğme etkin (mockup #is-paneli-dogrudan-tamamlanabilir).
    expect(within(panel).getByRole('button', { name: 'İşi tamamla' })).toBeEnabled();
    expect(within(panel).getByRole('button', { name: 'İşi iptal et' })).toBeEnabled();
  });

  it('teklifsiz süresiz işte iken "Sözleşme tutarı (planlanan)", süresiz dağıtım ve "Tahsil edilen ₺0,00 · 0 satır"; "İşi tamamla" yok, "Sonlandır" var (AC-2, AC-7)', async () => {
    const { panel } = await openJob(JOB_007_ID, 'finance', {
      [JOB_007_ID]: ok(JOB_007_OPEN_ENDED_DETAIL),
    });

    expect(terms(panel)).toMatchObject({
      'Sözleşme tutarı (planlanan)': '₺270.000,00Süresiz; plan her ay bir ay uzar.',
      Dağıtım: 'Aylık tekrarlı · süresiz × ₺45.000,00',
      'Tahsil edilen': '₺0,00 · 0 satır',
      Açık: '₺270.000,00 · 6 satır',
    });
    expect(buttons(panel)).toEqual(['Sonlandır', 'İşi iptal et']);
  });

  it('sonlandırılmış süresiz işte iken "Sonlandırma" görünür, "Sonlandır" yok; bekleyen satır varken "İşi tamamla" pasif; Geçmiş\'te "Sonlandırıldı · son ay Mart 2027" (AC-2, AC-7, AC-10)', async () => {
    const { panel } = await openJob(JOB_007_ID, 'owner', {
      [JOB_007_ID]: ok(JOB_007_ENDED_DETAIL),
    });

    expect(terms(panel)).toMatchObject({
      'Sözleşme tutarı': '₺225.000,00',
      Dağıtım: 'Aylık tekrarlı · süresiz, sonlandırıldı (son ay Mart 2027) × ₺45.000,00',
      Sonlandırma: '06.12.2026 · Derya Akın',
    });
    expect(buttons(panel)).toEqual(['İşi tamamla', 'İşi iptal et']);
    expect(within(panel).getByRole('button', { name: 'İşi tamamla' })).toBeDisabled();
    expect(history(panel)).toEqual([
      'İş açıldı · doğrudan sözleşmeDerya Akın · 01.11.2026 10:00',
      'Sonlandırıldı · son ay Mart 2027Derya Akın · 06.12.2026 09:50',
    ]);
  });

  it('bekleyen satırlı işte iken "İşi tamamla" pasif ve "Tüm satırlar tahsil edilince tamamlanabilir · 5 satır tahsil bekliyor" açıklamasına bağlı; "İşi iptal et" etkin (AC-7)', async () => {
    const { panel } = await openJob(JOB_006_ID, 'finance', { [JOB_006_ID]: ok(JOB_006_DETAIL) });

    const complete = within(panel).getByRole('button', { name: 'İşi tamamla' });
    expect(complete).toBeDisabled();
    expect(complete).toHaveAccessibleDescription(
      'Tüm satırlar tahsil edilince tamamlanabilir · 5 satır tahsil bekliyor',
    );
    expect(within(panel).getByRole('button', { name: 'İşi iptal et' })).toBeEnabled();
  });

  it('İPTAL işte iken "Açık" yerine "İptal edilen", İptal ve Gerekçe görünür; satırlar İPTAL; düğme yok; Geçmiş "İş iptal edildi" (AC-2, AC-7, AC-10)', async () => {
    const { panel, heading } = await openJob(JOB_006_ID, 'owner', {
      [JOB_006_ID]: ok(JOB_006_CANCELLED_DETAIL),
    });

    expect(heading).toHaveAccessibleName('İŞ-006 İPTAL');
    expect(terms(panel)).toEqual({
      Müşteri: 'Şimşek Elektrik Taahhüt',
      Teklif: 'TKF-2026-021',
      'Kazanma tarihi': '10.10.2026',
      'Sözleşme tutarı': '₺630.000,00',
      Dağıtım: '6 eşit aylık taksit',
      İptal: '06.12.2026 · Derya Akın',
      Gerekçe: JOB_006_CANCEL_REASON,
      'Tahsil edilen': '₺105.000,00 · 1 satır',
      'İptal edilen': '₺525.000,00 · 5 satır',
    });
    const table = within(panel).getByRole('table', { name: 'Gelir planı' });
    expect(within(table).getAllByText('İPTAL')).toHaveLength(5);
    expect(buttons(panel)).toEqual([]);
    expect(history(panel)).toEqual([
      'Teklif kazanıldı · TKF-2026-021Selin Uçar · 10.10.2026 16:20',
      'İş iptal edildiDerya Akın · 06.12.2026 10:15',
    ]);
  });

  it('TAMAMLANDI işte iken "Açık" gösterilmez, "Tamamlanma" görünür; düğme yok (AC-2, AC-7)', async () => {
    const { panel } = await openJob(JOB_005_ID, 'finance', {
      [JOB_005_ID]: ok(JOB_005_COMPLETED_DETAIL),
    });

    expect(terms(panel)).toMatchObject({
      Tamamlanma: '06.12.2026 · Derya Akın',
      'Tahsil edilen': '₺84.000,00 · 2 satır',
    });
    expect(terms(panel)).not.toHaveProperty('Açık');
    expect(terms(panel)).not.toHaveProperty('İptal edilen');
    expect(buttons(panel)).toEqual([]);
  });

  it.each([
    ['sales', []],
    ['viewer', []],
    ['owner', ['İşi tamamla', 'İşi iptal et']],
    ['finance', ['İşi tamamla', 'İşi iptal et']],
  ] as const)('%s rolünde iken panel okunur; geçiş düğmeleri %j (AC-8)', async (role, expected) => {
    const { panel } = await openJob(JOB_005_ID, role, {
      [JOB_005_ID]: ok(JOB_005_DIRECT_DETAIL),
    });

    expect(terms(panel)).toHaveProperty('Teklif', 'Doğrudan sözleşme');
    expect(buttons(panel)).toEqual([...expected]);
  });

  it('yüklenirken iken panel meşgul, başlık/alan/tablo iskeleti ve "×" görünür (AC-11; mockup #is-paneli-yukleniyor)', async () => {
    const job = deferred();
    mockFetch(jobApi('finance', { [JOB_006_ID]: () => job.promise }).handler);
    renderAt(revenueJobPath(JOB_006_ID));

    const panel = await screen.findByRole('complementary', { name: 'İş ayrıntısı' });
    expect(panel).toHaveAttribute('aria-busy', 'true');
    expect(within(panel).getAllByTestId('job-panel-skeleton-field')).toHaveLength(6);
    expect(within(panel).getAllByTestId('job-panel-skeleton-row')).toHaveLength(4);
    expect(within(panel).getByRole('button', { name: 'Paneli kapat' })).toBeVisible();

    job.resolve(json(200, JOB_006_DETAIL));
    expect(await within(panel).findByRole('heading', { level: 3, name: /^İŞ-006/ })).toHaveFocus();
    expect(panel).not.toHaveAttribute('aria-busy');
  });

  it('yüklenemediğinde iken "İş yüklenemedi" ve "Yeniden dene" görünür, liste açık kalır; "Yeniden dene" işi yeniden ister (AC-11; mockup #is-paneli-hata)', async () => {
    let fail = true;
    const fake = jobApi('finance', {
      [JOB_006_ID]: () => (fail ? problem(500, 'Hata') : json(200, JOB_006_DETAIL)),
    });
    mockFetch(fake.handler);
    renderAt(revenueJobPath(JOB_006_ID));

    const alert = await screen.findByRole('alert');
    expect(within(alert).getByRole('heading', { name: 'İş yüklenemedi' })).toBeVisible();
    expect(alert).toHaveTextContent('Sunucuya ulaşılamadı. Verileriniz güvende.');
    expect(await screen.findByRole('table', { name: 'Gelir planı satırları' })).toBeVisible();

    fail = false;
    await userEvent.setup().click(within(alert).getByRole('button', { name: 'Yeniden dene' }));

    expect(await screen.findByRole('heading', { level: 3, name: /^İŞ-006/ })).toHaveFocus();
    expect(jobGets(fake.requests, JOB_006_ID)).toHaveLength(2);
  });

  it('iş yok ya da başka kurumunsa (404) iken panel kapanır, liste açık kalır (AC-9)', async () => {
    mockFetch(jobApi('finance', {}).handler);
    renderAt(revenueJobPath(JOB_006_ID));

    await waitFor(() => {
      expect(window.location.pathname).toBe(LIST_PATH);
    });
    expect(await screen.findByRole('table', { name: 'Gelir planı satırları' })).toBeVisible();
    expect(screen.queryByRole('complementary', { name: 'İş ayrıntısı' })).not.toBeInTheDocument();
  });

  it('Finans teklifsiz işi tamamladığında iken diyalog kapanır, "İş tamamlandı." duyurulur, panel GET ile yenilenir: TAMAMLANDI, Tamamlanma, Açık yok, Geçmiş\'te "İş tamamlandı"; odak başlıkta (AC-4)', async () => {
    let current: unknown = JOB_005_DIRECT_DETAIL;
    const { panel, requests } = await openJob(
      JOB_005_ID,
      'finance',
      { [JOB_005_ID]: () => json(200, current) },
      (request) => {
        if (new URL(request.url).pathname !== `/api/jobs/${JOB_005_ID}/complete`) {
          return problem(404, 'Bulunamadı');
        }
        current = JOB_005_COMPLETED_DETAIL;
        return json(200, JOB_005_COMPLETED_DETAIL);
      },
    );
    const user = userEvent.setup();

    await user.click(within(panel).getByRole('button', { name: 'İşi tamamla' }));
    const dialog = await screen.findByRole('dialog', { name: 'İşi tamamla' });
    expect(dialog).toHaveTextContent('Yıldız Gıda San. ve Tic.');
    await user.click(within(dialog).getByRole('button', { name: 'İşi tamamla' }));

    const heading = await within(panel).findByRole('heading', {
      level: 3,
      name: 'İŞ-005 TAMAMLANDI',
    });
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(within(panel).getByText('İş tamamlandı.')).toHaveAttribute('role', 'status');
    expect(within(panel).getByText('İş tamamlandı.')).toHaveAttribute('aria-live', 'polite');
    expect(heading).toHaveFocus();
    expect(terms(panel)).toMatchObject({ Tamamlanma: '06.12.2026 · Derya Akın' });
    expect(terms(panel)).not.toHaveProperty('Açık');
    expect(buttons(panel)).toEqual([]);
    expect(history(panel)).toEqual([
      'İş açıldı · doğrudan sözleşmeDerya Akın · 01.12.2026 11:05',
      'İş tamamlandıDerya Akın · 06.12.2026 09:40',
    ]);
    expect(requests.filter((r) => r.method === 'POST')).toEqual([
      { method: 'POST', path: `/api/jobs/${JOB_005_ID}/complete`, body: { version: 4 } },
    ]);
    expect(jobGets(requests, JOB_005_ID)).toHaveLength(2);
  });

  it('çakışmada iken "İş değişti" diyaloğu, "İşi yeniden aç" paneli sunucudaki son hâliyle yükler; odak başlıkta (AC-10)', async () => {
    let current: unknown = JOB_005_DIRECT_DETAIL;
    const { panel, requests } = await openJob(
      JOB_005_ID,
      'owner',
      { [JOB_005_ID]: () => json(200, current) },
      () => {
        // Başka bir oturum bu arada işi tamamladı: hiçbir şey yazılmaz.
        current = JOB_005_COMPLETED_DETAIL;
        return json(409, { title: 'Çakışma', status: 409, code: 'job.closed' });
      },
    );
    const user = userEvent.setup();

    await user.click(within(panel).getByRole('button', { name: 'İşi tamamla' }));
    await user.click(
      within(await screen.findByRole('dialog', { name: 'İşi tamamla' })).getByRole('button', {
        name: 'İşi tamamla',
      }),
    );
    const conflict = await screen.findByRole('dialog', { name: 'İş değişti' });
    await user.click(within(conflict).getByRole('button', { name: 'İşi yeniden aç' }));

    const heading = await within(panel).findByRole('heading', {
      level: 3,
      name: 'İŞ-005 TAMAMLANDI',
    });
    expect(heading).toHaveFocus();
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(within(panel).getByRole('status')).toHaveTextContent('');
    expect(jobGets(requests, JOB_005_ID)).toHaveLength(2);
  });

  it('"×" ve Esc iken paneli kapatır, liste açık kalır; diyalog açıkken Esc yalnız diyaloğu kapatır (Req 2)', async () => {
    const { panel } = await openJob(JOB_006_ID, 'finance', { [JOB_006_ID]: ok(JOB_006_DETAIL) });
    const user = userEvent.setup();

    await user.click(within(panel).getByRole('button', { name: 'İşi iptal et' }));
    await screen.findByRole('dialog', { name: 'İşi iptal et' });
    await user.keyboard('{Escape}');
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(window.location.pathname).toBe(revenueJobPath(JOB_006_ID));

    await user.keyboard('{Escape}');
    expect(window.location.pathname).toBe(LIST_PATH);
    expect(screen.queryByRole('complementary', { name: 'İş ayrıntısı' })).not.toBeInTheDocument();
    expect(screen.getByRole('table', { name: 'Gelir planı satırları' })).toBeVisible();
  });

  it('"×" iken paneli kapatır', async () => {
    const { panel } = await openJob(JOB_006_ID, 'viewer', { [JOB_006_ID]: ok(JOB_006_DETAIL) });

    await userEvent.setup().click(within(panel).getByRole('button', { name: 'Paneli kapat' }));

    expect(window.location.pathname).toBe(LIST_PATH);
  });
});
