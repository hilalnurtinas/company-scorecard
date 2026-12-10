import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { json, mockFetch, ORGANIZATION } from '../test/fetch';
import { freezeClock, renderAt, signIn } from '../test/render';
import { SUMMARY_EMPTY } from '../test/revenue';
import { initials } from './AppShell';

describe('AppShell', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('kurum bilgisi geldiğinde iken üst çubukta kurum adını, kullanıcıyı, rolü ve baş harfleri gösterir', async () => {
    mockFetch(() => json(200, ORGANIZATION));
    renderAt('/');

    const banner = screen.getByRole('banner');
    expect(await within(banner).findByText(ORGANIZATION.organizationName)).toBeInTheDocument();
    expect(banner).toHaveTextContent('Selim Boreas (Sahip)');
    expect(within(banner).getByText('SB')).toBeInTheDocument();
    expect(banner).toHaveAttribute('aria-busy', 'false');
  });

  it.each([
    ['owner', 'Sahip'],
    ['sales', 'Satış'],
    ['finance', 'Finans'],
    ['viewer', 'Görüntüleyici'],
  ])('rol %s iken "%s" etiketini gösterir', async (role, label) => {
    mockFetch(() => json(200, { ...ORGANIZATION, role }));
    renderAt('/');

    const banner = screen.getByRole('banner');
    expect(await within(banner).findByText(ORGANIZATION.organizationName)).toBeInTheDocument();
    expect(banner).toHaveTextContent(`Selim Boreas (${label})`);
  });

  it('yan menüde iken Karne, Teklif Hattı ve İş ve Gelir Planı etkin, diğer öğeler pasif ve bağlantısızdır', async () => {
    mockFetch(() => json(200, ORGANIZATION));
    renderAt('/');

    const nav = screen.getByRole('navigation', { name: 'Ana menü' });
    expect(within(nav).getByRole('link', { name: 'Karne' })).toHaveAttribute(
      'aria-current',
      'page',
    );
    // Spec 0012 "Supersedes": "İş ve Gelir Planı" artık "yakında" değildir (Req 1).
    expect(within(nav).getByRole('link', { name: 'İş ve Gelir Planı' })).toHaveAttribute(
      'href',
      '/is-ve-gelir-plani',
    );
    for (const item of ['Giderler', 'Hedefler', 'Ayarlar']) {
      const element = within(nav).getByText(item);
      expect(element).toHaveAttribute('aria-disabled', 'true');
      expect(element).not.toHaveAttribute('href');
    }
    expect(await screen.findByText(ORGANIZATION.organizationName)).toBeInTheDocument();
  });

  it("Teklif Hattı tıklandığında iken /teklif-hatti/teklifler açılır ve aria-current Teklif Hattı'na geçer", async () => {
    mockFetch((request) =>
      new URL(request.url).pathname === '/api/customers'
        ? json(200, { items: [], total: 0, page: 1, pageSize: 50 })
        : json(200, ORGANIZATION),
    );
    renderAt('/');

    const nav = screen.getByRole('navigation', { name: 'Ana menü' });
    const pipeline = within(nav).getByRole('link', { name: 'Teklif Hattı' });
    expect(pipeline).toHaveAttribute('href', '/teklif-hatti/teklifler');
    expect(pipeline).not.toHaveAttribute('aria-current');

    await userEvent.setup().click(pipeline);

    expect(window.location.pathname).toBe('/teklif-hatti/teklifler');
    const navOnRoute = screen.getByRole('navigation', { name: 'Ana menü' });
    expect(within(navOnRoute).getByRole('link', { name: 'Teklif Hattı' })).toHaveAttribute(
      'aria-current',
      'page',
    );
    expect(within(navOnRoute).getByRole('link', { name: 'Karne' })).not.toHaveAttribute(
      'aria-current',
    );
    expect(await screen.findByText(ORGANIZATION.organizationName)).toBeInTheDocument();
  });

  it("İş ve Gelir Planı tıklandığında iken /is-ve-gelir-plani açılır ve aria-current İş ve Gelir Planı'na geçer", async () => {
    mockFetch((request) => {
      const path = new URL(request.url).pathname;
      if (path === '/api/revenue-lines') {
        return json(200, { items: [], total: 0, organizationTotal: 0, page: 1, pageSize: 50 });
      }
      if (path === '/api/revenue-lines/summary') return json(200, SUMMARY_EMPTY);
      return json(200, ORGANIZATION);
    });
    renderAt('/');

    const nav = screen.getByRole('navigation', { name: 'Ana menü' });
    const revenue = within(nav).getByRole('link', { name: 'İş ve Gelir Planı' });
    expect(revenue).not.toHaveAttribute('aria-current');

    await userEvent.setup().click(revenue);

    expect(window.location.pathname).toBe('/is-ve-gelir-plani');
    const navOnRoute = screen.getByRole('navigation', { name: 'Ana menü' });
    expect(within(navOnRoute).getByRole('link', { name: 'İş ve Gelir Planı' })).toHaveAttribute(
      'aria-current',
      'page',
    );
    expect(within(navOnRoute).getByRole('link', { name: 'Karne' })).not.toHaveAttribute(
      'aria-current',
    );
    expect(
      await screen.findByRole('heading', { level: 2, name: 'Gelir planı' }),
    ).toBeInTheDocument();
  });

  it.each([
    ['Selim Boreas', 'SB'],
    ['ışıl ilgün öz', 'IÖ'],
    ['  Ayşe  ', 'A'],
    ['iclal çakır', 'İÇ'],
  ])('ad "%s" iken baş harfler %s olur', (name, expected) => {
    expect(initials(name)).toBe(expected);
  });
});
