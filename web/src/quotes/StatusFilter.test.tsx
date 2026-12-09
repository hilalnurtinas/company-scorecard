import { act, fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { CINAR, withOrganization } from '../test/customers';
import { json, mockFetch, problem } from '../test/fetch';
import { QUOTE_037_LOST, QUOTE_040, QUOTE_041_SENT, quotePage, SUMMARY_OPEN } from '../test/quotes';
import { freezeClock, NOW, renderAt, signIn } from '../test/render';
import { SEARCH_DEBOUNCE_MS } from './QuotesPage';

const LIST_PATH = '/teklif-hatti/teklifler';
const ALL = [QUOTE_041_SENT, QUOTE_040, QUOTE_037_LOST];
const STATUSES: Record<string, string[]> = {
  open: ['sent'],
  draft: ['draft'],
  sent: ['sent'],
  lost: ['lost'],
  abandoned: ['abandoned'],
};

/** Sunucu gibi süzer: `status` parametresine göre; yalnız süzgeci doğrulamak için. */
function filterApi() {
  return withOrganization('owner', (request) => {
    const url = new URL(request.url);
    const path = url.pathname;
    if (path === '/api/quotes/summary') return json(200, SUMMARY_OPEN);
    if (path === `/api/customers/${CINAR.id}`) return json(200, CINAR);
    if (path === '/api/organizations/current/assignees') return json(200, []);
    if (path === '/api/quotes') {
      const status = url.searchParams.get('status');
      const items =
        status === null ? ALL : ALL.filter((q) => (STATUSES[status] ?? []).includes(q.status));
      return json(200, quotePage(items));
    }
    if (path.endsWith('/history')) return json(200, []);
    const quote = ALL.find((q) => path === `/api/quotes/${q.id}`);
    return quote !== undefined ? json(200, quote) : problem(404, 'Bulunamadı');
  });
}

function listRequests(spy: ReturnType<typeof mockFetch>) {
  return spy.mock.calls
    .map(([request]) => new URL(request.url))
    .filter((url) => url.pathname === '/api/quotes');
}

function filterGroup() {
  return screen.getByRole('group', { name: 'Durum süzgeci' });
}

function pressed() {
  return within(filterGroup())
    .getAllByRole('button')
    .filter((button) => button.getAttribute('aria-pressed') === 'true')
    .map((button) => button.textContent);
}

describe('StatusFilter', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('liste açıldığında iken altı seçeneği gösterir; varsayılan Tümü ve status gönderilmez', async () => {
    const spy = mockFetch(filterApi());
    renderAt(LIST_PATH);
    await screen.findByRole('table', { name: 'Teklifler' });

    expect(
      within(filterGroup())
        .getAllByRole('button')
        .map((button) => button.textContent),
    ).toEqual(['Tümü', 'Açık', 'TASLAK', 'GÖNDERİLDİ', 'KAZANILDI', 'KAYBEDİLDİ', 'VAZGEÇİLDİ']);
    expect(pressed()).toEqual(['Tümü']);
    expect(listRequests(spy).every((url) => !url.searchParams.has('status'))).toBe(true);
  });

  it.each([
    ['Açık', 'open'],
    ['TASLAK', 'draft'],
    ['GÖNDERİLDİ', 'sent'],
    ['KAZANILDI', 'won'],
    ['KAYBEDİLDİ', 'lost'],
    ['VAZGEÇİLDİ', 'abandoned'],
  ])(
    '"%s" seçildiğinde iken status=%s ister ve seçimi aria-pressed ile gösterir',
    async (label, status) => {
      const spy = mockFetch(filterApi());
      renderAt(LIST_PATH);
      await screen.findByRole('table', { name: 'Teklifler' });

      const user = userEvent.setup();
      await user.click(within(filterGroup()).getByRole('button', { name: label }));

      await waitFor(() => {
        expect(listRequests(spy).at(-1)?.searchParams.get('status')).toBe(status);
      });
      expect(listRequests(spy).at(-1)?.searchParams.get('page')).toBe('1');
      expect(pressed()).toEqual([label]);

      await user.click(within(filterGroup()).getByRole('button', { name: 'Tümü' }));
      await waitFor(() => {
        expect(listRequests(spy).at(-1)?.searchParams.has('status')).toBe(false);
      });
    },
  );

  it('yaş sütunu iken açık teklifte "N g", diğerlerinde "—" gösterir', async () => {
    mockFetch(filterApi());
    renderAt(LIST_PATH);
    const table = await screen.findByRole('table', { name: 'Teklifler' });

    const headers = within(table)
      .getAllByRole('columnheader')
      .map((th) => th.textContent);
    expect(headers.indexOf('Yaş')).toBe(headers.indexOf('Durum') + 1);
    const ages = within(table)
      .getAllByRole('row')
      .slice(1)
      .map((row) => within(row).getAllByRole('cell')[5]?.textContent);
    expect(ages).toEqual(['3 g', '—', '—']);
  });

  it('süzgeçte sonuç yokken iken "Bu durumda teklif yok" gösterir; "Süzgeci temizle" Tümü\'ye döner', async () => {
    const spy = mockFetch(filterApi());
    renderAt(LIST_PATH);
    await screen.findByRole('table', { name: 'Teklifler' });

    const user = userEvent.setup();
    await user.click(within(filterGroup()).getByRole('button', { name: 'VAZGEÇİLDİ' }));

    const heading = await screen.findByRole('heading', { name: 'Bu durumda teklif yok' });
    expect(heading.parentElement).toHaveTextContent(
      'Başka bir durum seçin ya da süzgeci temizleyin.',
    );
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
    expect(screen.queryByText('Henüz teklif yok')).not.toBeInTheDocument();
    // Süzgeç görünür kalır: başka durum seçilebilir.
    expect(filterGroup()).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Süzgeci temizle' }));
    expect(await screen.findByRole('table', { name: 'Teklifler' })).toBeInTheDocument();
    expect(pressed()).toEqual(['Tümü']);
    expect(listRequests(spy).at(-1)?.searchParams.has('status')).toBe(false);
  });

  it('arama ve müşteri süzgeciyle birlikte iken üçünü aynı istekte gönderir', async () => {
    const spy = mockFetch(filterApi());
    renderAt(`${LIST_PATH}/musteri/${CINAR.id}`);
    await screen.findByRole('table', { name: 'Teklifler' });

    const user = userEvent.setup();
    await user.click(within(filterGroup()).getByRole('button', { name: 'Açık' }));
    vi.useFakeTimers({ toFake: ['Date', 'setTimeout', 'clearTimeout'] });
    vi.setSystemTime(NOW);
    fireEvent.change(screen.getByRole('searchbox', { name: 'Teklif ara' }), {
      target: { value: 'şantiye' },
    });
    act(() => {
      vi.advanceTimersByTime(SEARCH_DEBOUNCE_MS);
    });
    vi.useRealTimers();
    freezeClock();

    await waitFor(() => {
      expect(listRequests(spy).at(-1)?.searchParams.get('search')).toBe('şantiye');
    });
    const last = listRequests(spy).at(-1);
    expect(last?.searchParams.get('status')).toBe('open');
    expect(last?.searchParams.get('customerId')).toBe(CINAR.id);
    expect(pressed()).toEqual(['Açık']);
  });

  it('panel açılıp kapandığında iken süzgeç korunur ve adrese yazılmaz', async () => {
    const spy = mockFetch(filterApi());
    renderAt(LIST_PATH);
    await screen.findByRole('table', { name: 'Teklifler' });

    const user = userEvent.setup();
    await user.click(within(filterGroup()).getByRole('button', { name: 'Açık' }));
    await waitFor(() => {
      expect(
        within(screen.getByRole('table', { name: 'Teklifler' }))
          .getAllByRole('row')
          .slice(1),
      ).toHaveLength(1);
    });
    expect(window.location.search).toBe('');

    await user.click(screen.getByText(QUOTE_041_SENT.number));
    const close = await screen.findByRole('button', { name: 'Paneli kapat' });
    expect(window.location.pathname).toBe(`${LIST_PATH}/${QUOTE_041_SENT.id}`);
    expect(pressed()).toEqual(['Açık']);

    await user.click(close);
    await waitFor(() => {
      expect(window.location.pathname).toBe(LIST_PATH);
    });
    expect(pressed()).toEqual(['Açık']);
    expect(listRequests(spy).at(-1)?.searchParams.get('status')).toBe('open');
    expect(
      within(screen.getByRole('table', { name: 'Teklifler' }))
        .getAllByRole('row')
        .slice(1),
    ).toHaveLength(1);
  });
});
