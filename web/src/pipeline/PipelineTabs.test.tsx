import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { customerPage, withOrganization } from '../test/customers';
import { json, mockFetch } from '../test/fetch';
import { quotePage } from '../test/quotes';
import { freezeClock, renderAt, signIn } from '../test/render';

const QUOTES = '/teklif-hatti/teklifler';
const CUSTOMERS = '/teklif-hatti/musteriler';

function pipelineApi() {
  return withOrganization('sales', (request) =>
    new URL(request.url).pathname === '/api/customers'
      ? json(200, customerPage([]))
      : json(200, quotePage([])),
  );
}

function tabs() {
  const list = screen.getByRole('tablist', { name: 'Teklif Hattı' });
  return within(list).getAllByRole('tab');
}

describe('PipelineTabs', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('Teklifler sekmesindeyken iken "Teklifler" seçili, "Müşteriler" seçili değil ve iki sekme kendi adresini taşır', async () => {
    mockFetch(pipelineApi());
    renderAt(QUOTES);

    await screen.findByText('Boreas Mühendislik A.Ş.');
    const [quotes, customers] = tabs();
    expect(tabs().map((tab) => tab.textContent)).toEqual(['Teklifler', 'Müşteriler']);
    expect(quotes).toHaveAttribute('aria-selected', 'true');
    expect(quotes).toHaveAttribute('href', QUOTES);
    expect(quotes).toHaveAttribute('tabindex', '0');
    expect(customers).toHaveAttribute('aria-selected', 'false');
    expect(customers).toHaveAttribute('href', CUSTOMERS);
    expect(customers).toHaveAttribute('tabindex', '-1');
  });

  it("Müşteriler sekmesi tıklandığında iken /teklif-hatti/musteriler açılır ve 0005'in müşteri listesi görünür", async () => {
    mockFetch(pipelineApi());
    renderAt(QUOTES);

    const user = userEvent.setup();
    await user.click(await screen.findByRole('tab', { name: 'Müşteriler' }));

    expect(window.location.pathname).toBe(CUSTOMERS);
    expect(
      await screen.findByRole('heading', { level: 2, name: 'Müşteriler' }),
    ).toBeInTheDocument();
    expect(await screen.findByRole('heading', { name: 'Henüz müşteri yok' })).toBeInTheDocument();
    const nav = screen.getByRole('navigation', { name: 'Ana menü' });
    expect(within(nav).getByRole('link', { name: 'Teklif Hattı' })).toHaveAttribute(
      'aria-current',
      'page',
    );
  });

  it('ok tuşlarıyla iken odak sekmeler arasında döner; Home ve End uçlara gider; Enter sekmeyi açar', async () => {
    mockFetch(pipelineApi());
    renderAt(QUOTES);
    await screen.findByText('Boreas Mühendislik A.Ş.');
    const [quotes, customers] = tabs() as [HTMLElement, HTMLElement];

    const user = userEvent.setup();
    quotes.focus();
    await user.keyboard('{ArrowRight}');
    expect(customers).toHaveFocus();
    await user.keyboard('{ArrowRight}');
    expect(quotes).toHaveFocus();
    await user.keyboard('{ArrowLeft}');
    expect(customers).toHaveFocus();
    await user.keyboard('{Home}');
    expect(quotes).toHaveFocus();
    await user.keyboard('{End}');
    expect(customers).toHaveFocus();
    // Odak taşımak sekmeyi açmaz; Enter açar.
    expect(window.location.pathname).toBe(QUOTES);
    await user.keyboard('{Enter}');
    expect(window.location.pathname).toBe(CUSTOMERS);
  });

  it('/teklif-hatti açıldığında iken geçmişe yazmadan Teklifler sekmesine geçer', async () => {
    mockFetch(pipelineApi());
    renderAt('/teklif-hatti');
    const historyLength = window.history.length;

    await waitFor(() => {
      expect(window.location.pathname).toBe(QUOTES);
    });
    expect(window.history.length).toBe(historyLength);
    expect(await screen.findByRole('tab', { name: 'Teklifler' })).toHaveAttribute(
      'aria-selected',
      'true',
    );
  });
});
