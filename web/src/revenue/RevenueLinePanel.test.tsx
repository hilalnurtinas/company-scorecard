// Spec 0012 — gelir planı satırı paneli (Req 5, 6, 15; AC-2 "Bölünerek oluştu", AC-11 panel beş
// durumu, AC-12 düğme görünürlüğü; mockup 0012 #satir-*). Durum, gün sayısı ve olaylar sahte
// sunucudan gelir.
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
  DETAIL_004,
  LINE_001,
  LINE_001_REMAINDER,
  LINE_003,
  LINE_004,
  linePage,
  SUMMARY,
} from '../test/revenue';

type Role = 'owner' | 'sales' | 'finance' | 'viewer';

const PATH = '/is-ve-gelir-plani';
const DETAILS: Record<string, unknown> = {
  [LINE_001.id]: DETAIL_001,
  [LINE_004.id]: DETAIL_004,
  [LINE_003.id]: DETAIL_003,
  [LINE_001_REMAINDER.id]: DETAIL_001_REMAINDER,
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
});
