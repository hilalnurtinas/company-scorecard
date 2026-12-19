// Spec 0038 — AC-10 (Ayarlar: sekmeler role göre, anahtar kalıcı "Kaydedildi.", hata durumunda geri döner; `/ayarlar`
// rol yönlendirmesi; Kullanıcılar adresi Sahip dışına yine kapalı) ve AC-12 (mockup 0038 #ayarlar-sahip ·
// #ayarlar-finans-kapali · #ayarlar-kaydediliyor · #ayarlar-hata; anahtar klavyeyle tamamlanır).
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { withOrganization } from '../test/customers';
import { deferred, json, mockFetch, problem, type Handler } from '../test/fetch';
import { freezeClock, renderAt, signIn } from '../test/render';

const OWNER_PREF = { enabled: true, email: 'ayse.demir@boreas.example' };
const FINANCE_PREF = { enabled: false, email: 'deniz.yilmaz@boreas.example' };
const SWITCH = 'Haftalık karne özetini e-postayla al';

type Role = 'owner' | 'sales' | 'finance' | 'viewer';

/** Tercih API'si: GET verilen tercihi, PUT `put` işleyicisini döner; PUT gövdeleri kaydedilir. */
function preferenceApi(
  role: Role,
  preference: { enabled: boolean; email: string },
  put: Handler = async (request) =>
    json(200, { ...preference, ...((await request.clone().json()) as object) }),
) {
  const bodies: unknown[] = [];
  const spy = mockFetch(
    withOrganization(role, async (request) => {
      const path = new URL(request.url).pathname;
      if (path === '/api/me/weekly-summary' && request.method === 'GET') {
        return json(200, preference);
      }
      if (path === '/api/me/weekly-summary' && request.method === 'PUT') {
        bodies.push(await request.clone().json());
        return put(request);
      }
      if (path === '/api/users') return problem(403, 'Yetki yok');
      return problem(500, 'x');
    }),
  );
  return { bodies, spy };
}

describe('WeeklySummarySettings', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('Sahip iken iki sekme görünür, E-posta özeti seçilidir ve anahtar açık; alt metin adresi gösterir', async () => {
    preferenceApi('owner', OWNER_PREF);
    renderAt('/ayarlar/eposta-ozeti');

    const toggle = await screen.findByRole('switch', { name: SWITCH });
    expect(toggle).toHaveAttribute('aria-checked', 'true');
    expect(toggle).toHaveAccessibleDescription('Her pazartesi 08:00 · ayse.demir@boreas.example');
    expect(screen.getByRole('heading', { level: 2, name: 'E-posta özeti' })).toBeVisible();
    const tabs = within(screen.getByRole('tablist', { name: 'Ayarlar' })).getAllByRole('tab');
    expect(tabs.map((tab) => tab.textContent)).toEqual(['Kullanıcılar', 'E-posta özeti']);
    expect(tabs[0]).toHaveAttribute('aria-selected', 'false');
    expect(tabs[0]).toHaveAttribute('href', '/ayarlar/kullanicilar');
    expect(tabs[1]).toHaveAttribute('aria-selected', 'true');
    expect(screen.getByRole('link', { name: 'Ayarlar' })).toHaveAttribute('aria-current', 'page');
  });

  it.each(['sales', 'finance', 'viewer'] as const)(
    '%s rolünde iken yalnız E-posta özeti sekmesi görünür ve varsayılan kapalı tercih kapalı gösterilir',
    async (role) => {
      preferenceApi(role, FINANCE_PREF);
      renderAt('/ayarlar/eposta-ozeti');

      const toggle = await screen.findByRole('switch', { name: SWITCH });
      expect(toggle).toHaveAttribute('aria-checked', 'false');
      const tabs = within(screen.getByRole('tablist', { name: 'Ayarlar' })).getAllByRole('tab');
      expect(tabs.map((tab) => tab.textContent)).toEqual(['E-posta özeti']);
      expect(screen.queryByRole('tab', { name: 'Kullanıcılar' })).not.toBeInTheDocument();
    },
  );

  it('anahtar açılınca iken tercih hemen kaydedilir, kayıt sürerken anahtar kapalıdır ve "Kaydedildi." duyurulur', async () => {
    const pending = deferred();
    let puts = 0;
    const { bodies } = preferenceApi('finance', FINANCE_PREF, async (request) => {
      puts += 1;
      if (puts === 1) return pending.promise;
      return json(200, { ...FINANCE_PREF, ...((await request.clone().json()) as object) });
    });
    renderAt('/ayarlar/eposta-ozeti');
    const user = userEvent.setup();

    const toggle = await screen.findByRole('switch', { name: SWITCH });
    await user.click(toggle);

    // Mockup #ayarlar-kaydediliyor: anahtar yeni konumda, kapalı; "Kaydediliyor…".
    expect(toggle).toHaveAttribute('aria-checked', 'true');
    expect(toggle).toHaveAttribute('aria-disabled', 'true');
    expect(screen.getByText('Kaydediliyor…')).toBeVisible();
    await user.click(toggle);
    expect(bodies).toEqual([{ enabled: true }]);

    pending.resolve(json(200, { ...FINANCE_PREF, enabled: true }));

    const status = await screen.findByRole('status');
    expect(status).toHaveTextContent('Kaydedildi.');
    expect(status.closest('[aria-live="polite"]')).not.toBeNull();
    expect(toggle).toHaveAttribute('aria-checked', 'true');
    expect(toggle).not.toHaveAttribute('aria-disabled');
    expect(screen.queryByText('Kaydediliyor…')).not.toBeInTheDocument();

    await user.click(toggle);
    await waitFor(() => {
      expect(toggle).toHaveAttribute('aria-checked', 'false');
    });
    expect(bodies).toEqual([{ enabled: true }, { enabled: false }]);
    expect(await screen.findByRole('status')).toHaveTextContent('Kaydedildi.');
  });

  it.each([
    ['sunucu hatası', () => problem(500, 'x')],
    ['ağ hatası', () => Promise.reject(new TypeError('Failed to fetch'))],
  ] as const)(
    'kayıt başarısız olursa (%s) iken anahtar eski konumuna döner ve hata metni görünür',
    async (_, put) => {
      preferenceApi('finance', FINANCE_PREF, put);
      renderAt('/ayarlar/eposta-ozeti');
      const user = userEvent.setup();

      const toggle = await screen.findByRole('switch', { name: SWITCH });
      await user.click(toggle);

      const alert = await screen.findByRole('alert');
      expect(alert).toHaveTextContent('Tercih kaydedilemedi. Tekrar deneyin.');
      expect(alert.closest('[aria-live="polite"]')).not.toBeNull();
      expect(toggle).toHaveAttribute('aria-checked', 'false');
      expect(toggle).not.toHaveAttribute('aria-disabled');
      expect(screen.queryByText('Kaydedildi.')).not.toBeInTheDocument();
    },
  );

  it('klavyeyle iken sekmeden anahtara gelinir, Boşluk ve Enter tercihi değiştirir; odak anahtarda kalır', async () => {
    const { bodies } = preferenceApi('owner', OWNER_PREF);
    renderAt('/ayarlar/eposta-ozeti');
    const user = userEvent.setup();

    const toggle = await screen.findByRole('switch', { name: SWITCH });
    const selectedTab = screen.getByRole('tab', { name: 'E-posta özeti' });
    selectedTab.focus();
    await user.tab();
    expect(toggle).toHaveFocus();

    await user.keyboard(' ');
    expect(await screen.findByRole('status')).toHaveTextContent('Kaydedildi.');
    expect(toggle).toHaveAttribute('aria-checked', 'false');
    expect(toggle).toHaveFocus();

    await user.keyboard('{Enter}');
    await waitFor(() => {
      expect(toggle).toHaveAttribute('aria-checked', 'true');
    });
    expect(toggle).toHaveFocus();
    expect(bodies).toEqual([{ enabled: false }, { enabled: true }]);
  });

  it('Sahip sekmelerde ok tuşuyla iken odak Kullanıcılar sekmesine geçer ve Enter onu açar', async () => {
    preferenceApi('owner', OWNER_PREF);
    renderAt('/ayarlar/eposta-ozeti');
    const user = userEvent.setup();

    await screen.findByRole('switch', { name: SWITCH });
    const selectedTab = screen.getByRole('tab', { name: 'E-posta özeti' });
    expect(selectedTab).toHaveAttribute('tabindex', '0');
    expect(screen.getByRole('tab', { name: 'Kullanıcılar' })).toHaveAttribute('tabindex', '-1');
    selectedTab.focus();
    await user.keyboard('{ArrowLeft}');
    expect(screen.getByRole('tab', { name: 'Kullanıcılar' })).toHaveFocus();
    await user.keyboard('{Enter}');

    expect(window.location.pathname).toBe('/ayarlar/kullanicilar');
  });

  it('tercih yüklenemezse iken hata ve "Yeniden dene" görünür; yeniden denemede anahtar gelir', async () => {
    let calls = 0;
    mockFetch(
      withOrganization('viewer', () => {
        calls += 1;
        return calls === 1 ? problem(500, 'x') : json(200, FINANCE_PREF);
      }),
    );
    renderAt('/ayarlar/eposta-ozeti');

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'E-posta özeti tercihi yüklenemedi.',
    );
    expect(screen.queryByRole('switch')).not.toBeInTheDocument();
    await userEvent.setup().click(screen.getByRole('button', { name: 'Yeniden dene' }));
    expect(await screen.findByRole('switch', { name: SWITCH })).toHaveAttribute(
      'aria-checked',
      'false',
    );
  });

  it.each([
    ['owner', '/ayarlar/kullanicilar'],
    ['sales', '/ayarlar/eposta-ozeti'],
    ['finance', '/ayarlar/eposta-ozeti'],
    ['viewer', '/ayarlar/eposta-ozeti'],
  ] as const)(
    '%s rolünde /ayarlar açılınca iken %s adresine yönlenir (geçmişe yazılmaz)',
    async (role, path) => {
      mockFetch(
        withOrganization(role, (request) =>
          new URL(request.url).pathname === '/api/users'
            ? json(200, { users: [] })
            : json(200, FINANCE_PREF),
        ),
      );
      const before = window.history.length;
      renderAt('/ayarlar');

      await waitFor(() => {
        expect(window.location.pathname).toBe(path);
      });
      expect(window.history.length).toBe(before);
    },
  );

  it.each(['sales', 'finance', 'viewer'] as const)(
    '%s rolünde Kullanıcılar adresi açılırsa iken yetki notu görünür, Kullanıcılar sekmesi görünmez',
    async (role) => {
      preferenceApi(role, FINANCE_PREF);
      renderAt('/ayarlar/kullanicilar');

      expect(
        await screen.findByText('Kullanıcıları yalnız şirket sahibi yönetebilir.'),
      ).toBeVisible();
      expect(screen.queryByRole('tab', { name: 'Kullanıcılar' })).not.toBeInTheDocument();
      expect(screen.getByRole('tab', { name: 'E-posta özeti' })).toHaveAttribute(
        'href',
        '/ayarlar/eposta-ozeti',
      );
    },
  );
});
