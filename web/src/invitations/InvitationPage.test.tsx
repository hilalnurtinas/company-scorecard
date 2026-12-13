// Spec 0024 Req 4, AC-2/AC-9 (mockup 0024 #davet-sayfa, #davet-sayfa-hata, #davet-sayfa-gonderiliyor,
// #davet-gecersiz): bağlantı fragment'tan okunur ve gövdeyle gönderilir; kabulde oturum açılır ve Karne'ye gidilir.
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { session } from '../session/session';
import { deferred, json, mockFetch, ORGANIZATION, problem } from '../test/fetch';
import { freezeClock, renderAt } from '../test/render';
import { SCORECARD_FILLED } from '../test/scorecard';

const TOKEN = 'q8Zt3vKp0LmN7xYb2RcW9dEf4GhJ6sUa1oTiPkMn5Q';
const INFO = {
  organizationName: 'Boreas Mühendislik A.Ş.',
  fullName: 'Can Öztürk',
  email: 'can.ozturk@boreas.example',
};
const INVALID = {
  title: 'Bu davet bağlantısı geçerli değil. Davet edenden yeni bağlantı isteyin.',
  status: 400,
  code: 'invitation.invalid',
};

function path(request: Request): string {
  return new URL(request.url).pathname;
}

async function fill(password: string, confirmation: string) {
  const user = userEvent.setup();
  await user.type(await screen.findByLabelText('Parola'), password);
  await user.type(screen.getByLabelText('Parola (tekrar)'), confirmation);
  await user.click(screen.getByRole('button', { name: 'Hesabı oluştur' }));
}

describe('InvitationPage', () => {
  beforeEach(() => {
    freezeClock();
    session.clear();
  });

  it('geçerli bağlantıda iken kurum, ad ve e-postayı gösterir; bağlantı adreste değil gövdede gider', async () => {
    const spy = mockFetch(() => json(200, INFO));
    renderAt(`/davet#${TOKEN}`);

    expect(
      await screen.findByRole('heading', {
        name: "Can Öztürk, Şirket Karnesi'ne davet edildiniz",
      }),
    ).toBeVisible();
    expect(screen.getByText('Boreas Mühendislik A.Ş.')).toBeVisible();
    expect(screen.getByLabelText('E-posta')).toHaveValue('can.ozturk@boreas.example');
    expect(screen.getByLabelText('E-posta')).toHaveAttribute('readonly');
    expect(screen.getByText('En az 12 karakter.')).toBeVisible();
    const [request] = spy.mock.calls[0] ?? [];
    expect(request?.url).not.toContain(TOKEN);
    expect(await request?.clone().json()).toEqual({ token: TOKEN });
  });

  it('parola hatasında iken sunucunun iletisi alanın yanında görünür', async () => {
    mockFetch((request) =>
      path(request) === '/api/invitations/lookup'
        ? json(200, INFO)
        : json(400, {
            title: 'Doğrulama',
            status: 400,
            code: 'request.validation_failed',
            errors: { PasswordConfirmation: ['Parolalar eşleşmiyor.'] },
          }),
    );
    renderAt(`/davet#${TOKEN}`);
    await fill('uzun-ve-guvenli-parola', 'baska-bir-parola-yazdim');

    expect(await screen.findByRole('alert')).toHaveTextContent('Parolalar eşleşmiyor.');
    expect(screen.getByLabelText('Parola (tekrar)')).toHaveAttribute('aria-invalid', 'true');
  });

  // VERIFY 0024 F-4: yeniden gönderimde önceki alan hatası kalmaz.
  it('yeniden gönderilirken iken önceki alan hatası görünmez', async () => {
    const accept = deferred();
    let attempt = 0;
    mockFetch((request) => {
      if (path(request) === '/api/invitations/lookup') return json(200, INFO);
      attempt += 1;
      return attempt === 1
        ? json(400, {
            title: 'Doğrulama',
            status: 400,
            code: 'request.validation_failed',
            errors: { PasswordConfirmation: ['Parolalar eşleşmiyor.'] },
          })
        : accept.promise;
    });
    renderAt(`/davet#${TOKEN}`);
    await fill('uzun-ve-guvenli-parola', 'baska-bir-parola-yazdim');
    expect(await screen.findByRole('alert')).toHaveTextContent('Parolalar eşleşmiyor.');

    const user = userEvent.setup();
    const confirmation = screen.getByLabelText('Parola (tekrar)');
    await user.clear(confirmation);
    await user.type(confirmation, 'uzun-ve-guvenli-parola');
    await user.click(screen.getByRole('button', { name: 'Hesabı oluştur' }));

    expect(await screen.findByRole('button', { name: 'Hesap oluşturuluyor…' })).toBeDisabled();
    expect(screen.queryByText('Parolalar eşleşmiyor.')).not.toBeInTheDocument();
  });

  it('kabulde iken gönderilirken düğme pasif, sonra oturum açılır ve Karne açılır', async () => {
    const accept = deferred();
    mockFetch((request) => {
      if (path(request) === '/api/invitations/lookup') return json(200, INFO);
      if (path(request) === '/api/invitations/accept') return accept.promise;
      if (path(request) === '/api/organizations/current') return json(200, ORGANIZATION);
      if (path(request) === '/api/scorecard') return json(200, SCORECARD_FILLED);
      return problem(404, 'x');
    });
    renderAt(`/davet#${TOKEN}`);
    await fill('uzun-ve-guvenli-parola', 'uzun-ve-guvenli-parola');

    expect(screen.getByRole('button', { name: 'Hesap oluşturuluyor…' })).toBeDisabled();
    accept.resolve(json(200, { accessToken: 'jwt-yeni', expiresAt: '2026-12-06T06:15:00Z' }));
    await waitFor(() => {
      expect(window.location.pathname).toBe('/');
    });
    expect(window.location.hash).toBe('');
    expect(session.get()?.accessToken).toBe('jwt-yeni');
  });

  it.each([
    ['geçersiz bağlantıda', `/davet#${TOKEN}`],
    ['bağlantısız adreste', '/davet'],
    // Review 0024 L-3: çözülemeyen yüzde kodlaması sayfayı düşürmez.
    ['bozuk kodlanmış bağlantıda', '/davet#%E0%A4%A'],
  ])('%s iken tek ileti ve giriş bağlantısı gösterilir', async (_, address) => {
    mockFetch(() => json(400, INVALID));
    renderAt(address);

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Bu davet bağlantısı geçerli değil. Davet edenden yeni bağlantı isteyin.',
    );
    expect(screen.getByRole('link', { name: 'Giriş ekranına dön' })).toBeVisible();
    expect(screen.queryByLabelText('Parola')).not.toBeInTheDocument();
  });
});
