import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { json, mockFetch, ORGANIZATION } from '../test/fetch';
import { freezeClock, renderAt, signIn } from '../test/render';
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

  it('yan menüde iken yalnız Karne ve Teklif Hattı etkin, diğer öğeler pasif ve bağlantısızdır', async () => {
    mockFetch(() => json(200, ORGANIZATION));
    renderAt('/');

    const nav = screen.getByRole('navigation', { name: 'Ana menü' });
    expect(within(nav).getByRole('link', { name: 'Karne' })).toHaveAttribute(
      'aria-current',
      'page',
    );
    for (const item of ['İş ve Gelir Planı', 'Giderler', 'Hedefler', 'Ayarlar']) {
      const element = within(nav).getByText(item);
      expect(element).toHaveAttribute('aria-disabled', 'true');
      expect(element).not.toHaveAttribute('href');
    }
    expect(await screen.findByText(ORGANIZATION.organizationName)).toBeInTheDocument();
  });

  it("Teklif Hattı tıklandığında iken /teklif-hatti/musteriler açılır ve aria-current Teklif Hattı'na geçer", async () => {
    mockFetch((request) =>
      new URL(request.url).pathname === '/api/customers'
        ? json(200, { items: [], total: 0, page: 1, pageSize: 50 })
        : json(200, ORGANIZATION),
    );
    renderAt('/');

    const nav = screen.getByRole('navigation', { name: 'Ana menü' });
    const pipeline = within(nav).getByRole('link', { name: 'Teklif Hattı' });
    expect(pipeline).toHaveAttribute('href', '/teklif-hatti/musteriler');
    expect(pipeline).not.toHaveAttribute('aria-current');

    await userEvent.setup().click(pipeline);

    expect(window.location.pathname).toBe('/teklif-hatti/musteriler');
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

  it.each([
    ['Selim Boreas', 'SB'],
    ['ışıl ilgün öz', 'IÖ'],
    ['  Ayşe  ', 'A'],
    ['iclal çakır', 'İÇ'],
  ])('ad "%s" iken baş harfler %s olur', (name, expected) => {
    expect(initials(name)).toBe(expected);
  });
});
