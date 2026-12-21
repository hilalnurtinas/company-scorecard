import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { session } from '../session/session';
import { deferred, json, mockFetch, ORGANIZATION, problem } from '../test/fetch';
import { freezeClock, NOW, renderAt } from '../test/render';
import { SCORECARD_FILLED } from '../test/scorecard';
import { rememberReturnPath } from '../router';
import {
  INVALID_CREDENTIALS_MESSAGE,
  LOGGED_OUT_MESSAGE,
  SESSION_EXPIRED_MESSAGE,
  UNAVAILABLE_MESSAGE,
} from './LoginPage';

const LOGIN_OK = { accessToken: 'jwt-abc', expiresAt: '2026-12-06T06:15:00Z' };

async function submit(email = 'selim@boreas.example', password = 'dogru-parola') {
  const user = userEvent.setup();
  await user.type(screen.getByLabelText('E-posta'), email);
  await user.type(screen.getByLabelText('Parola'), password);
  await user.click(screen.getByRole('button', { name: 'Giriş yap' }));
}

describe('LoginPage', () => {
  beforeEach(freezeClock);

  it('form durumunda iken etiketli alanları ve etkin düğmeyi gösterir', () => {
    mockFetch(() => problem(500, 'beklenmeyen istek'));
    renderAt('/login');

    expect(screen.getByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument();
    expect(screen.getByLabelText('E-posta')).toHaveAttribute('type', 'email');
    expect(screen.getByLabelText('Parola')).toHaveAttribute('type', 'password');
    expect(screen.getByRole('button', { name: 'Giriş yap' })).toBeEnabled();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /google|microsoft/i })).not.toBeInTheDocument();
  });

  it.each([401, 400])(
    'sunucu %i döndürdüğünde iken tek hata mesajını gösterir ve oturum açmaz',
    async (status) => {
      mockFetch(() => problem(status, 'Giriş başarısız'));
      renderAt('/login');

      await submit();

      expect(await screen.findByRole('alert')).toHaveTextContent(INVALID_CREDENTIALS_MESSAGE);
      expect(screen.getByLabelText('Parola')).toHaveValue('');
      expect(screen.getByLabelText('E-posta')).toHaveValue('selim@boreas.example');
      expect(screen.getByRole('button', { name: 'Giriş yap' })).toBeEnabled();
      expect(session.get()).toBeNull();
      expect(window.location.pathname).toBe('/login');
    },
  );

  it('sunucu 5xx döndürdüğünde iken parola hatası değil sunucu hatası mesajını gösterir', async () => {
    mockFetch(() => problem(503, 'Hizmet yok'));
    renderAt('/login');

    await submit();

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent(UNAVAILABLE_MESSAGE);
    expect(alert).not.toHaveTextContent(INVALID_CREDENTIALS_MESSAGE);
    expect(screen.getByLabelText('Parola')).toHaveValue('dogru-parola');
    expect(session.get()).toBeNull();
  });

  it('sunucuya ulaşılamadığında iken sunucu hatası mesajını gösterir', async () => {
    mockFetch(() => Promise.reject(new TypeError('Failed to fetch')));
    renderAt('/login');

    await submit();

    expect(await screen.findByRole('alert')).toHaveTextContent(UNAVAILABLE_MESSAGE);
    expect(session.get()).toBeNull();
    expect(window.location.pathname).toBe('/login');
  });

  it('istek sürerken iken alanlar ve düğme pasif, düğme "Giriş yapılıyor…" der', async () => {
    const pending = deferred();
    mockFetch(() => pending.promise);
    renderAt('/login');

    await submit();

    const button = screen.getByRole('button', { name: 'Giriş yapılıyor…' });
    expect(button).toBeDisabled();
    expect(screen.getByLabelText('E-posta')).toBeDisabled();
    expect(screen.getByLabelText('Parola')).toBeDisabled();
    expect(screen.getByRole('form', { name: 'Giriş yap' })).toHaveAttribute('aria-busy', 'true');
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();

    pending.resolve(problem(401, 'Giriş başarısız'));
    expect(await screen.findByRole('alert')).toHaveTextContent(INVALID_CREDENTIALS_MESSAGE);
  });

  it('giriş başarılı olduğunda iken oturumu açar ve karneye kurum adıyla yönlenir', async () => {
    const fetchSpy = mockFetch((request) => {
      const path = new URL(request.url).pathname;
      if (path === '/api/auth/login') return json(200, LOGIN_OK);
      if (path === '/api/organizations/current') return json(200, ORGANIZATION);
      if (path === '/api/scorecard') return json(200, SCORECARD_FILLED);
      return problem(404, 'yok');
    });
    renderAt('/login');

    await submit();

    expect(await screen.findByText(ORGANIZATION.organizationName)).toBeInTheDocument();
    expect(window.location.pathname).toBe('/');
    expect(session.get()).toEqual({
      accessToken: 'jwt-abc',
      expiresAt: Date.parse(LOGIN_OK.expiresAt),
    });
    expect(Date.now()).toBe(NOW.getTime());

    const loginRequest = fetchSpy.mock.calls[0]?.[0];
    expect(loginRequest?.method).toBe('POST');
    expect(loginRequest?.headers.get('Authorization')).toBeNull();
    expect(await loginRequest?.json()).toEqual({
      email: 'selim@boreas.example',
      password: 'dogru-parola',
    });
    // Karne iki istek atar: kurum bilgisi (üst çubuk) ve karne (spec 0016); ikisi de oturumla.
    await waitFor(() => {
      expect(fetchSpy).toHaveBeenCalledTimes(3);
    });
    expect(fetchSpy.mock.calls[1]?.[0].headers.get('Authorization')).toBe('Bearer jwt-abc');
    expect(fetchSpy.mock.calls[2]?.[0].headers.get('Authorization')).toBe('Bearer jwt-abc');
  });

  // Spec 0039 — dönüş adresi (Req 8, AC-8), çıkış iletisi (Req 7, AC-7), odak (AC-11).
  describe('oturum yenileme (spec 0039)', () => {
    const JOB = 'e0000006-0000-4000-8000-000000000006';

    function loginThen(otherwise: (request: Request) => Response | Promise<Response>) {
      return mockFetch((request) => {
        const path = new URL(request.url).pathname;
        if (path === '/api/auth/login') return json(200, LOGIN_OK);
        if (path === '/api/auth/refresh') {
          return json(401, { title: 'Geçersiz', status: 401, code: 'auth.refresh_invalid' });
        }
        return otherwise(request);
      });
    }

    function location(): string {
      return `${window.location.pathname}${window.location.search}${window.location.hash}`;
    }

    it('giriş ekranı açıldığında iken odak e-posta alanındadır', () => {
      mockFetch(() => problem(500, 'beklenmeyen istek'));
      renderAt('/login');

      expect(screen.getByLabelText('E-posta')).toHaveFocus();
    });

    it('oturumsuz kişi derin adres açtığında iken girişten sonra aynı adrese (sorgu ve fragment dahil) döner', async () => {
      const deepLink = `/is-ve-gelir-plani/isler/${JOB}?sekme=tahsilat#not`;
      loginThen(() => problem(404, 'yok'));
      renderAt(deepLink);

      expect(await screen.findByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument();
      expect(window.location.pathname).toBe('/login');
      // İlk ziyaret: "sona erdi" iletisi yok.
      expect(screen.queryByRole('status')).not.toBeInTheDocument();

      const push = vi.spyOn(window.history, 'pushState');
      await submit();

      // Giriş, adresi olduğu gibi açar (iş paneli sonra kendi verisine göre davranır).
      await waitFor(() => {
        expect(push).toHaveBeenCalled();
      });
      expect(push.mock.calls[0]?.[2]).toBe(deepLink);
      expect(session.get()?.accessToken).toBe('jwt-abc');
    });

    it.each(['//kotu.example', 'https://kotu.example', '/login', 'javascript:alert(1)'])(
      'dönüş hedefi %s iken reddedilir ve girişten sonra karneye gidilir',
      async (target) => {
        loginThen((request) =>
          new URL(request.url).pathname === '/api/scorecard'
            ? json(200, SCORECARD_FILLED)
            : json(200, ORGANIZATION),
        );
        rememberReturnPath(target);
        renderAt('/login');

        await submit();

        expect(await screen.findByText(ORGANIZATION.organizationName)).toBeInTheDocument();
        expect(location()).toBe('/');
      },
    );

    it('çıkıştan sonra iken bilgi iletisi "Çıkış yapıldı." görünür, hata görünmez', async () => {
      mockFetch(() => new Response(null, { status: 204 }));
      session.set({ accessToken: 'test-token', expiresAt: NOW.getTime() + 60_000 });
      await session.logout();
      renderAt('/login');

      const status = screen.getByRole('status');
      expect(status).toHaveTextContent(LOGGED_OUT_MESSAGE);
      expect(status).toHaveClass('alert', 'alert-info');
      expect(status).not.toHaveTextContent(SESSION_EXPIRED_MESSAGE);
      expect(screen.queryByRole('alert')).not.toBeInTheDocument();
      expect(screen.getByLabelText('E-posta')).toHaveFocus();
    });
  });
});
