// Spec 0012 — gelir planı satırı paneli (Req 5, 6, 15; AC-2 "Bölünerek oluştu", AC-11 panel beş
// durumu, AC-12 düğme görünürlüğü; mockup 0012 #satir-*). Durum, gün sayısı ve olaylar sahte
// sunucudan gelir. Spec 0013 — "Tahsilatı geri al" (Req 1, 6, 8, 12; AC-4 yenileme, AC-5 Geçmiş,
// AC-9 panelin üç durumu ve başarı, AC-10 rol; mockup 0013 #satir-*, #geri-alma-basari).
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { withOrganization } from '../test/customers';
import { deferred, json, mockFetch, problem, type Handler } from '../test/fetch';
import { freezeClock, renderAt, signIn } from '../test/render';
import {
  DETAIL_001,
  DETAIL_001_PARTIAL,
  DETAIL_001_REMAINDER,
  DETAIL_003,
  DETAIL_003_JOB_COMPLETED,
  DETAIL_003_REVERSED,
  DETAIL_004,
  DETAIL_006_CANCELLED,
  DETAIL_009_DIRECT,
  JOB_006_ID,
  LINE_001,
  LINE_001_REMAINDER,
  LINE_003,
  LINE_004,
  LINE_006_CANCELLED,
  linePage,
  REVERSAL_REASON,
  SUMMARY,
} from '../test/revenue';
import { REVERSE_CONFLICT_MESSAGE } from './ReverseCollectionDialog';
import {
  DIRECT_CONTRACT_LABEL,
  JOB_CANCELLED_NOTE,
  JOB_COMPLETED_NOTE,
  REVERSED_MESSAGE,
} from './RevenueLinePanel';
import { revenueJobPath } from '../router';

type Role = 'owner' | 'sales' | 'finance' | 'viewer';

const PATH = '/is-ve-gelir-plani';
const DETAILS: Record<string, unknown> = {
  [LINE_001.id]: DETAIL_001,
  [LINE_004.id]: DETAIL_004,
  [LINE_003.id]: DETAIL_003,
  [LINE_001_REMAINDER.id]: DETAIL_001_REMAINDER,
  [DETAIL_009_DIRECT.id]: DETAIL_009_DIRECT,
};

function panelApi(role: Role, detail?: Handler) {
  const handler: Handler = (request) => {
    const path = new URL(request.url).pathname;
    if (path === '/api/revenue-lines/summary') return json(200, SUMMARY);
    if (path === '/api/revenue-lines') {
      return json(200, linePage([LINE_001, LINE_001_REMAINDER, LINE_004, LINE_003]));
    }
    if (detail !== undefined) return detail(request);
    const id = path.slice('/api/revenue-lines/'.length);
    const found = DETAILS[id];
    return found === undefined ? problem(404, 'Bulunamadı') : json(200, found);
  };
  return withOrganization(role, handler);
}

async function openPanel(id: string, role: Role = 'finance', detail?: Handler) {
  mockFetch(panelApi(role, detail));
  renderAt(`${PATH}/${id}`);
  const heading = await screen.findByRole('heading', { level: 3, name: /^İŞ-00\d · / });
  return heading.closest('aside') as HTMLElement;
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

function history(panel: HTMLElement) {
  return within(panel)
    .getAllByRole('listitem')
    .map((item) => item.textContent);
}

describe('RevenueLinePanel', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('BEKLİYOR satırda iken iş no ve dönem başlıkta (odakta); müşteri, teklif, dönem, kuruşlu tutar, mavi rozet ve "Tahsil edildi" gösterilir; Geçmiş boştur', async () => {
    const panel = await openPanel(LINE_004.id);

    const heading = within(panel).getByRole('heading', { level: 3, name: 'İŞ-004 · Aralık 2026' });
    expect(heading).toHaveFocus();
    expect(panel).toHaveAccessibleName('Satır ayrıntısı');
    expect(terms(panel)).toEqual({
      İş: 'İŞ-004 · İşi göster',
      Müşteri: 'Kuzeyrüzgarı Enerji A.Ş.',
      Teklif: 'TKF-2026-044',
      Dönem: 'Aralık 2026',
      Tutar: '₺612.000,00',
      Durum: 'BEKLİYOR',
    });
    expect(within(panel).getByText('BEKLİYOR')).toHaveClass('sk-badge-info');
    expect(within(panel).getByRole('button', { name: 'Tahsil edildi' })).toHaveClass(
      'sk-btn-primary',
    );
    expect(within(panel).getByRole('heading', { level: 4, name: 'Geçmiş' })).toBeVisible();
    expect(panel).toHaveTextContent('Bu satırda henüz tahsilat yok.');
  });

  it('GECİKTİ satırda iken kırmızı "GECİKTİ · N g" rozeti ve "Tahsil edildi" gösterilir', async () => {
    const panel = await openPanel(LINE_001.id);

    expect(within(panel).getByRole('heading', { level: 3 })).toHaveTextContent(
      'İŞ-001 · Kasım 2026',
    );
    expect(terms(panel)).toMatchObject({
      Müşteri: 'Dorukkaya İnşaat A.Ş.',
      Teklif: 'TKF-2026-041',
      Tutar: '₺416.666,83',
      Durum: 'GECİKTİ · 6 g',
    });
    expect(within(panel).getByText('GECİKTİ · 6 g')).toHaveClass('sk-badge-danger');
    expect(within(panel).getByRole('button', { name: 'Tahsil edildi' })).toBeVisible();
  });

  it('TAHSİL EDİLDİ satırda iken tahsilat ayrıntısı ve Geçmiş gösterilir; "Tahsil edildi" düğmesi yoktur', async () => {
    const panel = await openPanel(LINE_003.id, 'owner');

    expect(terms(panel)).toEqual({
      İş: 'İŞ-003 · İşi göster',
      Müşteri: 'Mavitaş Gıda A.Ş.',
      Teklif: 'TKF-2026-033',
      Dönem: 'Ekim 2026',
      Tutar: '₺95.000,00',
      Durum: 'TAHSİL EDİLDİ',
      'Tahsilat tarihi': '02.12.2026',
      'Tahsil edilen': '₺95.000,00',
      Not: 'Havale, 2 ay gecikmeli',
      Kaydeden: 'Derya Akın',
      'Kayıt zamanı': '02.12.2026 14:20',
    });
    expect(within(panel).getByText('TAHSİL EDİLDİ')).toHaveClass('sk-badge-success');
    expect(within(panel).queryByRole('button', { name: 'Tahsil edildi' })).not.toBeInTheDocument();
    expect(history(panel)).toEqual(['Tahsil edildi · ₺95.000,00Derya Akın · 02.12.2026 14:20']);
  });

  it('kısmi tahsil edilmiş satırda iken Geçmiş "(kısmi)" tahsilatı ve kalanın yeni satıra bölündüğünü gösterir', async () => {
    const panel = await openPanel(LINE_001.id, 'finance', () => json(200, DETAIL_001_PARTIAL));

    expect(history(panel)).toEqual([
      'Tahsil edildi · ₺250.000,00 (kısmi)Selim Boreas · 06.12.2026 10:42',
      'Bölündü · kalan ₺166.666,83 yeni satıra (Kasım 2026)Selim Boreas · 06.12.2026 10:42',
    ]);
  });

  it('kısmi tahsilattan doğan satırda iken Geçmiş "Bölünerek oluştu · ₺166.666,83 (Kasım 2026 satırından)" gösterir', async () => {
    const panel = await openPanel(LINE_001_REMAINDER.id);

    expect(terms(panel)).toMatchObject({ Tutar: '₺166.666,83', Durum: 'GECİKTİ · 6 g' });
    expect(history(panel)).toEqual([
      'Bölünerek oluştu · ₺166.666,83 (Kasım 2026 satırından)Derya Akın · 06.12.2026 10:42',
    ]);
    expect(within(panel).getByRole('button', { name: 'Tahsil edildi' })).toBeVisible();
  });

  it.each(['sales', 'viewer'] as const)(
    '%s rolünde iken BEKLİYOR ve GECİKTİ satırda ayrıntı görünür ama "Tahsil edildi" düğmesi yoktur',
    async (role) => {
      const panel = await openPanel(LINE_001.id, role);
      expect(terms(panel)).toMatchObject({ Durum: 'GECİKTİ · 6 g' });
      expect(
        within(panel).queryByRole('button', { name: 'Tahsil edildi' }),
      ).not.toBeInTheDocument();
      expect(panel).toHaveTextContent('Bu satırda henüz tahsilat yok.');
    },
  );

  it.each(['sales', 'viewer'] as const)(
    '%s rolünde BEKLİYOR satırda iken "Tahsil edildi" düğmesi yoktur',
    async (role) => {
      const panel = await openPanel(LINE_004.id, role);
      expect(
        within(panel).queryByRole('button', { name: 'Tahsil edildi' }),
      ).not.toBeInTheDocument();
    },
  );

  it('satır yüklenirken iken panel meşguldür; yüklenemezse "Yeniden dene" satırı yeniden ister', async () => {
    const first = deferred();
    let calls = 0;
    mockFetch(
      panelApi('finance', () => {
        calls += 1;
        return calls === 1 ? first.promise : json(200, DETAIL_001);
      }),
    );
    renderAt(`${PATH}/${LINE_001.id}`);

    const busy = await screen.findByRole('complementary', { name: 'Satır ayrıntısı' });
    expect(busy).toHaveAttribute('aria-busy', 'true');

    first.resolve(problem(500, 'Hata'));
    const alert = await within(busy.parentElement as HTMLElement).findByRole('alert');
    expect(alert).toHaveTextContent('Satır yüklenemedi');
    await userEvent.setup().click(within(alert).getByRole('button', { name: 'Yeniden dene' }));

    expect(
      await screen.findByRole('heading', { level: 3, name: 'İŞ-001 · Kasım 2026' }),
    ).toBeInTheDocument();
  });

  it('satır bulunamadığında iken (başka kurumun ya da yok) panel kapanır ve liste açık kalır', async () => {
    mockFetch(panelApi('finance', () => problem(404, 'Bulunamadı')));
    renderAt(`${PATH}/d0000099-0000-4000-8000-000000000099`);

    await waitFor(() => {
      expect(window.location.pathname).toBe(PATH);
    });
    expect(await screen.findByRole('table', { name: 'Gelir planı satırları' })).toBeVisible();
    expect(
      screen.queryByRole('complementary', { name: 'Satır ayrıntısı' }),
    ).not.toBeInTheDocument();
  });

  it('× ya da Esc ile iken panel kapanır, liste ve süzgeç korunur', async () => {
    const panel = await openPanel(LINE_001.id);
    const user = userEvent.setup();
    await user.click(screen.getByRole('button', { name: 'GECİKTİ' }));

    await user.click(within(panel).getByRole('button', { name: 'Paneli kapat' }));
    expect(window.location.pathname).toBe(PATH);
    expect(
      screen.queryByRole('complementary', { name: 'Satır ayrıntısı' }),
    ).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'GECİKTİ' })).toHaveAttribute('aria-pressed', 'true');

    await user.click(screen.getByText('İŞ-004'));
    await screen.findByRole('heading', { level: 3, name: 'İŞ-004 · Aralık 2026' });
    await user.keyboard('{Escape}');
    expect(window.location.pathname).toBe(PATH);
  });

  it.each(['owner', 'finance'] as const)(
    '%s rolünde TAHSİL EDİLDİ satırda iken "Tahsilatı geri al" ikincil düğmesi gösterilir; "Tahsil edildi" yoktur',
    async (role) => {
      const panel = await openPanel(LINE_003.id, role);

      const reverse = within(panel).getByRole('button', { name: 'Tahsilatı geri al' });
      expect(reverse).toHaveClass('sk-btn');
      expect(reverse).not.toHaveClass('sk-btn-primary');
      expect(
        within(panel).queryByRole('button', { name: 'Tahsil edildi' }),
      ).not.toBeInTheDocument();
    },
  );

  it.each(['sales', 'viewer'] as const)(
    '%s rolünde TAHSİL EDİLDİ satırda iken ayrıntı ve Geçmiş görünür ama "Tahsilatı geri al" düğmesi yoktur',
    async (role) => {
      const panel = await openPanel(LINE_003.id, role);

      expect(terms(panel)).toMatchObject({ Durum: 'TAHSİL EDİLDİ', Kaydeden: 'Derya Akın' });
      expect(history(panel)).toEqual(['Tahsil edildi · ₺95.000,00Derya Akın · 02.12.2026 14:20']);
      expect(within(panel).queryByRole('button')).toHaveAccessibleName('Paneli kapat');
      expect(
        within(panel).queryByRole('button', { name: 'Tahsilatı geri al' }),
      ).not.toBeInTheDocument();
    },
  );

  it.each([LINE_001.id, LINE_004.id])(
    'BEKLİYOR ya da GECİKTİ satırda (%s) iken "Tahsilatı geri al" düğmesi yoktur',
    async (id) => {
      const panel = await openPanel(id, 'owner');
      expect(within(panel).getByRole('button', { name: 'Tahsil edildi' })).toBeVisible();
      expect(
        within(panel).queryByRole('button', { name: 'Tahsilatı geri al' }),
      ).not.toBeInTheDocument();
    },
  );

  it('geri alınmış satırda iken Geçmiş "Tahsil edildi"nin altında geri almayı, gerekçeyi, işlemi yapanı ve zamanı gösterir; satırda "Tahsil edildi" düğmesi vardır', async () => {
    const panel = await openPanel(LINE_003.id, 'finance', () => json(200, DETAIL_003_REVERSED));

    expect(history(panel)).toEqual([
      'Tahsil edildi · ₺95.000,00Derya Akın · 02.12.2026 14:20',
      `Tahsilat geri alındı · ₺95.000,00 (02.12.2026)Gerekçe: ${REVERSAL_REASON}Derya Akın · 06.12.2026 11:05`,
    ]);
    expect(terms(panel)).toEqual({
      İş: 'İŞ-003 · İşi göster',
      Müşteri: 'Mavitaş Gıda A.Ş.',
      Teklif: 'TKF-2026-033',
      Dönem: 'Ekim 2026',
      Tutar: '₺95.000,00',
      Durum: 'GECİKTİ · 36 g',
    });
    expect(within(panel).getByRole('button', { name: 'Tahsil edildi' })).toBeVisible();
    expect(
      within(panel).queryByRole('button', { name: 'Tahsilatı geri al' }),
    ).not.toBeInTheDocument();
  });

  describe('tahsilatı geri alma', () => {
    /** TAHSİL EDİLDİ İŞ-003 için sahte API; geri alma yanıtı `reverse`, istekler kaydedilir. */
    function reverseApi(reverse: Handler) {
      const requests: string[] = [];
      let detail: unknown = DETAIL_003;
      const handler: Handler = async (request) => {
        const path = new URL(request.url).pathname;
        requests.push(`${request.method} ${path}`);
        if (path === '/api/revenue-lines/summary') return json(200, SUMMARY);
        if (path === '/api/revenue-lines') return json(200, linePage([LINE_003, LINE_004]));
        if (request.method === 'POST' && path.endsWith('/reverse-collection')) {
          const response = await reverse(request);
          if (response.ok) detail = await response.clone().json();
          return response;
        }
        if (path === `/api/revenue-lines/${LINE_003.id}`) return json(200, detail);
        return problem(404, 'Bulunamadı');
      };
      return { handler: withOrganization('finance', handler), requests };
    }

    async function reverseWith(reverse: Handler) {
      const fake = reverseApi(reverse);
      mockFetch(fake.handler);
      renderAt(`${PATH}/${LINE_003.id}`);
      const heading = await screen.findByRole('heading', { level: 3, name: 'İŞ-003 · Ekim 2026' });
      const panel = heading.closest('aside') as HTMLElement;
      const user = userEvent.setup();
      const trigger = within(panel).getByRole('button', { name: 'Tahsilatı geri al' });
      await user.click(trigger);
      const dialog = await screen.findByRole('dialog', { name: 'Tahsilatı geri al' });
      await user.type(within(dialog).getByLabelText('Gerekçe (zorunlu)'), REVERSAL_REASON);
      return { dialog, panel, trigger, user, requests: fake.requests };
    }

    function count(requests: string[], request: string) {
      return requests.filter((r) => r === request).length;
    }

    it('başarıda iken diyalog kapanır; panel "Tahsilat geri alındı." duyurur, odak başlıkta, satır GECİKTİ ve "Tahsil edildi" düğmesiyle, Geçmiş\'te geri alma görünür; liste ve kartlar yenilenir', async () => {
      const { dialog, panel, user, requests } = await reverseWith(() =>
        json(200, DETAIL_003_REVERSED),
      );
      const listBefore = count(requests, 'GET /api/revenue-lines');
      const summaryBefore = count(requests, 'GET /api/revenue-lines/summary');

      await user.click(within(dialog).getByRole('button', { name: 'Tahsilatı geri al' }));

      await waitFor(() => {
        expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
      });
      const status = within(panel).getByRole('status');
      expect(status).toHaveTextContent(REVERSED_MESSAGE);
      expect(status).toHaveAttribute('aria-live', 'polite');
      expect(status).toHaveClass('rv-ok');
      expect(
        within(panel).getByRole('heading', { level: 3, name: 'İŞ-003 · Ekim 2026' }),
      ).toHaveFocus();
      expect(within(panel).getByText('GECİKTİ · 36 g')).toHaveClass('sk-badge-danger');
      expect(terms(panel)).not.toHaveProperty('Tahsilat tarihi');
      expect(within(panel).getByRole('button', { name: 'Tahsil edildi' })).toBeVisible();
      expect(
        within(panel).queryByRole('button', { name: 'Tahsilatı geri al' }),
      ).not.toBeInTheDocument();
      expect(history(panel)).toHaveLength(2);
      expect(history(panel)[1]).toContain(`Gerekçe: ${REVERSAL_REASON}`);
      await waitFor(() => {
        expect(count(requests, 'GET /api/revenue-lines')).toBe(listBefore + 1);
      });
      expect(count(requests, 'GET /api/revenue-lines/summary')).toBe(summaryBefore + 1);
      expect(count(requests, `POST /api/revenue-lines/${LINE_003.id}/reverse-collection`)).toBe(1);
    });

    it('çakışmada iken "Satırı yeniden aç" diyaloğu kapatır ve satırı sunucudan yeniden yükler; başarı mesajı gösterilmez', async () => {
      const { dialog, user, requests } = await reverseWith(() =>
        json(409, { title: 'Çakışma', status: 409, code: 'revenue_line.concurrency_conflict' }),
      );
      const detailsBefore = count(requests, `GET /api/revenue-lines/${LINE_003.id}`);

      await user.click(within(dialog).getByRole('button', { name: 'Tahsilatı geri al' }));
      const alert = await within(dialog).findByRole('alert');
      expect(alert).toHaveTextContent(REVERSE_CONFLICT_MESSAGE);
      await user.click(within(alert).getByRole('button', { name: 'Satırı yeniden aç' }));

      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
      expect(
        await screen.findByRole('heading', { level: 3, name: 'İŞ-003 · Ekim 2026' }),
      ).toBeInTheDocument();
      expect(count(requests, `GET /api/revenue-lines/${LINE_003.id}`)).toBe(detailsBefore + 1);
      expect(screen.queryByText(REVERSED_MESSAGE)).not.toBeInTheDocument();
    });

    it('satırın işi bu arada kapandığında iken (409 revenue_line.job_closed) çakışma iletisi gösterilir, bağlantı hatası değil (spec 0031 Req 13)', async () => {
      const { dialog, user } = await reverseWith(() =>
        json(409, { title: 'Çakışma', status: 409, code: 'revenue_line.job_closed' }),
      );

      await user.click(within(dialog).getByRole('button', { name: 'Tahsilatı geri al' }));

      const alert = await within(dialog).findByRole('alert');
      expect(alert).toHaveTextContent(REVERSE_CONFLICT_MESSAGE);
      expect(within(alert).getByRole('button', { name: 'Satırı yeniden aç' })).toBeVisible();
    });

    it('Esc tuşunda iken yalnız diyalog kapanır (panel açık kalır), hiçbir şey yazılmaz ve odak "Tahsilatı geri al" düğmesine döner', async () => {
      const { panel, trigger, user, requests } = await reverseWith(() =>
        json(200, DETAIL_003_REVERSED),
      );

      await user.keyboard('{Escape}');

      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
      expect(trigger).toHaveFocus();
      expect(window.location.pathname).toBe(`${PATH}/${LINE_003.id}`);
      expect(requests.filter((r) => r.startsWith('POST'))).toEqual([]);
      expect(within(panel).getByText('TAHSİL EDİLDİ')).toBeInTheDocument();
    });
  });

  // Spec 0031 Req 9, 11 (AC-6; mockup 0031 #gelir-plani-iptal-satir, #gelir-plani-tamamlanmis-satir).
  describe('kapalı iş', () => {
    it.each(['owner', 'finance'] as const)(
      '%s rolünde iptal edilmiş işin satırında iken "İş durumu" ve satır İPTAL (nötr), açıklama gösterilir; "Tahsil edildi" ve "Tahsilatı geri al" yoktur; Geçmiş\'te iş olayı görünür',
      async (role) => {
        const panel = await openPanel(LINE_006_CANCELLED.id, role, () =>
          json(200, DETAIL_006_CANCELLED),
        );

        expect(terms(panel)).toEqual({
          İş: 'İŞ-006 · İşi göster',
          Müşteri: 'Şimşek Elektrik Taahhüt',
          Teklif: 'TKF-2026-013',
          'İş durumu': 'İPTAL',
          Dönem: 'Aralık 2026',
          Tutar: '₺105.000,00',
          Durum: 'İPTAL',
        });
        for (const badge of within(panel).getAllByText('İPTAL')) {
          expect(badge).toHaveAttribute('class', 'sk-badge');
        }
        expect(within(panel).getByText(JOB_CANCELLED_NOTE)).toHaveClass('cs-note');
        expect(
          within(panel).queryByRole('button', { name: 'Tahsil edildi' }),
        ).not.toBeInTheDocument();
        expect(
          within(panel).queryByRole('button', { name: 'Tahsilatı geri al' }),
        ).not.toBeInTheDocument();
        expect(history(panel)).toEqual(['İş iptal edildi · İŞ-006Derya Akın · 06.12.2026 10:05']);
      },
    );

    it.each(['owner', 'finance'] as const)(
      '%s rolünde tamamlanmış işin TAHSİL EDİLDİ satırında iken "İş durumu" TAMAMLANDI (yeşil) ve açıklama gösterilir; "Tahsilatı geri al" yoktur; Geçmiş\'te "İş tamamlandı · İŞ-003" görünür',
      async (role) => {
        const panel = await openPanel(LINE_003.id, role, () => json(200, DETAIL_003_JOB_COMPLETED));

        expect(terms(panel)).toMatchObject({
          Teklif: 'TKF-2026-033',
          'İş durumu': 'TAMAMLANDI',
          Durum: 'TAHSİL EDİLDİ',
        });
        expect(Object.keys(terms(panel)).slice(0, 5)).toEqual([
          'İş',
          'Müşteri',
          'Teklif',
          'İş durumu',
          'Dönem',
        ]);
        expect(within(panel).getByText('TAMAMLANDI')).toHaveAttribute(
          'class',
          'sk-badge sk-badge-success',
        );
        expect(within(panel).getByText(JOB_COMPLETED_NOTE)).toHaveClass('cs-note');
        expect(
          within(panel).queryByRole('button', { name: 'Tahsilatı geri al' }),
        ).not.toBeInTheDocument();
        expect(
          within(panel).queryByRole('button', { name: 'Tahsil edildi' }),
        ).not.toBeInTheDocument();
        expect(history(panel)).toEqual([
          'Tahsil edildi · ₺95.000,00Derya Akın · 02.12.2026 14:20',
          'İş tamamlandı · İŞ-003Derya Akın · 06.12.2026 10:02',
        ]);
      },
    );

    it('AKTİF işin satırında iken "İş durumu" satırı ve kapalı iş açıklaması gösterilmez', async () => {
      const panel = await openPanel(LINE_004.id, 'owner');

      expect(terms(panel)).not.toHaveProperty('İş durumu');
      expect(panel).not.toHaveTextContent(JOB_CANCELLED_NOTE);
      expect(panel).not.toHaveTextContent(JOB_COMPLETED_NOTE);
    });
  });

  // Spec 0036 Req 10 — teklifsiz işin satırı (AC-7; mockup 0036 #gelir-plani-dogrudan-is).
  describe('doğrudan sözleşme', () => {
    it('teklifsiz işin satırında iken "Teklif: Doğrudan sözleşme", "Konu" ve "Sözleşme tarihi" gösterilir; Geçmiş\'te "İş açıldı · doğrudan sözleşme" kullanıcı ve zamanla', async () => {
      const panel = await openPanel(DETAIL_009_DIRECT.id, 'finance');

      expect(within(panel).getByRole('heading', { level: 3 })).toHaveTextContent(
        'İŞ-009 · Ocak 2027',
      );
      expect(terms(panel)).toEqual({
        İş: 'İŞ-009 · İşi göster',
        Müşteri: 'Kartal Makine Ltd.',
        Teklif: DIRECT_CONTRACT_LABEL,
        Konu: 'Kompresör bakım sözleşmesi 2027',
        'Sözleşme tarihi': '01.12.2026',
        Dönem: 'Ocak 2027',
        Tutar: '₺90.000,00',
        Durum: 'BEKLİYOR',
      });
      expect(history(panel)).toEqual([
        'İş açıldı · doğrudan sözleşmeDerya Akın · 06.12.2026 10:42',
      ]);
      expect(within(panel).getByRole('button', { name: 'Tahsil edildi' })).toBeVisible();
    });

    it('teklifsiz işin satırında Satış rolünde iken "Tahsil edildi" yoktur (BR-8; öz-eleştiri G5)', async () => {
      const panel = await openPanel(DETAIL_009_DIRECT.id, 'sales');

      expect(terms(panel)).toHaveProperty('Teklif', DIRECT_CONTRACT_LABEL);
      expect(
        within(panel).queryByRole('button', { name: 'Tahsil edildi' }),
      ).not.toBeInTheDocument();
    });

    it('tekliften açılan işin satırında iken panel değişmez: teklif no gösterilir, "Konu" ve "Sözleşme tarihi" yoktur', async () => {
      const panel = await openPanel(LINE_004.id, 'finance');

      expect(terms(panel)).toHaveProperty('Teklif', 'TKF-2026-044');
      expect(terms(panel)).not.toHaveProperty('Konu');
      expect(terms(panel)).not.toHaveProperty('Sözleşme tarihi');
    });
  });

  // Spec 0037 Req 1 — "İş · İşi göster" (AC-1; mockup 0037 #satir-paneli-is-baglantisi).
  describe('İşi göster', () => {
    it.each(['owner', 'sales', 'finance', 'viewer'] as const)(
      '%s rolünde iken "İş" alanı "Müşteri"nin üstünde iş no ve "İşi göster" bağlantısını gösterir',
      async (role) => {
        const panel = await openPanel(LINE_006_CANCELLED.id, role, () =>
          json(200, DETAIL_006_CANCELLED),
        );

        expect(Object.keys(terms(panel)).slice(0, 2)).toEqual(['İş', 'Müşteri']);
        expect(terms(panel)).toHaveProperty('İş', 'İŞ-006 · İşi göster');
        expect(within(panel).getByRole('link', { name: 'İşi göster' })).toHaveAttribute(
          'href',
          revenueJobPath(JOB_006_ID),
        );
      },
    );

    it("tıklandığında iken iş paneli adresine gidilir; açan satır adreste değil history.state'tedir", async () => {
      const panel = await openPanel(LINE_006_CANCELLED.id, 'viewer', () =>
        json(200, DETAIL_006_CANCELLED),
      );

      await userEvent.setup().click(within(panel).getByRole('link', { name: 'İşi göster' }));

      expect(window.location.pathname).toBe(revenueJobPath(JOB_006_ID));
      expect(window.location.search).toBe('');
      expect(window.history.state).toEqual({ fromLineId: LINE_006_CANCELLED.id });
    });
  });
});
