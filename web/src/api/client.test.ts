import { beforeEach, describe, expect, it } from 'vitest';
import { session } from '../session/session';
import { json, mockFetch, problem } from '../test/fetch';
import { freezeClock, signIn } from '../test/render';
import { SCORECARD_FILLED } from '../test/scorecard';
import { api } from './client';

const REFRESHED = { accessToken: 'jwt-yeni', expiresAt: '2026-12-06T06:30:00Z' };

function pathOf(request: Request): string {
  return new URL(request.url).pathname;
}

describe('api client — oturum yenileme (spec 0039 Req 4c)', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('kimlikli uç 401 döndürdüğünde iken bir kez yeniler ve isteği yeni token ile bir kez tekrarlar', async () => {
    let scorecardCalls = 0;
    const fetchSpy = mockFetch((request) => {
      if (pathOf(request) === '/api/auth/refresh') return json(200, REFRESHED);
      scorecardCalls += 1;
      return scorecardCalls === 1 ? problem(401, 'Süre doldu') : json(200, SCORECARD_FILLED);
    });

    const { data, response } = await api.GET('/api/scorecard');

    expect(response.status).toBe(200);
    expect(data).toEqual(SCORECARD_FILLED);
    expect(fetchSpy.mock.calls.map(([request]) => pathOf(request))).toEqual([
      '/api/scorecard',
      '/api/auth/refresh',
      '/api/scorecard',
    ]);
    const [first, refresh, retry] = fetchSpy.mock.calls.map(([request]) => request);
    expect(first?.headers.get('Authorization')).toBe('Bearer test-token');
    expect(refresh?.method).toBe('POST');
    expect(refresh?.headers.get('Authorization')).toBeNull();
    expect(refresh?.credentials).toBe('same-origin');
    expect(retry?.headers.get('Authorization')).toBe('Bearer jwt-yeni');
    expect(session.get()).toEqual({
      accessToken: 'jwt-yeni',
      expiresAt: Date.parse(REFRESHED.expiresAt),
    });
  });

  it('gövdeli istek 401 aldığında iken tekrar aynı gövdeyle gider', async () => {
    const bodies: unknown[] = [];
    mockFetch(async (request) => {
      if (pathOf(request) === '/api/auth/refresh') return json(200, REFRESHED);
      bodies.push(await request.json());
      return bodies.length === 1 ? problem(401, 'Süre doldu') : json(201, { id: 'x' });
    });

    const body = { name: 'Atlas Yapı' };
    const { response } = await api.POST('/api/customers', { body: body as never });

    expect(response.status).toBe(201);
    expect(bodies).toEqual([body, body]);
  });

  it('tekrar edilen istek yine 401 aldığında iken döngü olmaz: tek yenileme, tek tekrar, oturum sona erer', async () => {
    const fetchSpy = mockFetch((request) =>
      pathOf(request) === '/api/auth/refresh' ? json(200, REFRESHED) : problem(401, 'Oturum yok'),
    );

    const { response } = await api.GET('/api/scorecard');

    expect(response.status).toBe(401);
    expect(fetchSpy.mock.calls.map(([request]) => pathOf(request))).toEqual([
      '/api/scorecard',
      '/api/auth/refresh',
      '/api/scorecard',
    ]);
    expect(session.get()).toBeNull();
    expect(session.endReason()).toBe('expired');
  });

  it('yenileme reddedildiğinde iken istek tekrarlanmaz ve oturum sona erer', async () => {
    const fetchSpy = mockFetch((request) =>
      pathOf(request) === '/api/auth/refresh'
        ? json(401, { title: 'Geçersiz', status: 401, code: 'auth.refresh_invalid' })
        : problem(401, 'Süre doldu'),
    );

    const { response } = await api.GET('/api/scorecard');

    expect(response.status).toBe(401);
    expect(fetchSpy).toHaveBeenCalledTimes(2);
    expect(session.get()).toBeNull();
    expect(session.endReason()).toBe('expired');
  });

  it('eşzamanlı iki istek 401 aldığında iken tek yenileme yapılır, ikisi de yeni token ile tekrarlanır', async () => {
    const seen = new Map<string, number>();
    const fetchSpy = mockFetch((request) => {
      const path = pathOf(request);
      if (path === '/api/auth/refresh') return json(200, REFRESHED);
      const count = (seen.get(path) ?? 0) + 1;
      seen.set(path, count);
      return count === 1 ? problem(401, 'Süre doldu') : json(200, {});
    });

    const [a, b] = await Promise.all([
      api.GET('/api/scorecard'),
      api.GET('/api/organizations/current'),
    ]);

    expect(a.response.status).toBe(200);
    expect(b.response.status).toBe(200);
    const refreshes = fetchSpy.mock.calls.filter(([r]) => pathOf(r) === '/api/auth/refresh');
    expect(refreshes).toHaveLength(1);
    expect(fetchSpy).toHaveBeenCalledTimes(5);
  });

  it('401 auth.session_expired döndüğünde iken yenilenmeden oturum sona erer (spec 0024 Req 8)', async () => {
    const fetchSpy = mockFetch(() =>
      json(401, { title: 'Oturum bitti', status: 401, code: 'auth.session_expired' }),
    );

    await api.GET('/api/scorecard');

    expect(fetchSpy).toHaveBeenCalledTimes(1);
    expect(session.get()).toBeNull();
    expect(session.endReason()).toBe('expired');
  });

  it.each([
    ['giriş', () => api.POST('/api/auth/login', { body: { email: 'a@b.example', password: 'x' } })],
    ['yenileme', () => api.POST('/api/auth/refresh')],
    ['çıkış', () => api.POST('/api/auth/logout')],
    ['davet', () => api.POST('/api/invitations/accept', { body: {} as never })],
    ['davet bilgisi', () => api.POST('/api/invitations/lookup', { body: {} as never })],
    ['müşteri teklifi', () => api.POST('/api/shared-quotes/view', { body: {} as never })],
    ['müşteri kararı', () => api.POST('/api/shared-quotes/decision', { body: {} as never })],
    ['özet kapatma', () => api.POST('/api/weekly-summary/unsubscribe', { body: {} as never })],
  ])(
    '%s ucu 401 döndürdüğünde iken yenileme tetiklenmez ve oturuma dokunulmaz (G4)',
    async (_name, call) => {
      const fetchSpy = mockFetch(() => problem(401, 'Yetkisiz'));
      const before = session.get();

      await call();

      expect(fetchSpy).toHaveBeenCalledTimes(1);
      expect(session.get()).toBe(before);
      expect(session.endReason()).toBeNull();
    },
  );
});
