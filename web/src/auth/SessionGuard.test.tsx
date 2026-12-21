import { act, screen } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { api } from '../api/client';
import { session } from '../session/session';
import { json, mockFetch, ORGANIZATION, problem } from '../test/fetch';
import { FIFTEEN_MINUTES, freezeClock, NOW, renderAt, signIn } from '../test/render';
import { scorecardApi } from '../test/scorecard';
import { SESSION_EXPIRED_MESSAGE } from './LoginPage';
import { REFRESH_RETRY_MS } from './SessionGuard';

/** Koşul sağlanana dek (en çok 20 tur) gerçek makro görev sırasını boşaltır. */
async function settle(done: () => boolean): Promise<void> {
  for (let turn = 0; turn < 20 && !done(); turn += 1) {
    await act(async () => {
      await new Promise((resolve) => setImmediate(resolve));
    });
  }
}

describe('SessionGuard', () => {
  beforeEach(freezeClock);

  it('oturum yokken iken karne isteği atmadan giriş ekranına yönlendirir', async () => {
    const fetchSpy = mockFetch(() => json(200, ORGANIZATION));
    renderAt('/');

    expect(await screen.findByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument();
    expect(window.location.pathname).toBe('/login');
    // Plan 0039 A-1: açılışta yalnız bir sessiz yenileme; karne ve kurum isteği atılmaz.
    const paths = fetchSpy.mock.calls.map(([request]) => new URL(request.url).pathname);
    expect(paths).toEqual(['/api/auth/refresh']);
    expect(paths).not.toContain('/api/scorecard');
    expect(paths).not.toContain('/api/organizations/current');
  });

  it('sunucu 401 döndürdüğünde iken oturumu düşürür ve giriş ekranına yönlendirir', async () => {
    signIn();
    const fetchSpy = mockFetch(() => problem(401, 'Oturum yok'));
    renderAt('/');

    expect(await screen.findByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument();
    expect(window.location.pathname).toBe('/login');
    expect(session.get()).toBeNull();
    expect(fetchSpy.mock.calls[0]?.[0].headers.get('Authorization')).toBe('Bearer test-token');
    // Parola hatası ya da karne hatası gösterilmez.
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  // Spec 0024 Req 8: rol değişti ya da erişim kapandı — giriş ekranı nedenini bir kez söyler.
  it('sunucu 401 auth.session_expired döndürdüğünde iken giriş ekranında "Oturumunuz sona erdi" iletisi görünür', async () => {
    signIn();
    mockFetch(() =>
      json(401, {
        title: 'Oturumunuz sona erdi. Yeniden giriş yapın.',
        status: 401,
        code: 'auth.session_expired',
      }),
    );
    renderAt('/');

    expect(await screen.findByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument();
    expect(session.get()).toBeNull();
    expect(screen.getByRole('status')).toHaveTextContent(
      'Oturumunuz sona erdi. Yeniden giriş yapın.',
    );
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('oturumun süresi dolmuşken iken istek atmadan giriş ekranına yönlendirir', async () => {
    signIn(FIFTEEN_MINUTES);
    vi.setSystemTime(NOW.getTime() + FIFTEEN_MINUTES);
    const fetchSpy = mockFetch(() => json(200, ORGANIZATION));
    renderAt('/');

    expect(await screen.findByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument();
    expect(window.location.pathname).toBe('/login');
    expect(session.get()).toBeNull();
    expect(fetchSpy).not.toHaveBeenCalled();
  });

  it('karne açıkken oturum süresi dolduğunda iken giriş ekranına yönlendirir', async () => {
    vi.useFakeTimers({ toFake: ['Date', 'setTimeout', 'clearTimeout'] });
    vi.setSystemTime(NOW);
    signIn(FIFTEEN_MINUTES);
    mockFetch(scorecardApi());
    renderAt('/');

    // findBy* RTL'de sahte setTimeout'u bekler; yanıtı gerçek makro görevlerle akıt.
    await settle(() => screen.queryByText(ORGANIZATION.organizationName) !== null);
    expect(screen.getByText(ORGANIZATION.organizationName)).toBeInTheDocument();

    act(() => {
      vi.advanceTimersByTime(FIFTEEN_MINUTES - 1);
    });
    expect(window.location.pathname).toBe('/');
    expect(session.get()).not.toBeNull();

    act(() => {
      vi.advanceTimersByTime(1);
    });
    expect(window.location.pathname).toBe('/login');
    expect(session.get()).toBeNull();
    expect(screen.getByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument();
  });

  it('geçerli oturumla giriş adresine gelindiğinde iken karneye yönlendirir', async () => {
    signIn();
    mockFetch(scorecardApi());
    renderAt('/login');

    expect(await screen.findByText(ORGANIZATION.organizationName)).toBeInTheDocument();
    expect(window.location.pathname).toBe('/');
  });

  // Spec 0039 Req 4b, AC-3: süre dolmadan en geç 1 dk önce sessiz yenileme.
  describe('süre dolmadan yenileme (spec 0039)', () => {
    const MINUTE = 60_000;
    const REFRESHED = {
      accessToken: 'jwt-yeni',
      expiresAt: new Date(NOW.getTime() + 2 * FIFTEEN_MINUTES).toISOString(),
    };

    function refreshing(refresh: () => Response) {
      const scorecard = scorecardApi();
      return mockFetch((request) =>
        new URL(request.url).pathname === '/api/auth/refresh' ? refresh() : scorecard(request),
      );
    }

    it('dolumdan 1 dk önce iken sessizce yeniler; 16. dakikadaki istek yeni token ile başarılıdır', async () => {
      vi.useFakeTimers({ toFake: ['Date', 'setTimeout', 'clearTimeout'] });
      vi.setSystemTime(NOW);
      signIn(FIFTEEN_MINUTES);
      const fetchSpy = refreshing(() => json(200, REFRESHED));
      renderAt('/');
      await settle(() => screen.queryByText(ORGANIZATION.organizationName) !== null);

      act(() => {
        vi.advanceTimersByTime(FIFTEEN_MINUTES - MINUTE - 1);
      });
      expect(fetchSpy.mock.calls.some(([r]) => r.url.endsWith('/api/auth/refresh'))).toBe(false);

      act(() => {
        vi.advanceTimersByTime(1);
      });
      await settle(() => session.get()?.accessToken === 'jwt-yeni');
      expect(session.get()?.accessToken).toBe('jwt-yeni');

      act(() => {
        vi.advanceTimersByTime(2 * MINUTE);
      });
      expect(Date.now()).toBe(NOW.getTime() + FIFTEEN_MINUTES + MINUTE);
      expect(window.location.pathname).toBe('/');
      expect(screen.getByText(ORGANIZATION.organizationName)).toBeInTheDocument();

      const { response } = await api.GET('/api/scorecard');
      expect(response.status).toBe(200);
      expect(fetchSpy.mock.lastCall?.[0].headers.get('Authorization')).toBe('Bearer jwt-yeni');
    });

    it('yenileme reddedildiğinde iken giriş ekranı "Oturumunuz sona erdi" iletisini gösterir', async () => {
      vi.useFakeTimers({ toFake: ['Date', 'setTimeout', 'clearTimeout'] });
      vi.setSystemTime(NOW);
      signIn(FIFTEEN_MINUTES);
      refreshing(() => json(401, { title: 'Geçersiz', status: 401, code: 'auth.refresh_invalid' }));
      renderAt('/');
      await settle(() => screen.queryByText(ORGANIZATION.organizationName) !== null);

      act(() => {
        vi.advanceTimersByTime(FIFTEEN_MINUTES - MINUTE);
      });
      await settle(() => window.location.pathname === '/login');

      expect(window.location.pathname).toBe('/login');
      expect(session.get()).toBeNull();
      expect(screen.getByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument();
      expect(screen.getByRole('status')).toHaveTextContent(SESSION_EXPIRED_MESSAGE);
    });

    it('sunucuya ulaşılamadığında iken token dolana dek yeniden dener ve oturum korunur', async () => {
      vi.useFakeTimers({ toFake: ['Date', 'setTimeout', 'clearTimeout'] });
      vi.setSystemTime(NOW);
      signIn(FIFTEEN_MINUTES);
      let attempts = 0;
      refreshing(() => {
        attempts += 1;
        return attempts === 1 ? problem(503, 'Hizmet yok') : json(200, REFRESHED);
      });
      renderAt('/');
      await settle(() => screen.queryByText(ORGANIZATION.organizationName) !== null);

      act(() => {
        vi.advanceTimersByTime(FIFTEEN_MINUTES - MINUTE);
      });
      await settle(() => attempts === 1);
      await settle(() => false);
      expect(session.get()?.accessToken).toBe('test-token');

      act(() => {
        vi.advanceTimersByTime(REFRESH_RETRY_MS);
      });
      await settle(() => session.get()?.accessToken === 'jwt-yeni');
      expect(attempts).toBe(2);
      expect(window.location.pathname).toBe('/');
    });
  });
});
