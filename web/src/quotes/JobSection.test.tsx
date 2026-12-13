// Spec 0011 — kazanılmış teklifin paneli ve İş bölümü (AC-11, AC-13; mockup 0011 #teklif-kazanildi,
// #teklif-kazanildi-salt-okunur-rol).
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { withOrganization } from '../test/customers';
import { deferred, json, mockFetch, problem, type Handler } from '../test/fetch';
import {
  GIZEM,
  JOB_001,
  JOB_001_ONE_TIME,
  QUOTE_041_WON,
  quotePage,
  SELIM,
  SUMMARY_OPEN,
} from '../test/quotes';
import { freezeClock, renderAt, signIn } from '../test/render';

type Role = 'owner' | 'sales' | 'finance' | 'viewer';

const QUOTE_PATH = `/teklif-hatti/teklifler/${QUOTE_041_WON.id}`;

const HISTORY = [
  {
    type: 'created',
    toStatus: 'draft',
    occurredAt: '2026-12-01T06:00:00Z',
    userName: GIZEM.name,
  },
  {
    type: 'sent',
    fromStatus: 'draft',
    toStatus: 'sent',
    date: '2026-12-03',
    occurredAt: '2026-12-03T07:00:00Z',
    userName: GIZEM.name,
  },
  {
    type: 'won',
    fromStatus: 'sent',
    toStatus: 'won',
    date: '2026-12-06',
    jobNumber: 'İŞ-001',
    template: 'equal_installments',
    installments: 3,
    occurredAt: '2026-12-06T08:20:00Z',
    userName: GIZEM.name,
  },
];

/** Kazanılmış 041 için sahte API; `job` iş yanıtı (varsayılan İŞ-001, 3 taksit). */
function wonApi(role: Role, job: Handler = () => json(200, JOB_001)) {
  const paths: string[] = [];
  const handler: Handler = (request) => {
    const path = new URL(request.url).pathname;
    paths.push(`${request.method} ${path}`);
    if (path === '/api/organizations/current/assignees') return json(200, [GIZEM, SELIM]);
    if (path === '/api/quotes/summary') return json(200, SUMMARY_OPEN);
    if (path === '/api/quotes') return json(200, quotePage([QUOTE_041_WON]));
    if (path === `/api/quotes/${QUOTE_041_WON.id}/history`) return json(200, HISTORY);
    if (path === `/api/quotes/${QUOTE_041_WON.id}/job`) return job(request);
    if (path === `/api/quotes/${QUOTE_041_WON.id}/revisions`) {
      return json(200, [
        {
          revision: 'R0',
          subject: QUOTE_041_WON.subject,
          amount: QUOTE_041_WON.amount,
          amountWhole: QUOTE_041_WON.amountWhole,
          sentDate: QUOTE_041_WON.sentDate,
          state: 'sent',
        },
      ]);
    }
    if (path === `/api/quotes/${QUOTE_041_WON.id}`) return json(200, QUOTE_041_WON);
    return problem(404, 'Bulunamadı');
  };
  return { handler: withOrganization(role, handler), paths };
}

async function openWon(role: Role, job?: Handler) {
  const fake = wonApi(role, job);
  mockFetch(fake.handler);
  renderAt(QUOTE_PATH);
  const heading = await screen.findByRole('heading', { level: 3, name: QUOTE_041_WON.subject });
  const panel = heading.closest('section') as HTMLElement;
  return { panel, paths: fake.paths };
}

/** Bir `dl`'nin terim → tanım eşlemesi. */
function terms(dl: Element) {
  const dts = [...dl.querySelectorAll(':scope > dt')].map((dt) => dt.textContent);
  const dds = [...dl.querySelectorAll(':scope > dd')].map((dd) => dd.textContent);
  return Object.fromEntries(dts.map((term, index) => [term, dds[index]]));
}

function rows(table: HTMLElement) {
  return within(table)
    .getAllByRole('row')
    .slice(1)
    .map((row) =>
      within(row)
        .getAllByRole('cell')
        .map((cell) => cell.textContent),
    );
}

describe('Kazanılmış teklif paneli ve İş bölümü', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it.each(['owner', 'sales'] as const)(
    '%s rolünde kazanılmış teklifte iken panel salt okunur, geçiş düğmesi yok; İş bölümü numara, AKTİF, sözleşme tutarı, kazanma tarihi, dağıtım ve BEKLİYOR satırlarını gösterir',
    async (role) => {
      const { panel } = await openWon(role);

      expect(panel).toHaveTextContent('TKF-2026-041 · R0 · KAZANILDI → İŞ-001');
      expect(within(panel).getByText('KAZANILDI → İŞ-001')).toHaveAttribute(
        'class',
        'sk-badge sk-badge-success',
      );
      expect(terms(panel.querySelector(':scope > dl') as Element)).toEqual({
        Müşteri: 'Dorukkaya İnşaat A.Ş.',
        'Geçerli tutar': '₺1.250.000,50 (R0)',
        'Son gönderim': '03.12.2026',
        'Kazanma tarihi': '06.12.2026',
        Sorumlu: 'Gizem Yalın',
      });
      expect(panel).not.toHaveTextContent('Bu teklifi yalnız görüntüleyebilirsiniz.');

      const job = within(panel).getByRole('region', { name: 'İş' });
      const table = await within(job).findByRole('table', { name: 'Gelir planı' });
      expect(within(job).getByText('İŞ-001').tagName).toBe('B');
      expect(within(job).getByText('AKTİF')).toHaveAttribute('class', 'sk-badge sk-badge-info');
      expect(terms(job.querySelector('dl') as Element)).toEqual({
        'Sözleşme tutarı': '₺1.250.000,50',
        'Kazanma tarihi': '06.12.2026',
        Dağıtım: '3 eşit aylık taksit',
      });
      expect(
        within(table)
          .getAllByRole('columnheader')
          .map((th) => [th.textContent, th.getAttribute('scope')]),
      ).toEqual([
        ['Dönem', 'col'],
        ['Tutar', 'col'],
        ['Durum', 'col'],
      ]);
      expect(rows(table)).toEqual([
        ['Aralık 2026', '₺416.666,83', 'BEKLİYOR'],
        ['Ocak 2027', '₺416.666,83', 'BEKLİYOR'],
        ['Şubat 2027', '₺416.666,84', 'BEKLİYOR'],
        ['Toplam', '₺1.250.000,50', ''],
      ]);
      for (const badge of within(table).getAllByText('BEKLİYOR')) {
        expect(badge).toHaveAttribute('class', 'sk-badge sk-badge-info');
      }

      // Geçiş düğmesi yok: yalnız kapatma, PDF (spec 0027) ve sürüm düğmeleri.
      await within(panel).findByRole('list', { name: 'Sürümler' });
      expect(
        within(panel)
          .getAllByRole('button')
          .map((button) => button.textContent),
      ).toEqual(['×', 'PDF indir', 'R0₺1.250.000,50 · gönderim 03.12.2026gönderildi']);
      // Sıra mockup'taki gibi: ayrıntılar → İş → Sürümler → Geçmiş.
      expect(
        within(panel)
          .getAllByRole('heading', { level: 4 })
          .map((heading) => heading.textContent),
      ).toEqual(['İş', 'Müşteri bağlantısı', 'Sürümler', 'Geçmiş']);
      const history = await within(panel).findByRole('list', { name: 'Geçmiş' });
      expect(history).toHaveTextContent('Kazanıldı · İŞ-001');
    },
  );

  it.each(['finance', 'viewer'] as const)(
    '%s rolünde kazanılmış teklifte iken "yalnız görüntüleyebilirsiniz" notu ve aynı İş bölümü gösterilir; düğme yok',
    async (role) => {
      const { panel } = await openWon(role);

      expect(panel).toHaveTextContent('Bu teklifi yalnız görüntüleyebilirsiniz.');
      const job = within(panel).getByRole('region', { name: 'İş' });
      const table = await within(job).findByRole('table', { name: 'Gelir planı' });
      expect(rows(table)).toHaveLength(4);
      expect(within(job).getByText('AKTİF')).toBeInTheDocument();
      for (const name of ['Kazanıldı', 'Revize et', 'Kaybedildi', 'Vazgeçildi']) {
        expect(screen.queryByRole('button', { name })).not.toBeInTheDocument();
      }
    },
  );

  it('tek seferlik işte iken dağıtım "Tek seferlik" ve tek satır gösterilir', async () => {
    const { panel } = await openWon('viewer', () => json(200, JOB_001_ONE_TIME));

    const job = within(panel).getByRole('region', { name: 'İş' });
    const table = await within(job).findByRole('table', { name: 'Gelir planı' });
    expect(terms(job.querySelector('dl') as Element).Dağıtım).toBe('Tek seferlik');
    expect(rows(table)).toEqual([
      ['Aralık 2026', '₺1.250.000,50', 'BEKLİYOR'],
      ['Toplam', '₺1.250.000,50', ''],
    ]);
  });

  it("sözleşme tutarı satır toplamından farklı iken Toplam sunucunun sözleşme tutarını gösterir, satırları toplamaz (yapay veri: Toplam'ın kaynağını sabitler, BR-8 senaryosu değil; yasak 7)", async () => {
    // Satırlar ₺1.250.000,50 eder; sunucu bilerek bir kuruş farklı tutar döndürür (B-20).
    const { panel } = await openWon('viewer', () =>
      json(200, { ...JOB_001, contractAmount: '1250000.51' }),
    );

    const job = within(panel).getByRole('region', { name: 'İş' });
    const table = await within(job).findByRole('table', { name: 'Gelir planı' });
    expect(rows(table).at(-1)).toEqual(['Toplam', '₺1.250.000,51', '']);
  });

  it('tahsilattan sonra iken satırlar üç durumu (TAHSİL EDİLDİ, GECİKTİ · N g, BEKLİYOR) ve bölünmüş satırları ayrı gösterir; tahsilat düğmesi yok (spec 0012 Req 14)', async () => {
    const { panel } = await openWon('owner', () =>
      json(200, {
        ...JOB_001,
        lines: [
          { id: 'line-1', period: '2026-11', amount: '250000.00', status: 'collected' },
          {
            id: 'line-4',
            period: '2026-11',
            amount: '166666.83',
            status: 'overdue',
            overdueDays: 9,
          },
          { id: 'line-2', period: '2026-12', amount: '416666.83', status: 'pending' },
          { id: 'line-3', period: '2027-01', amount: '416666.84', status: 'pending' },
        ],
      }),
    );

    const job = within(panel).getByRole('region', { name: 'İş' });
    const table = await within(job).findByRole('table', { name: 'Gelir planı' });
    expect(rows(table)).toEqual([
      ['Kasım 2026', '₺250.000,00', 'TAHSİL EDİLDİ'],
      ['Kasım 2026', '₺166.666,83', 'GECİKTİ · 9 g'],
      ['Aralık 2026', '₺416.666,83', 'BEKLİYOR'],
      ['Ocak 2027', '₺416.666,84', 'BEKLİYOR'],
      // Toplam satırı sunucunun sözleşme tutarıdır, bölünmeden sonra da aynı (BR-8).
      ['Toplam', '₺1.250.000,50', ''],
    ]);
    expect(within(table).getByText('TAHSİL EDİLDİ')).toHaveAttribute(
      'class',
      'sk-badge sk-badge-success',
    );
    expect(within(table).getByText('GECİKTİ · 9 g')).toHaveAttribute(
      'class',
      'sk-badge sk-badge-danger',
    );
    expect(within(panel).queryByRole('button', { name: 'Tahsil edildi' })).not.toBeInTheDocument();
  });

  it.each(['owner', 'finance'] as const)(
    '%s rolünde TAHSİL EDİLDİ satırlı işte iken İş bölümü salt okunurdur; "Tahsilatı geri al" düğmesi yoktur (spec 0013 Req 1, AC-10)',
    async (role) => {
      const { panel } = await openWon(role, () =>
        json(200, {
          ...JOB_001,
          lines: [
            { id: 'line-1', period: '2026-11', amount: '416666.83', status: 'collected' },
            { id: 'line-2', period: '2026-12', amount: '416666.83', status: 'pending' },
            { id: 'line-3', period: '2027-01', amount: '416666.84', status: 'pending' },
          ],
        }),
      );

      const job = within(panel).getByRole('region', { name: 'İş' });
      const table = await within(job).findByRole('table', { name: 'Gelir planı' });
      expect(within(table).getByText('TAHSİL EDİLDİ')).toBeInTheDocument();
      expect(
        within(panel).queryByRole('button', { name: 'Tahsilatı geri al' }),
      ).not.toBeInTheDocument();
      expect(within(job).queryByRole('button')).not.toBeInTheDocument();
    },
  );

  it('iş yüklenirken iken İş bölümünde iskelet gösterir; panelin geri kalanı görünür', async () => {
    const response = deferred();
    const { panel } = await openWon('owner', () => response.promise);

    const job = within(panel).getByRole('region', { name: 'İş' });
    expect(within(job).getByLabelText('İş yükleniyor')).toHaveAttribute('aria-busy', 'true');
    expect(within(job).getByTestId('job-skeleton')).toHaveClass('sk-skeleton');
    expect(panel).toHaveTextContent('Kazanma tarihi06.12.2026');

    response.resolve(json(200, JOB_001));

    expect(await within(job).findByRole('table', { name: 'Gelir planı' })).toBeInTheDocument();
    expect(within(job).queryByLabelText('İş yükleniyor')).not.toBeInTheDocument();
  });

  it('iş yüklenemediğinde iken "İş yüklenemedi." ve "İşi yeniden dene" gösterir; yeniden deneyince iş gelir', async () => {
    let calls = 0;
    const { panel, paths } = await openWon('owner', () => {
      calls += 1;
      return calls === 1 ? problem(500, 'Sunucu hatası') : json(200, JOB_001);
    });
    const job = within(panel).getByRole('region', { name: 'İş' });

    const message = await within(job).findByText('İş yüklenemedi.');
    expect(message.parentElement).not.toHaveTextContent('500');
    const user = userEvent.setup();

    await user.click(within(job).getByRole('button', { name: 'İşi yeniden dene' }));

    expect(await within(job).findByRole('table', { name: 'Gelir planı' })).toBeInTheDocument();
    await waitFor(() => {
      expect(paths.filter((p) => p === `GET /api/quotes/${QUOTE_041_WON.id}/job`)).toHaveLength(2);
    });
  });
});
