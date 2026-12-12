import { act, screen } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { session } from '../session/session';
import { json, mockFetch, ORGANIZATION, problem } from '../test/fetch';
import { FIFTEEN_MINUTES, freezeClock, NOW, renderAt, signIn } from '../test/render';
import { scorecardApi } from '../test/scorecard';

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
    expect(fetchSpy).not.toHaveBeenCalled();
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
});
