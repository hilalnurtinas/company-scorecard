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
  QUOTE_041_WON,
  quotePage,
  SELIM,
  SUMMARY_OPEN,
} from '../test/quotes';
import { freezeClock, renderAt, signIn } from '../test/render';
import { eventLabel, formatTimestamp } from './QuoteHistory';

type Role = 'owner' | 'sales' | 'finance' | 'viewer';

const LIST_PATH = '/teklif-hatti/teklifler';

const CREATED = { type: 'created', occurredAt: '2026-12-06T07:14:00Z', userName: GIZEM.name };
const SENT = {
  type: 'sent',
  fromStatus: 'draft',
  toStatus: 'sent',
  date: '2026-12-05',
  occurredAt: '2026-12-06T13:02:00Z',
  userName: GIZEM.name,
};
const LOST = {
  type: 'lost',
  fromStatus: 'sent',
  toStatus: 'lost',
  date: '2026-12-02',
  lossReason: 'price',
  occurredAt: '2026-12-02T11:30:00Z',
  userName: SELIM.name,
};
const ABANDONED = {
  type: 'abandoned',
  fromStatus: 'draft',
  toStatus: 'abandoned',
  date: '2026-12-02',
  occurredAt: '2026-12-02T21:30:00Z',
  userName: SELIM.name,
};

function historyApi(role: Role, quote: () => unknown, history: Handler, transition?: Handler) {
  const requests: string[] = [];
  const handler: Handler = (request) => {
    const path = new URL(request.url).pathname;
    requests.push(`${request.method} ${path}`);
    if (request.method === 'POST' && transition !== undefined) return transition(request);
    if (path === '/api/organizations/current/assignees') return json(200, [GIZEM, SELIM]);
    if (path === '/api/quotes/summary') return json(200, SUMMARY_OPEN);
    if (path === '/api/quotes') return json(200, quotePage([QUOTE_041, QUOTE_040]));
    if (path.endsWith('/history')) return history(request);
    const current = quote() as { id: string };
    return path === `/api/quotes/${current.id}` ? json(200, current) : problem(404, 'Bulunamadı');
  };
  return { handler: withOrganization(role, handler), requests };
}

function historyItems() {
  return within(screen.getByRole('list', { name: 'Geçmiş' }))
    .getAllByRole('listitem')
    .map((li) => [li.firstChild?.textContent, li.querySelector('small')?.textContent]);
}

describe('QuoteHistory', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('zaman damgası iken kurumun saat diliminde gün ve saat olarak biçimlenir', () => {
    expect(formatTimestamp('2026-12-06T13:02:00Z')).toBe('06.12.2026 16:02');
    // UTC'de önceki gün, İstanbul'da ertesi gün.
    expect(formatTimestamp('2026-12-01T22:30:00Z')).toBe('02.12.2026 01:30');
  });

  it('olaylar geldiğinde iken sunucunun sırasıyla (eskiden yeniye) olay, kim ve ne zaman gösterir', async () => {
    mockFetch(
      historyApi(
        'owner',
        () => QUOTE_041_SENT,
        () => json(200, [CREATED, SENT]),
      ).handler,
    );
    renderAt(`${LIST_PATH}/${QUOTE_041_SENT.id}`);

    expect(await screen.findByRole('heading', { level: 4, name: 'Geçmiş' })).toBeVisible();
    await screen.findByRole('list', { name: 'Geçmiş' });
    expect(historyItems()).toEqual([
      ['Oluşturuldu', 'Gizem Yalın · 06.12.2026 10:14'],
      ['Gönderildi · 05.12.2026', 'Gizem Yalın · 06.12.2026 16:02'],
    ]);
  });

  it('kapalı teklifte iken "Kaybedildi · Fiyat" gösterir; kapanış açıklaması Geçmiş\'te görünmez', async () => {
    mockFetch(
      historyApi(
        'owner',
        () => QUOTE_037_LOST,
        () => json(200, [CREATED, SENT, LOST]),
      ).handler,
    );
    renderAt(`${LIST_PATH}/${QUOTE_037_LOST.id}`);

    const list = await screen.findByRole('list', { name: 'Geçmiş' });
    expect(historyItems().map(([label]) => label)).toEqual([
      'Oluşturuldu',
      'Gönderildi · 05.12.2026',
      'Kaybedildi · Fiyat',
    ]);
    expect(historyItems()[2]?.[1]).toBe('Selim Boreas · 02.12.2026 14:30');
    expect(list).not.toHaveTextContent(QUOTE_037_LOST.closingNote);
  });

  it('müşteri kararında iken "Müşteri onayladı · R0"/"Müşteri reddetti · R0" ve aktör "Müşteri bağlantısı" görünür (spec 0030)', async () => {
    const decision = (type: string) => ({
      type,
      fromStatus: 'sent',
      toStatus: 'sent',
      revision: 'R0',
      occurredAt: '2026-12-13T11:20:00Z',
      userName: 'Müşteri bağlantısı',
    });
    mockFetch(
      historyApi(
        'viewer',
        () => QUOTE_041_SENT,
        () =>
          json(200, [CREATED, SENT, decision('customer_approved'), decision('customer_rejected')]),
      ).handler,
    );
    renderAt(`${LIST_PATH}/${QUOTE_041_SENT.id}`);

    await screen.findByRole('list', { name: 'Geçmiş' });
    expect(historyItems().slice(2)).toEqual([
      ['Müşteri onayladı · R0', 'Müşteri bağlantısı · 13.12.2026 14:20'],
      ['Müşteri reddetti · R0', 'Müşteri bağlantısı · 13.12.2026 14:20'],
    ]);
  });

  it('iş geçişinde iken "İş tamamlandı · İŞ-001" / "İş iptal edildi · İŞ-001" ve işlemi yapan görünür; gerekçe Geçmiş\'te yoktur (spec 0031 Req 11)', async () => {
    const jobEvent = (type: string) => ({
      type,
      jobNumber: 'İŞ-001',
      occurredAt: '2026-12-06T09:30:00Z',
      userName: SELIM.name,
    });
    mockFetch(
      historyApi(
        'viewer',
        () => QUOTE_041_WON,
        () => json(200, [CREATED, jobEvent('job_completed'), jobEvent('job_cancelled')]),
      ).handler,
    );
    renderAt(`${LIST_PATH}/${QUOTE_041_WON.id}`);

    await screen.findByRole('list', { name: 'Geçmiş' });
    expect(historyItems().slice(1)).toEqual([
      ['İş tamamlandı · İŞ-001', 'Selim Boreas · 06.12.2026 12:30'],
      ['İş iptal edildi · İŞ-001', 'Selim Boreas · 06.12.2026 12:30'],
    ]);
  });

  it('süresiz iş sonlandırıldığında iken "Sonlandırıldı · son ay Mart 2027" ve işlemi yapan görünür (spec 0034 Req 7, AC-7)', async () => {
    mockFetch(
      historyApi(
        'viewer',
        () => QUOTE_041_WON,
        () =>
          json(200, [
            CREATED,
            {
              type: 'job_ended',
              jobNumber: 'İŞ-006',
              endPeriod: '2027-03',
              occurredAt: '2026-12-14T09:30:00Z',
              userName: 'Derya Akın',
            },
          ]),
      ).handler,
    );
    renderAt(`${LIST_PATH}/${QUOTE_041_WON.id}`);

    await screen.findByRole('list', { name: 'Geçmiş' });
    expect(historyItems().slice(1)).toEqual([
      ['Sonlandırıldı · son ay Mart 2027', 'Derya Akın · 14.12.2026 12:30'],
    ]);
  });

  it('son ayı olmayan sonlandırma olayında iken yalnız "Sonlandırıldı" gösterilir', () => {
    expect(
      eventLabel({ type: 'job_ended', occurredAt: '2026-12-14T09:30:00Z', userName: 'Derya Akın' }),
    ).toBe('Sonlandırıldı');
  });

  it('iş numarası olmayan iş olayında iken yalnız "İş tamamlandı" / "İş iptal edildi" gösterilir', () => {
    const base = { occurredAt: '2026-12-06T09:30:00Z', userName: SELIM.name };
    expect(eventLabel({ ...base, type: 'job_completed' })).toBe('İş tamamlandı');
    expect(eventLabel({ ...base, type: 'job_cancelled' })).toBe('İş iptal edildi');
  });

  it('vazgeçilen teklifte iken "Vazgeçildi · gün" gösterir', async () => {
    const abandoned = { ...QUOTE_041, status: 'abandoned', closedDate: '2026-12-02', version: 5 };
    mockFetch(
      historyApi(
        'owner',
        () => abandoned,
        () => json(200, [CREATED, ABANDONED]),
      ).handler,
    );
    renderAt(`${LIST_PATH}/${QUOTE_041.id}`);

    await screen.findByRole('list', { name: 'Geçmiş' });
    expect(historyItems()[1]).toEqual([
      'Vazgeçildi · 02.12.2026',
      'Selim Boreas · 03.12.2026 00:30',
    ]);
  });

  it('TASLAK formunda iken Geçmiş formun altında görünür', async () => {
    mockFetch(
      historyApi(
        'sales',
        () => QUOTE_041,
        () => json(200, [CREATED]),
      ).handler,
    );
    renderAt(`${LIST_PATH}/${QUOTE_041.id}`);

    const form = await screen.findByRole('form', { name: QUOTE_041.subject });
    expect(await within(form).findByRole('list', { name: 'Geçmiş' })).toBeVisible();
    expect(historyItems()).toEqual([['Oluşturuldu', 'Gizem Yalın · 06.12.2026 10:14']]);
  });

  it.each([
    ['finance', QUOTE_041],
    ['viewer', QUOTE_041],
    ['finance', QUOTE_041_SENT],
    ['viewer', QUOTE_041_SENT],
  ] as const)('%s rolünde iken Geçmiş görünür (%#)', async (role, quote) => {
    mockFetch(
      historyApi(
        role,
        () => quote,
        () => json(200, [CREATED]),
      ).handler,
    );
    renderAt(`${LIST_PATH}/${quote.id}`);

    await screen.findByRole('list', { name: 'Geçmiş' });
    expect(historyItems()).toEqual([['Oluşturuldu', 'Gizem Yalın · 06.12.2026 10:14']]);
    expect(screen.getByText('Bu teklifi yalnız görüntüleyebilirsiniz.')).toBeVisible();
  });

  it('Geçmiş yüklenirken iken iskelet satırı gösterir', async () => {
    const pending = deferred();
    mockFetch(
      historyApi(
        'owner',
        () => QUOTE_041_SENT,
        () => pending.promise,
      ).handler,
    );
    renderAt(`${LIST_PATH}/${QUOTE_041_SENT.id}`);

    const busy = await screen.findByLabelText('Geçmiş yükleniyor');
    expect(busy).toHaveAttribute('aria-busy', 'true');
    expect(within(busy).getByTestId('history-skeleton')).toBeInTheDocument();

    pending.resolve(json(200, [CREATED]));
    await screen.findByRole('list', { name: 'Geçmiş' });
    expect(screen.queryByLabelText('Geçmiş yükleniyor')).not.toBeInTheDocument();
  });

  it('Geçmiş yüklenemediğinde iken "Geçmiş yüklenemedi." gösterir; "Yeniden dene" yeniden ister; panel etkilenmez', async () => {
    let calls = 0;
    const fake = historyApi(
      'owner',
      () => QUOTE_041_SENT,
      () => {
        calls += 1;
        return calls === 1 ? problem(500, 'Sunucu hatası') : json(200, [CREATED]);
      },
    );
    mockFetch(fake.handler);
    renderAt(`${LIST_PATH}/${QUOTE_041_SENT.id}`);

    const message = await screen.findByText('Geçmiş yüklenemedi.');
    expect(message.parentElement).not.toHaveTextContent('500');
    expect(screen.getByRole('button', { name: 'Kaybedildi' })).toBeEnabled();

    const user = userEvent.setup();
    await user.click(screen.getByRole('button', { name: 'Yeniden dene' }));
    await screen.findByRole('list', { name: 'Geçmiş' });
    expect(screen.queryByText('Geçmiş yüklenemedi.')).not.toBeInTheDocument();
    expect(calls).toBe(2);
  });

  it('geçişten sonra iken Geçmiş yeniden yüklenir ve yeni olayı gösterir', async () => {
    let current: unknown = QUOTE_041_SENT;
    let events: unknown[] = [CREATED, SENT];
    const lost = { ...QUOTE_037_LOST, id: QUOTE_041_SENT.id, subject: QUOTE_041_SENT.subject };
    const fake = historyApi(
      'owner',
      () => current,
      () => json(200, events),
      () => {
        current = lost;
        events = [CREATED, SENT, LOST];
        return json(200, lost);
      },
    );
    mockFetch(fake.handler);
    renderAt(`${LIST_PATH}/${QUOTE_041_SENT.id}`);
    await screen.findByRole('list', { name: 'Geçmiş' });
    const user = userEvent.setup();

    await user.click(screen.getByRole('button', { name: 'Kaybedildi' }));
    const dialog = await screen.findByRole('dialog', { name: 'Kaybedildi olarak kapat' });
    await user.click(within(dialog).getByRole('radio', { name: 'Fiyat' }));
    await user.click(within(dialog).getByRole('button', { name: 'Kaybedildi olarak kapat' }));

    await waitFor(() => {
      expect(historyItems().map(([label]) => label)).toEqual([
        'Oluşturuldu',
        'Gönderildi · 05.12.2026',
        'Kaybedildi · Fiyat',
      ]);
    });
    expect(
      fake.requests.filter((r) => r === `GET /api/quotes/${QUOTE_041_SENT.id}/history`).length,
    ).toBeGreaterThanOrEqual(2);
  });
});
