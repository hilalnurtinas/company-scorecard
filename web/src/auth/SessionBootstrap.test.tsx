import { screen, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it } from 'vitest';
import { session } from '../session/session';
import { deferred, json, mockFetch, ORGANIZATION, problem } from '../test/fetch';
import { freezeClock, renderAt } from '../test/render';
import { scorecardApi } from '../test/scorecard';
import { OPENING_MESSAGE } from './SessionBootstrap';

const REFRESHED = { accessToken: 'jwt-yeni', expiresAt: '2026-12-06T06:15:00Z' };
const REFRESH_PATH = '/api/auth/refresh';

function pathOf(request: Request): string {
  return new URL(request.url).pathname;
}

describe('SessionBootstrap — açılışta sessiz yenileme (spec 0039 Req 4a, AC-2)', () => {
  beforeEach(freezeClock);

  it('oturum yokken korunan adres açıldığında iken yenileme sürerken yalnız "Oturum açılıyor…" görünür', async () => {
    const pending = deferred();
    const scorecard = scorecardApi();
    const fetchSpy = mockFetch((request) =>
      pathOf(request) === REFRESH_PATH ? pending.promise : scorecard(request),
    );
    renderAt('/');

    const status = screen.getByRole('status');
    expect(status).toHaveTextContent(OPENING_MESSAGE);
    expect(status).toHaveAttribute('aria-live', 'polite');
    expect(screen.queryByRole('heading', { name: 'Giriş yap' })).not.toBeInTheDocument();
    expect(screen.queryByRole('banner')).not.toBeInTheDocument();
    expect(screen.queryByRole('navigation', { name: 'Ana menü' })).not.toBeInTheDocument();
    await waitFor(() => {
      expect(fetchSpy).toHaveBeenCalledTimes(1);
    });
    expect(fetchSpy.mock.calls[0]?.[0].url).toMatch(/\/api\/auth\/refresh$/);
    expect(fetchSpy.mock.calls[0]?.[0].method).toBe('POST');

    pending.resolve(json(200, REFRESHED));

    expect(await screen.findByText(ORGANIZATION.organizationName)).toBeInTheDocument();
    expect(screen.queryByText(OPENING_MESSAGE)).not.toBeInTheDocument();
    expect(window.location.pathname).toBe('/');
    expect(fetchSpy.mock.calls[1]?.[0].headers.get('Authorization')).toBe('Bearer jwt-yeni');
  });

  it('girişli kullanıcı derin adresi yenilediğinde iken giriş ekranı görünmeden aynı adres açık kalır', async () => {
    const scorecard = scorecardApi();
    mockFetch((request) =>
      pathOf(request) === REFRESH_PATH ? json(200, REFRESHED) : scorecard(request),
    );
    renderAt('/?donem=2026-12#ozet');

    expect(screen.queryByRole('heading', { name: 'Giriş yap' })).not.toBeInTheDocument();
    expect(await screen.findByText(ORGANIZATION.organizationName)).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Giriş yap' })).not.toBeInTheDocument();
    expect(`${window.location.pathname}${window.location.search}${window.location.hash}`).toBe(
      '/?donem=2026-12#ozet',
    );
  });

  it('yenileme reddedildiğinde iken korunan istek atılmadan iletisiz giriş ekranı açılır', async () => {
    const fetchSpy = mockFetch(() =>
      json(401, { title: 'Geçersiz', status: 401, code: 'auth.refresh_invalid' }),
    );
    renderAt('/');

    expect(await screen.findByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument();
    expect(window.location.pathname).toBe('/login');
    expect(fetchSpy).toHaveBeenCalledTimes(1);
    expect(fetchSpy.mock.calls[0]?.[0].url).toMatch(/\/api\/auth\/refresh$/);
    expect(session.get()).toBeNull();
    // Oturumu hiç olmamış kişiye "sona erdi" denmez; olağan giriş ekranı (0026).
    expect(screen.queryByRole('status')).not.toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('sunucuya ulaşılamadığında iken giriş ekranı açılır ve yenileme döngüye girmez', async () => {
    const fetchSpy = mockFetch(() => problem(503, 'Hizmet yok'));
    renderAt('/');

    expect(await screen.findByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument();
    expect(fetchSpy).toHaveBeenCalledTimes(1);
  });

  it.each(['/login', '/davet', '/musteri-teklif', '/ozet-kapat'])(
    '%s açıldığında iken açılış yenilemesi yapılmaz',
    async (path) => {
      const fetchSpy = mockFetch(() => problem(404, 'yok'));
      renderAt(path);

      await new Promise((resolve) => setTimeout(resolve, 0));
      expect(screen.queryByText(OPENING_MESSAGE)).not.toBeInTheDocument();
      expect(fetchSpy.mock.calls.filter(([r]) => pathOf(r) === REFRESH_PATH)).toHaveLength(0);
    },
  );
});
