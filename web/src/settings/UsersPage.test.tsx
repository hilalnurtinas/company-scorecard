// Spec 0024 Req 1–9, AC-9 (mockup 0024 #liste, #davet-*, #kullanici, #kapat-onay, #kendiniz, #kapali, #cakisma,
// #bekleyen, #rol-disi): ekran durumları, davet ve bağlantı, rol/erişim değişikliği, çakışma iletisi, rol dışı.
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { withOrganization } from '../test/customers';
import { json, mockFetch, problem, type Handler } from '../test/fetch';
import { freezeClock, renderAt, signIn } from '../test/render';

const SELF = {
  id: '01a00000-0000-7000-8000-000000000001',
  isInvitation: false,
  fullName: 'Ayşe Demir',
  email: 'ayse.demir@boreas.example',
  role: 'owner',
  status: 'active',
  expiresAt: null,
  isSelf: true,
  version: 11,
} as const;
const SALES = {
  ...SELF,
  id: '01a00000-0000-7000-8000-000000000002',
  fullName: 'Gizem Yalın',
  email: 'gizem.yalin@boreas.example',
  role: 'sales',
  isSelf: false,
  version: 12,
} as const;
const INACTIVE = {
  ...SALES,
  id: '01a00000-0000-7000-8000-000000000003',
  fullName: 'Selin Arslan',
  email: 'selin.arslan@boreas.example',
  role: 'viewer',
  status: 'inactive',
  version: 13,
} as const;
const PENDING = {
  ...SALES,
  id: '01a00000-0000-7000-8000-000000000004',
  isInvitation: true,
  fullName: 'Can Öztürk',
  email: 'can.ozturk@boreas.example',
  status: 'pending',
  expiresAt: '2026-12-13T06:00:00Z',
  version: 14,
} as const;
const USERS = [SELF, SALES, PENDING, INACTIVE];
const LINK = {
  invitationId: PENDING.id,
  token: 'q8Zt3vKp0LmN7xYb2RcW9dEf4GhJ6sUa1oTiPkMn5Q',
  expiresAt: '2026-12-13T06:00:00Z',
};

function usersApi(users: unknown[] = USERS, extra: Handler = () => problem(500, 'x')): Handler {
  return withOrganization('owner', (request) => {
    const url = new URL(request.url);
    if (url.pathname === '/api/users' && request.method === 'GET') return json(200, { users });
    return extra(request);
  });
}

async function bodyOf(spy: ReturnType<typeof mockFetch>, path: string): Promise<unknown> {
  const call = spy.mock.calls.find(([r]) => new URL(r.url).pathname === path);
  if (call === undefined) throw new Error(`İstek yok: ${path}`);
  return call[0].clone().json();
}

describe('UsersPage', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('dolu listede iken kullanıcıları, durumları ve "(siz)" işaretini gösterir; Ayarlar etkin', async () => {
    mockFetch(usersApi());
    renderAt('/ayarlar/kullanicilar');

    const table = await screen.findByRole('table', { name: 'Kullanıcılar' });
    const rows = within(table).getAllByRole('row').slice(1);
    expect(rows.map((r) => r.textContent)).toEqual([
      'Ayşe Demir (siz)ayse.demir@boreas.exampleSahipEtkin',
      'Gizem Yalıngizem.yalin@boreas.exampleSatışEtkin',
      'Can Öztürkcan.ozturk@boreas.exampleSatışDavet bekliyor 13.12.2026 tarihine kadar',
      'Selin Arslanselin.arslan@boreas.exampleGörüntüleyiciErişim kapalı',
    ]);
    expect(screen.getByRole('link', { name: 'Ayarlar' })).toHaveAttribute('aria-current', 'page');
  });

  it('davet edilince iken bağlantı bir kez gösterilir ve kopyalanır; alan hatası alanın altında', async () => {
    let attempt = 0;
    const spy = mockFetch(
      usersApi(USERS, (request) => {
        if (new URL(request.url).pathname !== '/api/user-invitations') return problem(500, 'x');
        attempt += 1;
        return attempt === 1
          ? json(400, {
              title: 'Doğrulama',
              status: 400,
              code: 'request.validation_failed',
              errors: { email: ['Bu e-posta kullanılamıyor.'] },
            })
          : json(201, LINK);
      }),
    );
    renderAt('/ayarlar/kullanicilar');
    const user = userEvent.setup();
    await user.click(await screen.findByRole('button', { name: 'Kullanıcı davet et' }));
    const panel = screen.getByRole('complementary', { name: 'Kullanıcı davet et' });
    // VERIFY 0024 F-3: tarayıcının kendi e-posta iletisi değil, Req 3'ün iletisi (sunucudan) görünür.
    expect(within(panel).getByLabelText('E-posta').closest('form')).toHaveAttribute('novalidate');
    await user.type(within(panel).getByLabelText('Ad'), 'Can Öztürk');
    await user.type(within(panel).getByLabelText('E-posta'), 'can.ozturk@boreas.example');
    await user.selectOptions(within(panel).getByLabelText('Rol'), 'finance');
    await user.click(within(panel).getByRole('button', { name: 'Davet et' }));

    expect(await within(panel).findByText('Bu e-posta kullanılamıyor.')).toBeVisible();
    expect(within(panel).getByLabelText('E-posta')).toHaveAttribute('aria-invalid', 'true');
    await user.click(within(panel).getByRole('button', { name: 'Davet et' }));

    const linkPanel = await screen.findByRole('complementary', { name: 'Can Öztürk davet edildi' });
    const url = `${window.location.origin}/davet#${LINK.token}`;
    expect(within(linkPanel).getByTestId('invitation-link')).toHaveTextContent(url);
    expect(await bodyOf(spy, '/api/user-invitations')).toEqual({
      fullName: 'Can Öztürk',
      email: 'can.ozturk@boreas.example',
      role: 'finance',
    });
    await user.click(within(linkPanel).getByRole('button', { name: 'Bağlantıyı kopyala' }));
    expect(await navigator.clipboard.readText()).toBe(url);
    expect(await within(linkPanel).findByText('Bağlantı kopyalandı.')).toBeVisible();

    await user.click(within(linkPanel).getByRole('button', { name: 'Kapat' }));
    expect(screen.queryByText(url)).not.toBeInTheDocument();
  });

  it('kullanıcı seçilince iken rol kaydedilir ve "Erişimi kapat" onay ister; sürüm gönderilir', async () => {
    const spy = mockFetch(usersApi(USERS, () => new Response(null, { status: 204 })));
    renderAt('/ayarlar/kullanicilar');
    const user = userEvent.setup();
    await user.click(await screen.findByText('Gizem Yalın'));
    const panel = screen.getByRole('complementary', { name: 'Gizem Yalın' });
    const save = within(panel).getByRole('button', { name: 'Kaydet' });
    expect(save).toBeDisabled();
    await user.selectOptions(within(panel).getByLabelText('Rol'), 'finance');
    await user.click(save);
    await waitFor(async () => {
      expect(await bodyOf(spy, `/api/users/${SALES.id}/role`)).toEqual({
        role: 'finance',
        version: 12,
      });
    });

    await user.click(
      within(screen.getByRole('complementary', { name: 'Gizem Yalın' })).getByRole('button', {
        name: 'Erişimi kapat',
      }),
    );
    const confirm = screen.getByRole('alertdialog', { name: 'Erişimi kapat' });
    expect(confirm).toHaveTextContent(
      'Gizem Yalın artık giriş yapamaz. Kayıtları ve geçmişi korunur.',
    );
    await user.click(within(confirm).getByRole('button', { name: 'Erişimi kapat' }));
    await waitFor(async () => {
      expect(await bodyOf(spy, `/api/users/${SALES.id}/deactivate`)).toEqual({ version: 12 });
    });
  });

  it('çakışmada iken sunucunun iletisi panelde görünür ve liste yenilenir', async () => {
    const spy = mockFetch(
      usersApi(USERS, () =>
        json(409, {
          title: 'Bu kullanıcı başka biri tarafından değiştirildi. Liste yenilendi.',
          status: 409,
          code: 'user.concurrency_conflict',
        }),
      ),
    );
    renderAt('/ayarlar/kullanicilar');
    const user = userEvent.setup();
    await user.click(await screen.findByText('Gizem Yalın'));
    const panel = screen.getByRole('complementary', { name: 'Gizem Yalın' });
    await user.selectOptions(within(panel).getByLabelText('Rol'), 'viewer');
    await user.click(within(panel).getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Bu kullanıcı başka biri tarafından değiştirildi. Liste yenilendi.',
    );
    const listCalls = spy.mock.calls.filter(
      ([r]) => new URL(r.url).pathname === '/api/users' && r.method === 'GET',
    );
    expect(listCalls.length).toBeGreaterThanOrEqual(2);
  });

  it('kendiniz, erişimi kapalı kullanıcı ve bekleyen davet panelleri doğru eylemleri gösterir', async () => {
    const spy = mockFetch(
      usersApi(USERS, (request) =>
        new URL(request.url).pathname.endsWith('/renew')
          ? json(200, LINK)
          : new Response(null, { status: 204 }),
      ),
    );
    renderAt('/ayarlar/kullanicilar');
    const user = userEvent.setup();

    await user.click(await screen.findByText('Ayşe Demir'));
    const self = screen.getByRole('complementary', { name: 'Ayşe Demir (siz)' });
    expect(self).toHaveTextContent(
      'Kendi rolünüzü ya da erişiminizi değiştiremezsiniz; başka bir sahip değiştirebilir.',
    );
    expect(within(self).queryByRole('button', { name: 'Kaydet' })).not.toBeInTheDocument();

    await user.click(screen.getByText('Selin Arslan'));
    const closed = screen.getByRole('complementary', { name: 'Selin Arslan' });
    await user.click(within(closed).getByRole('button', { name: 'Erişimi aç' }));
    await waitFor(async () => {
      expect(await bodyOf(spy, `/api/users/${INACTIVE.id}/reactivate`)).toEqual({ version: 13 });
    });

    await user.click(screen.getByText('Can Öztürk'));
    const invitation = screen.getByRole('complementary', { name: 'Can Öztürk' });
    expect(invitation).toHaveTextContent(
      'Satış · Davet bekliyor · 13.12.2026 tarihine kadar geçerli',
    );
    await user.click(within(invitation).getByRole('button', { name: 'Yeni bağlantı' }));
    expect(
      await screen.findByRole('complementary', { name: 'Can Öztürk davet edildi' }),
    ).toHaveTextContent(LINK.token);
  });

  // Review 0024 round 2 L-1: yenilemede e-posta artık kullanılamıyorsa 400 alanın iletisi panelde görünür.
  it('yeni bağlantıda e-posta kullanılamıyorsa iken ileti panelde görünür', async () => {
    mockFetch(
      usersApi(USERS, (request) =>
        new URL(request.url).pathname.endsWith('/renew')
          ? json(400, {
              title: 'İstek doğrulanamadı.',
              status: 400,
              code: 'request.validation_failed',
              errors: { email: ['Bu e-posta kullanılamıyor.'] },
            })
          : problem(500, 'x'),
      ),
    );
    renderAt('/ayarlar/kullanicilar');
    const user = userEvent.setup();
    await user.click(await screen.findByText('Can Öztürk'));
    const invitation = screen.getByRole('complementary', { name: 'Can Öztürk' });
    await user.click(within(invitation).getByRole('button', { name: 'Yeni bağlantı' }));

    expect(await within(invitation).findByText('Bu e-posta kullanılamıyor.')).toBeVisible();
    expect(
      screen.queryByRole('complementary', { name: 'Can Öztürk davet edildi' }),
    ).not.toBeInTheDocument();
  });

  it('yalnız siz varken iken davet ipucu görünür', async () => {
    mockFetch(usersApi([SELF]));
    renderAt('/ayarlar/kullanicilar');
    expect(await screen.findByText(/Ekibinizi davet ederek başlayın/)).toBeVisible();
  });

  it('liste yüklenemezse iken hata ve "Yeniden dene" gösterilir', async () => {
    mockFetch(withOrganization('owner', () => problem(500, 'x')));
    renderAt('/ayarlar/kullanicilar');
    expect(await screen.findByRole('alert')).toHaveTextContent('Kullanıcılar yüklenemedi.');
    expect(screen.getByRole('button', { name: 'Yeniden dene' })).toBeVisible();
    // VERIFY 0024 F-5: hata durumunda da davet düğmesi (mockup #ayarlar-hata).
    expect(screen.getByRole('button', { name: 'Kullanıcı davet et' })).toBeVisible();
  });

  it.each(['sales', 'finance', 'viewer'] as const)(
    '%s rolünde iken Ayarlar E-posta özeti bağlantısıdır ve Kullanıcılar adresi açılırsa yetki notu görünür',
    async (role) => {
      mockFetch(withOrganization(role, () => problem(403, 'Yetki yok')));
      renderAt('/ayarlar/kullanicilar');
      expect(
        await screen.findByText('Kullanıcıları yalnız şirket sahibi yönetebilir.'),
      ).toBeVisible();
      expect(screen.queryByRole('button', { name: 'Kullanıcı davet et' })).not.toBeInTheDocument();
      // Spec 0038 Req 10 "Supersedes" 0024 Req 1 (plan 0038 A-1): Ayarlar dört role açıktır.
      const settings = within(screen.getByRole('navigation', { name: 'Ana menü' })).getByRole(
        'link',
        { name: 'Ayarlar' },
      );
      expect(settings).toHaveAttribute('href', '/ayarlar/eposta-ozeti');
      expect(settings).not.toHaveAttribute('aria-disabled');
      expect(screen.queryByRole('button', { name: 'Kullanıcı davet et' })).not.toBeInTheDocument();
    },
  );
});
