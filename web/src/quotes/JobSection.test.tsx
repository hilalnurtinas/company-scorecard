// Spec 0011 — kazanılmış teklifin paneli ve İş bölümü (AC-11, AC-13; mockup 0011 #teklif-kazanildi,
// #teklif-kazanildi-salt-okunur-rol).
import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { withOrganization } from '../test/customers';
import { deferred, json, mockFetch, problem, type Handler } from '../test/fetch';
import {
  CANCEL_REASON,
  END_PREVIEW_2026_12,
  END_PREVIEW_2027_03,
  GIZEM,
  JOB_001,
  JOB_001_ALL_COLLECTED,
  JOB_001_CANCELLED,
  JOB_001_COMPLETED,
  JOB_001_MANUAL,
  JOB_001_ONE_TIME,
  JOB_001_OPEN_ENDED,
  JOB_001_OPEN_ENDED_EXTENDED,
  JOB_001_RECURRING,
  JOB_001_PARTLY_COLLECTED,
  JOB_006_ENDED,
  JOB_006_OPEN_ENDED,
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
        ['Aralık 2026 2026-12', '₺416.666,83', 'BEKLİYOR'],
        ['Ocak 2027 2027-01', '₺416.666,83', 'BEKLİYOR'],
        ['Şubat 2027 2027-02', '₺416.666,84', 'BEKLİYOR'],
        ['Toplam', '₺1.250.000,50', ''],
      ]);
      for (const badge of within(table).getAllByText('BEKLİYOR')) {
        expect(badge).toHaveAttribute('class', 'sk-badge sk-badge-info');
      }

      // Teklif geçiş düğmesi yok: yalnız kapatma, PDF (spec 0027) ve sürüm düğmeleri. Supersedes
      // 0011 Req 13, 0012 Req 14 (spec 0031 Req 2): Sahip AKTİF işte ayrıca iş geçiş düğmelerini
      // görür; Satış görmez.
      await within(panel).findByRole('list', { name: 'Sürümler' });
      expect(
        within(panel)
          .getAllByRole('button')
          .map((button) => button.textContent),
      ).toEqual(
        role === 'owner'
          ? [
              '×',
              'PDF indir',
              'İşi tamamla',
              'İşi iptal et',
              'R0₺1.250.000,50 · gönderim 03.12.2026gönderildi',
            ]
          : ['×', 'PDF indir', 'R0₺1.250.000,50 · gönderim 03.12.2026gönderildi'],
      );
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
      ['Aralık 2026 2026-12', '₺1.250.000,50', 'BEKLİYOR'],
      ['Toplam', '₺1.250.000,50', ''],
    ]);
  });

  it('gelir planı satırında iken dönem ay adı ve yanında ikincil metinle sunucunun dönem kodu (2026-12) olarak okunur; başlık "Dönem" değişmez (spec 0035 CB-1, CB-2)', async () => {
    const { panel } = await openWon('viewer', () => json(200, JOB_001_ONE_TIME));

    const job = within(panel).getByRole('region', { name: 'İş' });
    const table = await within(job).findByRole('table', { name: 'Gelir planı' });
    expect(within(table).getAllByRole('columnheader')[0]).toHaveTextContent(/^Dönem$/);
    const [, firstRow] = within(table).getAllByRole('row');
    const [cell] = within(firstRow as HTMLElement).getAllByRole('cell');
    expect(cell).toHaveTextContent(/^Aralık 2026 2026-12$/);
    const code = (cell as HTMLElement).querySelector('.qt-sub');
    expect(code).toHaveTextContent(/^2026-12$/);
  });

  it('aylık tekrarlı işte iken dağıtım "Aylık tekrarlı · 12 ay × ₺45.000,00" (ay sayısı ve aylık bedel sunucudan), sözleşme tutarı ve 12 BEKLİYOR satır gösterilir (spec 0032 Req 11, AC-9; mockup #teklif-kazanildi-tekrarli)', async () => {
    const { panel } = await openWon('viewer', () => json(200, JOB_001_RECURRING));

    const job = within(panel).getByRole('region', { name: 'İş' });
    const table = await within(job).findByRole('table', { name: 'Gelir planı' });
    const dl = terms(job.querySelector('dl') as Element);
    expect(dl.Dağıtım).toBe('Aylık tekrarlı · 12 ay × ₺45.000,00');
    expect(dl['Sözleşme tutarı']).toBe('₺540.000,00');
    const lines = rows(table);
    expect(lines).toHaveLength(13);
    expect(lines[0]).toEqual(['Aralık 2026 2026-12', '₺45.000,00', 'BEKLİYOR']);
    expect(lines.at(-1)).toEqual(['Toplam', '₺540.000,00', '']);
  });

  it('süresiz aylık tekrarlı işte iken dağıtım "Aylık tekrarlı · süresiz × ₺45.000,00" (aylık bedel sunucudan), "Sözleşme tutarı (planlanan)" sunucunun tutarıyla ve altında "Süresiz; plan her ay bir ay uzar." gösterilir (spec 0033 Req 8, AC-8; mockup #teklif-kazanildi-suresiz)', async () => {
    const { panel } = await openWon('viewer', () => json(200, JOB_001_OPEN_ENDED));

    const job = within(panel).getByRole('region', { name: 'İş' });
    const table = await within(job).findByRole('table', { name: 'Gelir planı' });
    expect(terms(job.querySelector('dl') as Element)).toEqual({
      'Sözleşme tutarı (planlanan)': '₺540.000,00Süresiz; plan her ay bir ay uzar.',
      'Kazanma tarihi': '06.12.2026',
      Dağıtım: 'Aylık tekrarlı · süresiz × ₺45.000,00',
    });
    expect(within(job).getByText('Süresiz; plan her ay bir ay uzar.')).toHaveClass('qt-sub');
    expect(job).not.toHaveTextContent('plan artık uzamaz');
    const lines = rows(table);
    expect(lines).toHaveLength(13);
    expect(lines[0]).toEqual(['Aralık 2026 2026-12', '₺45.000,00', 'BEKLİYOR']);
    expect(lines[11]).toEqual(['Kasım 2027 2027-11', '₺45.000,00', 'BEKLİYOR']);
    expect(lines.at(-1)).toEqual(['Toplam', '₺540.000,00', '']);
  });

  it('süresiz iş planı uzamış iken satırlar ve planlanan sözleşme tutarı sunucudan gelir (14 satır, ₺630.000,00), önyüz saymaz ve toplamaz (spec 0033 AC-3, AC-8; mockup #teklif-kazanildi-suresiz-uzamis)', async () => {
    const { panel } = await openWon('viewer', () => json(200, JOB_001_OPEN_ENDED_EXTENDED));

    const job = within(panel).getByRole('region', { name: 'İş' });
    const table = await within(job).findByRole('table', { name: 'Gelir planı' });
    const dl = terms(job.querySelector('dl') as Element);
    expect(dl['Sözleşme tutarı (planlanan)']).toBe('₺630.000,00Süresiz; plan her ay bir ay uzar.');
    expect(dl.Dağıtım).toBe('Aylık tekrarlı · süresiz × ₺45.000,00');
    const lines = rows(table);
    expect(lines).toHaveLength(15);
    expect(lines[0]).toEqual(['Aralık 2026 2026-12', '₺45.000,00', 'TAHSİL EDİLDİ']);
    expect(lines[1]).toEqual(['Ocak 2027 2027-01', '₺45.000,00', 'TAHSİL EDİLDİ']);
    expect(lines[13]).toEqual(['Ocak 2028 2028-01', '₺45.000,00', 'BEKLİYOR']);
    expect(lines.at(-1)).toEqual(['Toplam', '₺630.000,00', '']);
  });

  it('süresiz iş İPTAL iken etiketler korunur ve "İş iptal edildi; plan artık uzamaz." notu gösterilir; bitişli İPTAL işte not yoktur (spec 0033 Req 6, 8; mockup #teklif-kazanildi-suresiz-iptal)', async () => {
    const cancelled = {
      ...JOB_001_OPEN_ENDED,
      status: 'cancelled',
      closedOn: '2027-01-15',
      closedBy: SELIM.name,
      cancelReason: 'Bakım sözleşmesi feshedildi.',
      lines: JOB_001_OPEN_ENDED.lines.map((line, index) => ({
        ...line,
        status: index === 0 ? 'collected' : 'cancelled',
      })),
    };
    const { panel } = await openWon('viewer', () => json(200, cancelled));

    const job = within(panel).getByRole('region', { name: 'İş' });
    await within(job).findByRole('table', { name: 'Gelir planı' });
    expect(within(job).getByText('İPTAL', { selector: '.qt-job-head span' })).toBeInTheDocument();
    const dl = terms(job.querySelector('dl') as Element);
    expect(dl['Sözleşme tutarı (planlanan)']).toBe('₺540.000,00Süresiz; plan her ay bir ay uzar.');
    expect(dl.Dağıtım).toBe('Aylık tekrarlı · süresiz × ₺45.000,00');
    expect(within(job).getByText('İş iptal edildi; plan artık uzamaz.')).toHaveClass('cs-note');
  });

  it.each([
    ['bitişli aylık tekrarlı', JOB_001_RECURRING],
    ['eşit taksitli İPTAL', JOB_001_CANCELLED],
  ] as const)(
    '%s işte iken sözleşme tutarı etiketi "Sözleşme tutarı" kalır, süresiz açıklaması ve iptal notu yoktur (spec 0033 Req 8)',
    async (_name, fixture) => {
      const { panel } = await openWon('viewer', () => json(200, fixture));

      const job = within(panel).getByRole('region', { name: 'İş' });
      await within(job).findByRole('table', { name: 'Gelir planı' });
      expect(Object.keys(terms(job.querySelector('dl') as Element))).toContain('Sözleşme tutarı');
      expect(job).not.toHaveTextContent('(planlanan)');
      expect(job).not.toHaveTextContent('Süresiz; plan her ay bir ay uzar.');
      expect(job).not.toHaveTextContent('plan artık uzamaz');
    },
  );

  it('elle işte iken dağıtım "Elle · 2 satır" ve satırlar dönem sırasıyla gösterilir (spec 0032 Req 11, AC-9; mockup #teklif-kazanildi-elle)', async () => {
    const { panel } = await openWon('viewer', () => json(200, JOB_001_MANUAL));

    const job = within(panel).getByRole('region', { name: 'İş' });
    const table = await within(job).findByRole('table', { name: 'Gelir planı' });
    expect(terms(job.querySelector('dl') as Element).Dağıtım).toBe('Elle · 2 satır');
    expect(rows(table)).toEqual([
      ['Aralık 2026 2026-12', '₺375.000,15', 'BEKLİYOR'],
      ['Mart 2027 2027-03', '₺875.000,35', 'BEKLİYOR'],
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
      ['Kasım 2026 2026-11', '₺250.000,00', 'TAHSİL EDİLDİ'],
      ['Kasım 2026 2026-11', '₺166.666,83', 'GECİKTİ · 9 g'],
      ['Aralık 2026 2026-12', '₺416.666,83', 'BEKLİYOR'],
      ['Ocak 2027 2027-01', '₺416.666,84', 'BEKLİYOR'],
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
    '%s rolünde TAHSİL EDİLDİ satırlı işte iken İş bölümünde tahsilat düğmesi ve "Tahsilatı geri al" yoktur, yalnız iş geçiş düğmeleri vardır (spec 0013 Req 1, AC-10; spec 0031 Req 2)',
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
      // Supersedes 0011 Req 13, 0012 Req 14 (spec 0031 Req 2): Sahip ve Finans için İş bölümünde
      // yalnız iş geçiş düğmeleri var; tahsilat düğmeleri yine yok.
      expect(
        within(job)
          .getAllByRole('button')
          .map((button) => button.textContent),
      ).toEqual(['İşi tamamla', 'İşi iptal et']);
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

// Spec 0031 — iş durum geçişleri İş bölümünde (Req 2, 3, 10, 11, UX "Başarı"; AC-1, AC-2, AC-3, AC-6,
// AC-8, AC-9, AC-11; mockup 0031 #is-*, #tamamla-*, #iptal-*).
describe('İş durum geçişleri', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  /**
   * Geçiş yapılabilen sahte API: iş başlangıçta `initial`; POST sunucunun yanıtı `after` olur, sonraki
   * GET'ler onu döndürür ve Geçmiş'e iş olayı eklenir.
   */
  function transitionApi(role: Role, initial: unknown, after: unknown, event: unknown) {
    let job = initial;
    let history: unknown[] = HISTORY;
    const posted: { path: string; body: unknown }[] = [];
    const fake = wonApi(role, () => json(200, job));
    const handler: Handler = async (request) => {
      const path = new URL(request.url).pathname;
      if (request.method === 'POST' && path.startsWith('/api/jobs/')) {
        posted.push({ path, body: await request.clone().json() });
        job = after;
        history = [...HISTORY, event];
        return json(200, after);
      }
      if (path === `/api/quotes/${QUOTE_041_WON.id}/history`) {
        fake.paths.push(`${request.method} ${path}`);
        return json(200, history);
      }
      return fake.handler(request);
    };
    return { handler, paths: fake.paths, posted };
  }

  async function open(api: { handler: Handler }) {
    mockFetch(api.handler);
    renderAt(QUOTE_PATH);
    const heading = await screen.findByRole('heading', { level: 3, name: QUOTE_041_WON.subject });
    const panel = heading.closest('section') as HTMLElement;
    const job = within(panel).getByRole('region', { name: 'İş' });
    await within(job).findByRole('table', { name: 'Gelir planı' });
    return { panel, heading, job };
  }

  const COMPLETED_EVENT = {
    type: 'job_completed',
    jobNumber: 'İŞ-001',
    occurredAt: '2026-12-06T09:30:00Z',
    userName: SELIM.name,
  };
  const CANCELLED_EVENT = { ...COMPLETED_EVENT, type: 'job_cancelled' };

  it.each(['owner', 'finance'] as const)(
    'tamamlama: %s rolünde tüm satırları tahsil edilmiş işte iken diyalogla tamamlanır; "İş tamamlandı." duyurulur, odak panel başlığında, rozet TAMAMLANDI, "Tamamlanma" görünür, düğmeler kalkar ve Geçmiş yenilenir (AC-1)',
    async (role) => {
      const api = transitionApi(role, JOB_001_ALL_COLLECTED, JOB_001_COMPLETED, COMPLETED_EVENT);
      const { panel, heading, job } = await open(api);
      const status = within(panel).getAllByRole('status')[0] as HTMLElement;
      expect(status).toHaveClass('cs-sr');
      expect(status).toHaveAttribute('aria-live', 'polite');
      expect(status).toBeEmptyDOMElement();
      const user = userEvent.setup();

      await user.click(within(job).getByRole('button', { name: 'İşi tamamla' }));
      const dialog = await screen.findByRole('dialog', { name: 'İşi tamamla' });
      await user.click(within(dialog).getByRole('button', { name: 'İşi tamamla' }));

      await waitFor(() => {
        expect(status).toHaveTextContent('İş tamamlandı.');
      });
      expect(status).toHaveClass('cs-alert', 'rv-ok');
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
      expect(heading).toHaveFocus();
      expect(within(job).getByText('TAMAMLANDI')).toHaveAttribute(
        'class',
        'sk-badge sk-badge-success',
      );
      expect(terms(job.querySelector('dl') as Element)).toEqual({
        'Sözleşme tutarı': '₺1.250.000,50',
        'Kazanma tarihi': '06.12.2026',
        Dağıtım: '3 eşit aylık taksit',
        Tamamlanma: '06.12.2026 · Selim Boreas',
      });
      expect(within(job).queryByRole('button')).not.toBeInTheDocument();
      expect(api.posted).toEqual([
        { path: `/api/jobs/${JOB_001.id}/complete`, body: { version: 3 } },
      ]);
      const history = within(panel).getByRole('list', { name: 'Geçmiş' });
      await waitFor(() => {
        expect(history).toHaveTextContent('İş tamamlandı · İŞ-001');
      });
      expect(
        api.paths.filter((p) => p === `GET /api/quotes/${QUOTE_041_WON.id}/history`),
      ).toHaveLength(2);
    },
  );

  it('iptal: Finans AKTİF işi gerekçeyle iptal eder; "İş iptal edildi." duyurulur, rozet İPTAL (nötr), "İptal" ve "Gerekçe" görünür, tahsil edilmemiş satırlar İPTAL (AC-3)', async () => {
    const api = transitionApi(
      'finance',
      JOB_001_PARTLY_COLLECTED,
      JOB_001_CANCELLED,
      CANCELLED_EVENT,
    );
    const { panel, heading, job } = await open(api);
    const user = userEvent.setup();

    await user.click(within(job).getByRole('button', { name: 'İşi iptal et' }));
    const dialog = await screen.findByRole('dialog', { name: 'İşi iptal et' });
    await user.type(within(dialog).getByLabelText('Gerekçe (zorunlu)'), CANCEL_REASON);
    await user.click(within(dialog).getByRole('button', { name: 'İşi iptal et' }));

    await waitFor(() => {
      expect(within(panel).getByText('İş iptal edildi.')).toHaveAttribute('role', 'status');
    });
    expect(heading).toHaveFocus();
    expect(within(job).getByText('İPTAL', { selector: '.qt-job-head span' })).toHaveAttribute(
      'class',
      'sk-badge',
    );
    expect(terms(job.querySelector('dl') as Element)).toMatchObject({
      İptal: '06.12.2026 · Selim Boreas',
      Gerekçe: CANCEL_REASON,
    });
    const table = within(job).getByRole('table', { name: 'Gelir planı' });
    expect(rows(table)).toEqual([
      ['Kasım 2026 2026-11', '₺416.666,83', 'TAHSİL EDİLDİ'],
      ['Aralık 2026 2026-12', '₺416.666,83', 'İPTAL'],
      ['Ocak 2027 2027-01', '₺416.666,84', 'İPTAL'],
      ['Toplam', '₺1.250.000,50', ''],
    ]);
    for (const badge of within(table).getAllByText('İPTAL')) {
      expect(badge).toHaveAttribute('class', 'sk-badge');
    }
    expect(within(job).queryByRole('button')).not.toBeInTheDocument();
    expect(api.posted).toEqual([
      { path: `/api/jobs/${JOB_001.id}/cancel`, body: { reason: CANCEL_REASON, version: 3 } },
    ]);
    await waitFor(() => {
      expect(within(panel).getByRole('list', { name: 'Geçmiş' })).toHaveTextContent(
        'İş iptal edildi · İŞ-001',
      );
    });
  });

  it('pasif düğme: tahsil bekleyen satırı olan işte iken "İşi tamamla" pasif ve "Tüm satırlar tahsil edilince tamamlanabilir · N satır tahsil bekliyor" açıklamasına bağlıdır; "İşi iptal et" etkindir (AC-2, mockup #is-aktif-bekleyen)', async () => {
    const { job } = await open(wonApi('finance', () => json(200, JOB_001_PARTLY_COLLECTED)));

    const complete = within(job).getByRole('button', { name: 'İşi tamamla' });
    expect(complete).toBeDisabled();
    expect(complete).toHaveAccessibleDescription(
      'Tüm satırlar tahsil edilince tamamlanabilir · 2 satır tahsil bekliyor',
    );
    expect(within(job).getByRole('button', { name: 'İşi iptal et' })).toBeEnabled();
    // Sıra mockup'taki gibi: ayrıntılar → düğmeler → açıklama → gelir planı.
    const order = [...job.querySelectorAll('dl, .cs-actions, .cs-hint, .qt-prev-wrap')].map(
      (element) => element.className,
    );
    expect(order).toEqual(['cs-dl', 'cs-actions', 'cs-hint', 'qt-prev-wrap']);
  });

  it.each(['sales', 'viewer'] as const)(
    'rol: %s rolünde AKTİF ve tamamlanabilir işte iken geçiş düğmeleri görünmez (Req 2, AC-8)',
    async (role) => {
      const { job } = await open(wonApi(role, () => json(200, JOB_001_ALL_COLLECTED)));

      expect(within(job).getByText('AKTİF')).toBeInTheDocument();
      expect(within(job).queryByRole('button')).not.toBeInTheDocument();
      expect(job).not.toHaveTextContent('tahsil edilince tamamlanabilir');
    },
  );

  it.each([
    ['owner', JOB_001_COMPLETED, 'TAMAMLANDI', { Tamamlanma: '06.12.2026 · Selim Boreas' }],
    ['viewer', JOB_001_COMPLETED, 'TAMAMLANDI', { Tamamlanma: '06.12.2026 · Selim Boreas' }],
    [
      'finance',
      JOB_001_CANCELLED,
      'İPTAL',
      { İptal: '06.12.2026 · Selim Boreas', Gerekçe: CANCEL_REASON },
    ],
    [
      'sales',
      JOB_001_CANCELLED,
      'İPTAL',
      { İptal: '06.12.2026 · Selim Boreas', Gerekçe: CANCEL_REASON },
    ],
  ] as const)(
    'kapalı iş: %s rolünde kapalı işte iken düğme yoktur; kapanış bilgisi (ve gerekçe) tüm rollere görünür (Req 10, AC-6)',
    async (role, closed, badge, closure) => {
      const { job } = await open(wonApi(role, () => json(200, closed)));

      expect(within(job).getByText(badge, { selector: '.qt-job-head span' })).toBeInTheDocument();
      expect(terms(job.querySelector('dl') as Element)).toEqual({
        'Sözleşme tutarı': '₺1.250.000,50',
        'Kazanma tarihi': '06.12.2026',
        Dağıtım: '3 eşit aylık taksit',
        ...closure,
      });
      expect(within(job).queryByRole('button')).not.toBeInTheDocument();
    },
  );

  it('diyalog açıkken iken Esc yalnız diyaloğu kapatır; panel açık kalır, odak açan düğmeye döner, hiçbir istek gönderilmez (Req 12, AC-9)', async () => {
    const api = transitionApi(
      'owner',
      JOB_001_PARTLY_COLLECTED,
      JOB_001_CANCELLED,
      CANCELLED_EVENT,
    );
    const { panel, job } = await open(api);
    const user = userEvent.setup();
    const trigger = within(job).getByRole('button', { name: 'İşi iptal et' });

    await user.click(trigger);
    await screen.findByRole('dialog', { name: 'İşi iptal et' });
    await user.keyboard('{Escape}');

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(panel).toBeInTheDocument();
    expect(trigger).toHaveFocus();
    expect(api.posted).toEqual([]);
    // Diyalog kapalıyken Esc paneli kapatır (önceki davranış).
    await user.keyboard('{Escape}');
    await waitFor(() => {
      expect(screen.queryByRole('region', { name: 'İş' })).not.toBeInTheDocument();
    });
  });

  it('çakışmada iken "İşi yeniden aç" işi sunucudan yeniden yükler ve güncel hali gösterir, odak panel başlığında (Req 13; review round 1 F-2)', async () => {
    let jobResponse: unknown = JOB_001_ALL_COLLECTED;
    const fake = wonApi('owner', () => json(200, jobResponse));
    const handler: Handler = (request) => {
      if (request.method === 'POST') {
        // Başka biri bu arada işi iptal etti.
        jobResponse = JOB_001_CANCELLED;
        return json(409, { title: 'Çakışma', status: 409, code: 'job.closed' });
      }
      return fake.handler(request);
    };
    const { heading, job } = await open({ handler });
    const user = userEvent.setup();

    await user.click(within(job).getByRole('button', { name: 'İşi tamamla' }));
    await user.click(
      within(await screen.findByRole('dialog', { name: 'İşi tamamla' })).getByRole('button', {
        name: 'İşi tamamla',
      }),
    );
    const conflict = await screen.findByRole('dialog', { name: 'İş değişti' });
    await user.click(within(conflict).getByRole('button', { name: 'İşi yeniden aç' }));

    expect(
      await within(job).findByText('İPTAL', { selector: '.qt-job-head span' }),
    ).toBeInTheDocument();
    expect(fake.paths.filter((p) => p === `GET /api/quotes/${QUOTE_041_WON.id}/job`)).toHaveLength(
      2,
    );
    expect(within(job).queryByRole('button')).not.toBeInTheDocument();
    // Düğmeler ve diyalog DOM'dan kalktı: odak <body>'ye düşmez, panel başlığındadır.
    expect(heading).toHaveFocus();
  });
});

// Spec 0034 — süresiz işin sonlandırılması İş bölümünde (Req 1, 8; AC-1, AC-9; mockup 0034
// #is-suresiz-aktif, #is-suresiz-salt-okunur-rol, #is-suresiz-sonlandirilmis).
describe('Süresiz işi sonlandırma', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  const ENDED_TERMS = {
    'Sözleşme tutarı': '₺270.000,00',
    'Kazanma tarihi': '10.10.2026',
    Dağıtım: 'Aylık tekrarlı · süresiz, sonlandırıldı (son ay Mart 2027) × ₺45.000,00',
    Sonlandırma: '14.12.2026 · Derya Akın',
  };

  async function open(handler: Handler) {
    mockFetch(handler);
    renderAt(QUOTE_PATH);
    const heading = await screen.findByRole('heading', { level: 3, name: QUOTE_041_WON.subject });
    const panel = heading.closest('section') as HTMLElement;
    const job = within(panel).getByRole('region', { name: 'İş' });
    await within(job).findByRole('table', { name: 'Gelir planı' });
    return { panel, heading, job };
  }

  it.each([
    ['owner', ['Sonlandır', 'İşi iptal et']],
    ['finance', ['Sonlandır', 'İşi iptal et']],
    ['sales', []],
    ['viewer', []],
  ] as const)(
    '%s rolünde sonlandırılmamış süresiz AKTİF işte iken düğmeler: %j (Req 1, AC-1; mockup #is-suresiz-aktif, #is-suresiz-salt-okunur-rol)',
    async (role, buttons) => {
      const { job } = await open(wonApi(role, () => json(200, JOB_006_OPEN_ENDED)).handler);

      expect(
        within(job)
          .queryAllByRole('button')
          .map((b) => b.textContent),
      ).toEqual(buttons);
      expect(terms(job.querySelector('dl') as Element)).toMatchObject({
        'Sözleşme tutarı (planlanan)': '₺630.000,00Süresiz; plan her ay bir ay uzar.',
        Dağıtım: 'Aylık tekrarlı · süresiz × ₺45.000,00',
      });
    },
  );

  it.each([
    ['owner', ['İşi tamamla', 'İşi iptal et']],
    ['finance', ['İşi tamamla', 'İşi iptal et']],
    ['sales', []],
    ['viewer', []],
  ] as const)(
    '%s rolünde sonlandırılmış süresiz işte iken "Sözleşme tutarı" (planlanan açıklaması yok), sonlandırılmış dağıtım ve "Sonlandırma" satırı görünür; "Sonlandır" yoktur (Req 8, AC-9; mockup #is-suresiz-sonlandirilmis)',
    async (role, buttons) => {
      const { job } = await open(wonApi(role, () => json(200, JOB_006_ENDED)).handler);

      expect(terms(job.querySelector('dl') as Element)).toEqual(ENDED_TERMS);
      // "Planlanan" açıklaması iş alanlarında (dl) yok; tablodaki `.qt-sub` dönem kodudur (spec 0035).
      expect(job.querySelector('dl .qt-sub')).toBeNull();
      expect(job).not.toHaveTextContent('plan her ay bir ay uzar');
      expect(within(job).getByText('AKTİF')).toHaveAttribute('class', 'sk-badge sk-badge-info');
      expect(
        within(job)
          .queryAllByRole('button')
          .map((b) => b.textContent),
      ).toEqual(buttons);
      const table = within(job).getByRole('table', { name: 'Gelir planı' });
      expect(table).toHaveTextContent('Toplam₺270.000,00');
      // Spec 0035 CB-3: sonlandırılmış işte de her satırda dönem kodu.
      expect(rows(table).map((row) => row[0])).toEqual([
        'Ekim 2026 2026-10',
        'Kasım 2026 2026-11',
        'Aralık 2026 2026-12',
        'Ocak 2027 2027-01',
        'Şubat 2027 2027-02',
        'Mart 2027 2027-03',
        'Toplam',
      ]);
    },
  );

  it('sonlandırılmış süresiz iş tamamlandığında iken "Sonlandırma" ve "Tamamlanma" birlikte görünür', async () => {
    const { job } = await open(
      wonApi('viewer', () =>
        json(200, {
          ...JOB_006_ENDED,
          status: 'completed',
          closedOn: '2027-04-02',
          closedBy: SELIM.name,
        }),
      ).handler,
    );

    expect(terms(job.querySelector('dl') as Element)).toEqual({
      ...ENDED_TERMS,
      Tamamlanma: '02.04.2027 · Selim Boreas',
    });
    // Spec 0035 CB-3: TAMAMLANDI işte de her satırda dönem kodu.
    const table = within(job).getByRole('table', { name: 'Gelir planı' });
    expect(rows(table).map((row) => row[0])).toEqual([
      'Ekim 2026 2026-10',
      'Kasım 2026 2026-11',
      'Aralık 2026 2026-12',
      'Ocak 2027 2027-01',
      'Şubat 2027 2027-02',
      'Mart 2027 2027-03',
      'Toplam',
    ]);
  });

  it('sonlandırma: Finans son ay Mart 2027 ile sonlandırır; "İş sonlandırıldı." duyurulur, odak panel başlığında, sonlandırılmış görünüm ve Geçmiş\'te "Sonlandırıldı · son ay Mart 2027" (Req 4, 7, 8)', async () => {
    let current: unknown = JOB_006_OPEN_ENDED;
    let history: unknown[] = HISTORY;
    const posted: { path: string; body: unknown }[] = [];
    const fake = wonApi('finance', () => json(200, current));
    const handler: Handler = async (request) => {
      const url = new URL(request.url);
      if (url.pathname === `/api/jobs/${JOB_006_OPEN_ENDED.id}/end-preview`) {
        const period = url.searchParams.get('endPeriod');
        return json(200, period === '2027-03' ? END_PREVIEW_2027_03 : END_PREVIEW_2026_12);
      }
      if (request.method === 'POST' && url.pathname === `/api/jobs/${JOB_006_OPEN_ENDED.id}/end`) {
        posted.push({ path: url.pathname, body: await request.clone().json() });
        current = JOB_006_ENDED;
        history = [
          ...HISTORY,
          {
            type: 'job_ended',
            jobNumber: 'İŞ-006',
            endPeriod: '2027-03',
            occurredAt: '2026-12-06T09:30:00Z',
            userName: 'Derya Akın',
          },
        ];
        return json(200, JOB_006_ENDED);
      }
      if (url.pathname === `/api/quotes/${QUOTE_041_WON.id}/history`) return json(200, history);
      return fake.handler(request);
    };
    const { panel, heading, job } = await open(handler);
    const user = userEvent.setup();

    await user.click(within(job).getByRole('button', { name: 'Sonlandır' }));
    const dialog = await screen.findByRole('dialog', { name: 'Süresiz işi sonlandır' });
    fireEvent.change(within(dialog).getByLabelText('Son ay'), { target: { value: '2027-03' } });
    await waitFor(() => {
      expect(dialog).toHaveTextContent("Mart 2027'den sonraki 8 satır (₺360.000,00)");
    });
    await user.click(within(dialog).getByRole('button', { name: 'Sonlandır' }));

    await waitFor(() => {
      expect(within(panel).getByText('İş sonlandırıldı.')).toHaveAttribute('role', 'status');
    });
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(heading).toHaveFocus();
    expect(terms(job.querySelector('dl') as Element)).toEqual(ENDED_TERMS);
    expect(
      within(job)
        .getAllByRole('button')
        .map((b) => b.textContent),
    ).toEqual(['İşi tamamla', 'İşi iptal et']);
    expect(posted).toEqual([
      {
        path: `/api/jobs/${JOB_006_OPEN_ENDED.id}/end`,
        body: { endPeriod: '2027-03', version: 7 },
      },
    ]);
    await waitFor(() => {
      expect(within(panel).getByRole('list', { name: 'Geçmiş' })).toHaveTextContent(
        'Sonlandırıldı · son ay Mart 2027',
      );
    });
  });
});
