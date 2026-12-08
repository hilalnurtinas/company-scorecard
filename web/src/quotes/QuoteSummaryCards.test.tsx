import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { CINAR, withOrganization } from '../test/customers';
import { deferred, json, mockFetch, problem, type Handler } from '../test/fetch';
import { QUOTE_040, QUOTE_041_SENT, quotePage, SUMMARY_NONE, SUMMARY_OPEN } from '../test/quotes';
import { freezeClock, renderAt, signIn } from '../test/render';

const LIST_PATH = '/teklif-hatti/teklifler';

/** Liste her zaman dolu; özet `summary` işleyicisinden. */
function summaryApi(summary: Handler) {
  return withOrganization('viewer', (request) => {
    const path = new URL(request.url).pathname;
    if (path === '/api/quotes/summary') return summary(request);
    if (path === '/api/quotes') return json(200, quotePage([QUOTE_041_SENT, QUOTE_040]));
    if (path === `/api/customers/${CINAR.id}`) return json(200, CINAR);
    return problem(404, 'Bulunamadı');
  });
}

function cards() {
  return [...document.querySelectorAll('.qt-kpis .sk-kpi')].map((card) => ({
    label: card.querySelector('.sk-kpi-eyebrow')?.textContent,
    value: card.querySelector('.sk-kpi-value')?.textContent,
    meta: card.querySelector('.sk-kpi-meta')?.textContent,
  }));
}

function summaryRequests(spy: ReturnType<typeof mockFetch>) {
  return spy.mock.calls
    .map(([request]) => new URL(request.url))
    .filter((url) => url.pathname === '/api/quotes/summary');
}

describe('QuoteSummaryCards', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('özet geldiğinde iken tam tutarı, sayıyı ve ortalama yaşı sekmelerin üstünde gösterir', async () => {
    mockFetch(summaryApi(() => json(200, SUMMARY_OPEN)));
    renderAt(LIST_PATH);

    expect(await screen.findByText('₺1.645.001')).toBeInTheDocument();
    expect(cards()).toEqual([
      { label: 'Açık teklif hattı', value: '₺1.645.001', meta: 'GÖNDERİLDİ ve REVİZYONDA' },
      { label: 'Açık teklif', value: '2', meta: 'teklif yanıt bekliyor' },
      { label: 'Ortalama yaş', value: '6 gün', meta: 'gönderimden bugüne' },
    ]);
    const region = document.querySelector('.qt-kpis') as HTMLElement;
    expect(region).toHaveAttribute('aria-live', 'polite');
    // Kartlar sekmelerden önce gelir (mockup #teklifler-ozet).
    const tabs = screen.getByRole('tablist');
    expect(region.compareDocumentPosition(tabs) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('büyük toplam geldiğinde iken hassasiyet kaybetmeden ve kısaltmadan gösterir', async () => {
    mockFetch(
      summaryApi(() =>
        json(200, {
          ...SUMMARY_OPEN,
          openTotal: '999999999999.99',
          openTotalWhole: '1000000000000',
        }),
      ),
    );
    renderAt(LIST_PATH);

    expect(await screen.findByText('₺1.000.000.000.000')).toHaveClass('sk-kpi-value');
  });

  it('açık teklif yokken iken "₺0", "0" ve "—" gösterir', async () => {
    mockFetch(summaryApi(() => json(200, SUMMARY_NONE)));
    renderAt(LIST_PATH);

    expect(await screen.findByText('₺0')).toBeInTheDocument();
    expect(cards()).toEqual([
      { label: 'Açık teklif hattı', value: '₺0', meta: 'Açık teklif yok' },
      { label: 'Açık teklif', value: '0', meta: 'teklif yanıt bekliyor' },
      { label: 'Ortalama yaş', value: '—', meta: 'Açık teklif yok' },
    ]);
  });

  it('özet yüklenirken iken üç iskelet kartı aria-busy ile gösterir', async () => {
    const pending = deferred();
    mockFetch(summaryApi(() => pending.promise));
    renderAt(LIST_PATH);

    const skeletons = await screen.findAllByTestId('summary-skeleton');
    expect(skeletons).toHaveLength(3);
    for (const skeleton of skeletons) expect(skeleton).toHaveAttribute('aria-busy', 'true');
    // Liste özetten bağımsız yüklenir.
    expect(await screen.findByRole('table', { name: 'Teklifler' })).toBeInTheDocument();

    pending.resolve(json(200, SUMMARY_OPEN));
    expect(await screen.findByText('₺1.645.001')).toBeInTheDocument();
    expect(screen.queryByTestId('summary-skeleton')).not.toBeInTheDocument();
  });

  it('özet hata verdiğinde iken kartlarda "—", "Özet yüklenemedi." gösterir; liste etkilenmez; "Yeniden dene" yeniden ister', async () => {
    let calls = 0;
    const spy = mockFetch(
      summaryApi(() => {
        calls += 1;
        return calls === 1 ? problem(500, 'Sunucu hatası') : json(200, SUMMARY_OPEN);
      }),
    );
    renderAt(LIST_PATH);

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Özet yüklenemedi.');
    expect(alert).not.toHaveTextContent('500');
    expect(cards()).toEqual([
      { label: 'Açık teklif hattı', value: '—', meta: '' },
      { label: 'Açık teklif', value: '—', meta: '' },
      { label: 'Ortalama yaş', value: '—', meta: '' },
    ]);
    const table = await screen.findByRole('table', { name: 'Teklifler' });
    expect(within(table).getAllByRole('row').slice(1)).toHaveLength(2);

    const user = userEvent.setup();
    await user.click(within(alert).getByRole('button', { name: 'Yeniden dene' }));
    expect(await screen.findByText('₺1.645.001')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(summaryRequests(spy)).toHaveLength(2);
  });

  it('müşteriye süzülmüşken iken özeti yalnız müşteri süzgeciyle ister; arama ve durum gönderilmez', async () => {
    const spy = mockFetch(summaryApi(() => json(200, SUMMARY_OPEN)));
    renderAt(`${LIST_PATH}/musteri/${CINAR.id}`);
    await screen.findByText('₺1.645.001');

    const user = userEvent.setup();
    await user.click(screen.getByRole('button', { name: 'GÖNDERİLDİ' }));
    await waitFor(() => {
      expect(screen.getByRole('button', { name: 'GÖNDERİLDİ' })).toHaveAttribute(
        'aria-pressed',
        'true',
      );
    });

    const requests = summaryRequests(spy);
    expect(requests).toHaveLength(1);
    expect(Object.fromEntries(requests[0]?.searchParams ?? [])).toEqual({ customerId: CINAR.id });
  });
});
