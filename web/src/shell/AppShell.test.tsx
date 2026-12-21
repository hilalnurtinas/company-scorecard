import { act, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { json, mockFetch, ORGANIZATION } from '../test/fetch';
import { freezeClock, renderAt, signIn } from '../test/render';
import { SUMMARY_EMPTY } from '../test/revenue';
import { SCORECARD_FILLED, scorecardApi } from '../test/scorecard';
import { YEAR_2026 } from '../test/targets';
import { LOGGED_OUT_MESSAGE } from '../auth/LoginPage';
import { navigate } from '../router';
import { session, SESSION_CHANNEL_NAME } from '../session/session';
import { initials } from './AppShell';

describe('AppShell', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('kurum bilgisi geldiğinde iken üst çubukta kurum adını, kullanıcıyı, rolü ve baş harfleri gösterir', async () => {
    mockFetch(scorecardApi());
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
    mockFetch(scorecardApi(SCORECARD_FILLED, { ...ORGANIZATION, role }));
    renderAt('/');

    const banner = screen.getByRole('banner');
    expect(await within(banner).findByText(ORGANIZATION.organizationName)).toBeInTheDocument();
    expect(banner).toHaveTextContent(`Selim Boreas (${label})`);
  });

  it('yan menüde iken Karne, Teklif Hattı, İş ve Gelir Planı, Giderler, Hedefler ve Ayarlar etkindir', async () => {
    mockFetch(scorecardApi());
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
    // Spec 0015 "Supersedes" 0004/0005 menü beklentisi: "Hedefler" artık "yakında" değildir (Req 1).
    expect(within(nav).getByRole('link', { name: 'Hedefler' })).toHaveAttribute(
      'href',
      '/hedefler',
    );
    // Büyüyen liste (docs/testing.md; plan 0019 R7): spec 0019 Req 1 — "Giderler" artık pasif değildir.
    expect(within(nav).getByRole('link', { name: 'Giderler' })).toHaveAttribute(
      'href',
      '/giderler',
    );
    // Spec 0038 "Supersedes" 0024 Req 1 (plan 0038 R8): "Ayarlar" artık pasif değildir; dört role açıktır.
    expect(await screen.findByText(ORGANIZATION.organizationName)).toBeInTheDocument();
    const settings = within(nav).getByRole('link', { name: 'Ayarlar' });
    expect(settings).not.toHaveAttribute('aria-disabled');
    expect(settings).toHaveAttribute('href', '/ayarlar/kullanicilar');
  });

  it.each([
    ['owner', '/ayarlar/kullanicilar'],
    ['sales', '/ayarlar/eposta-ozeti'],
    ['finance', '/ayarlar/eposta-ozeti'],
    ['viewer', '/ayarlar/eposta-ozeti'],
  ])(
    "%s rolünde Ayarlar tıklandığında iken %s açılır ve aria-current Ayarlar'a geçer (spec 0038 Req 10)",
    async (role, path) => {
      mockFetch((request) => {
        const url = new URL(request.url).pathname;
        if (url === '/api/users') return json(200, { users: [] });
        if (url === '/api/me/weekly-summary') {
          return json(200, { enabled: false, email: 'deniz.yilmaz@boreas.example' });
        }
        return scorecardApi(SCORECARD_FILLED, { ...ORGANIZATION, role })(request);
      });
      renderAt('/');

      const nav = screen.getByRole('navigation', { name: 'Ana menü' });
      expect(await screen.findByText(ORGANIZATION.organizationName)).toBeInTheDocument();
      const settings = within(nav).getByRole('link', { name: 'Ayarlar' });
      expect(settings).not.toHaveAttribute('aria-disabled');
      expect(settings).toHaveAttribute('href', path);
      expect(settings).not.toHaveAttribute('aria-current');

      await userEvent.setup().click(settings);

      expect(window.location.pathname).toBe(path);
      const navOnRoute = screen.getByRole('navigation', { name: 'Ana menü' });
      expect(within(navOnRoute).getByRole('link', { name: 'Ayarlar' })).toHaveAttribute(
        'aria-current',
        'page',
      );
      expect(
        await screen.findByRole('heading', {
          level: 2,
          name: role === 'owner' ? 'Kullanıcılar' : 'E-posta özeti',
        }),
      ).toBeInTheDocument();
    },
  );

  it("Teklif Hattı tıklandığında iken /teklif-hatti/teklifler açılır ve aria-current Teklif Hattı'na geçer", async () => {
    mockFetch((request) =>
      new URL(request.url).pathname === '/api/customers'
        ? json(200, { items: [], total: 0, page: 1, pageSize: 50 })
        : scorecardApi()(request),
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
      return scorecardApi()(request);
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

  it.each(['owner', 'finance', 'sales', 'viewer'])(
    "%s rolünde Hedefler tıklandığında iken /hedefler açılır ve aria-current Hedefler'e geçer",
    async (role) => {
      mockFetch((request) => {
        const path = new URL(request.url).pathname;
        if (path === '/api/targets') return json(200, YEAR_2026);
        return scorecardApi(SCORECARD_FILLED, { ...ORGANIZATION, role })(request);
      });
      renderAt('/');

      const nav = screen.getByRole('navigation', { name: 'Ana menü' });
      const targets = within(nav).getByRole('link', { name: 'Hedefler' });
      expect(targets).not.toHaveAttribute('aria-disabled');
      expect(targets).not.toHaveAttribute('aria-current');

      await userEvent.setup().click(targets);

      expect(window.location.pathname).toBe('/hedefler');
      const navOnRoute = screen.getByRole('navigation', { name: 'Ana menü' });
      expect(within(navOnRoute).getByRole('link', { name: 'Hedefler' })).toHaveAttribute(
        'aria-current',
        'page',
      );
      expect(within(navOnRoute).getByRole('link', { name: 'Karne' })).not.toHaveAttribute(
        'aria-current',
      );
      expect(
        await screen.findByRole('heading', { level: 2, name: 'Aylık hedefler' }),
      ).toBeInTheDocument();
    },
  );

  it.each([
    ['Selim Boreas', 'SB'],
    ['ışıl ilgün öz', 'IÖ'],
    ['  Ayşe  ', 'A'],
    ['iclal çakır', 'İÇ'],
  ])('ad "%s" iken baş harfler %s olur', (name, expected) => {
    expect(initials(name)).toBe(expected);
  });

  // Spec 0039 Req 7, AC-7: çıkış sunucuda zinciri iptal eder; ulaşılamasa da istemci çıkar.
  describe('çıkış', () => {
    function withLogout(logout: () => Response | Promise<Response>) {
      const scorecard = scorecardApi();
      return mockFetch((request) =>
        new URL(request.url).pathname === '/api/auth/logout' ? logout() : scorecard(request),
      );
    }

    it('Çıkış tıklandığında iken sunucuya çıkış gider, oturum düşer ve giriş "Çıkış yapıldı." gösterir', async () => {
      const fetchSpy = withLogout(() => new Response(null, { status: 204 }));
      renderAt('/');
      const banner = screen.getByRole('banner');
      expect(await within(banner).findByText(ORGANIZATION.organizationName)).toBeInTheDocument();

      await userEvent.setup().click(within(banner).getByRole('button', { name: 'Çıkış' }));

      expect(await screen.findByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument();
      expect(window.location.pathname).toBe('/login');
      expect(session.get()).toBeNull();
      const logout = fetchSpy.mock.calls
        .map(([request]) => request)
        .find((request) => new URL(request.url).pathname === '/api/auth/logout');
      expect(logout?.method).toBe('POST');
      expect(screen.getByRole('status')).toHaveTextContent(LOGGED_OUT_MESSAGE);
      expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    });

    it('sunucuya ulaşılamadığında iken de oturum düşer ve giriş "Çıkış yapıldı." gösterir', async () => {
      withLogout(() => Promise.reject(new TypeError('Failed to fetch')));
      renderAt('/');
      const banner = screen.getByRole('banner');
      expect(await within(banner).findByText(ORGANIZATION.organizationName)).toBeInTheDocument();

      await userEvent.setup().click(within(banner).getByRole('button', { name: 'Çıkış' }));

      expect(await screen.findByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument();
      expect(session.get()).toBeNull();
      expect(screen.getByRole('status')).toHaveTextContent(LOGGED_OUT_MESSAGE);
    });

    it('çıkıştan sonra geri tuşuna basıldığında iken korunan ekran açılmaz, yenileme denenmez', async () => {
      const fetchSpy = withLogout(() => new Response(null, { status: 204 }));
      renderAt('/');
      expect(await screen.findByText(ORGANIZATION.organizationName)).toBeInTheDocument();
      act(() => {
        navigate('/?donem=2026-12');
      });
      await userEvent
        .setup()
        .click(within(screen.getByRole('banner')).getByRole('button', { name: 'Çıkış' }));
      expect(await screen.findByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument();
      const callsAfterLogout = fetchSpy.mock.calls.length;

      act(() => {
        window.history.back();
      });
      await waitFor(() => {
        expect(window.location.search).toBe('');
      });

      expect(screen.getByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument();
      expect(window.location.pathname).toBe('/login');
      expect(screen.queryByRole('banner')).not.toBeInTheDocument();
      expect(screen.queryByText(ORGANIZATION.organizationName)).not.toBeInTheDocument();
      expect(fetchSpy).toHaveBeenCalledTimes(callsAfterLogout);
    });

    it('başka sekmede çıkış yapıldığında iken bu sekme de giriş ekranına düşer (G5)', async () => {
      withLogout(() => new Response(null, { status: 204 }));
      renderAt('/');
      expect(await screen.findByText(ORGANIZATION.organizationName)).toBeInTheDocument();

      const other = new BroadcastChannel(SESSION_CHANNEL_NAME);
      other.postMessage({ type: 'logout' });
      other.close();

      expect(await screen.findByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument();
      expect(session.get()).toBeNull();
      expect(screen.getByRole('status')).toHaveTextContent(LOGGED_OUT_MESSAGE);
    });
  });
});
