// Spec 0038 — AC-11 web tarafı (bağlantıyı açmak tercihi değiştirmez; "Özeti kapat" kapatır; iki kez kapatma hata
// değil; geçersiz/süresi dolmuş bağlantı "geçersiz" sayfası; adres maskeli, sunucunun verdiği gibi) ve AC-12 (mockup
// 0038 #kapatma-onay · #kapatma-tamam · #kapatma-gecersiz; odak başlıkta, klavyeyle tamamlanır). Oturumsuz; bağlantı
// fragment'tan okunur, yalnız gövdeyle gider — adrese ya da sorguya yazılmaz.
import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { session } from '../session/session';
import { deferred, json, mockFetch, problem, type Handler } from '../test/fetch';
import { renderAt } from '../test/render';

const TOKEN = 'eyJ1IjoiMDFhIiwibyI6IjAxYiJ9.k3Hq9vZtR2mWp8sXn4LcY1aBfE7dGjU0oTiPkMn5Q';
const PREVIEW = { organizationName: 'Boreas Mühendislik A.Ş.', maskedEmail: 'a***@boreas.example' };
const PREVIEW_PATH = '/api/weekly-summary/unsubscribe/preview';
const CONFIRM_PATH = '/api/weekly-summary/unsubscribe';

/** Kapatma API'si: önizleme ve kapatma; istekler (yol + sorgu, gövde, yetki başlığı) kaydedilir. */
function unsubscribeApi(
  preview: Handler,
  confirm: Handler = () => new Response(null, { status: 204 }),
) {
  const requests: { path: string; body: unknown; authorization: string | null }[] = [];
  mockFetch(async (request) => {
    const url = new URL(request.url);
    requests.push({
      path: `${url.pathname}${url.search}`,
      body: await request.clone().json(),
      authorization: request.headers.get('Authorization'),
    });
    if (url.pathname === PREVIEW_PATH) return preview(request);
    if (url.pathname === CONFIRM_PATH) return confirm(request);
    return problem(500, 'x');
  });
  return requests;
}

describe('UnsubscribePage', () => {
  beforeEach(() => {
    session.clear();
  });

  it('bağlantı açılınca iken kurum ve maskeli adres görünür, odak başlıkta; yalnız önizleme istenir, tercih değişmez', async () => {
    const requests = unsubscribeApi(() => json(200, PREVIEW));
    renderAt(`/ozet-kapat#${TOKEN}`);

    const heading = await screen.findByRole('heading', {
      level: 1,
      name: 'Boreas Mühendislik A.Ş. haftalık karne özeti',
    });
    expect(heading).toHaveFocus();
    expect(
      screen.getByText('a***@boreas.example adresine gelen haftalık özeti kapatmak üzeresiniz.'),
    ).toBeVisible();
    expect(screen.getByRole('button', { name: 'Özeti kapat' })).toBeVisible();
    // Uygulama menüsü yok (oturumsuz sayfa).
    expect(screen.queryByRole('navigation', { name: 'Ana menü' })).not.toBeInTheDocument();
    // Bağlantıyı açmak kapatmaz: yalnız önizleme; bağlantı gövdede, adres ve sorguda yok; oturum başlığı yok.
    expect(requests).toEqual([{ path: PREVIEW_PATH, body: { token: TOKEN }, authorization: null }]);
  });

  it('"Özeti kapat" tıklanınca iken kapatma gönderilir, "Haftalık özet kapatıldı." görünür ve odak başlığa geçer', async () => {
    const pending = deferred();
    const requests = unsubscribeApi(
      () => json(200, PREVIEW),
      () => pending.promise,
    );
    renderAt(`/ozet-kapat#${TOKEN}`);
    const user = userEvent.setup();

    const button = await screen.findByRole('button', { name: 'Özeti kapat' });
    await user.click(button);
    // Gönderim sürerken ikinci tıklama ikinci istek göndermez.
    expect(button).toHaveAttribute('aria-disabled', 'true');
    await user.click(button);
    expect(requests.filter((r) => r.path === CONFIRM_PATH)).toHaveLength(1);

    pending.resolve(new Response(null, { status: 204 }));

    const heading = await screen.findByRole('heading', {
      level: 1,
      name: 'Haftalık özet kapatıldı.',
    });
    expect(heading).toHaveFocus();
    expect(screen.getByRole('status')).toHaveTextContent(
      'Yeniden açmak için Ayarlar › E-posta özeti.',
    );
    expect(screen.queryByRole('button', { name: 'Özeti kapat' })).not.toBeInTheDocument();
    expect(requests).toEqual([
      { path: PREVIEW_PATH, body: { token: TOKEN }, authorization: null },
      { path: CONFIRM_PATH, body: { token: TOKEN }, authorization: null },
    ]);
  });

  it('klavyeyle iken Tab ile "Özeti kapat"a gelinir, Enter kapatır ve odak sonuç başlığındadır', async () => {
    unsubscribeApi(() => json(200, PREVIEW));
    renderAt(`/ozet-kapat#${TOKEN}`);
    const user = userEvent.setup();

    await screen.findByRole('heading', { level: 1 });
    await user.tab();
    expect(screen.getByRole('button', { name: 'Özeti kapat' })).toHaveFocus();
    await user.keyboard('{Enter}');

    expect(
      await screen.findByRole('heading', { level: 1, name: 'Haftalık özet kapatıldı.' }),
    ).toHaveFocus();
    await user.tab();
    expect(screen.getByRole('link', { name: "Şirket Karnesi'ne git" })).toHaveFocus();
  });

  it('geçersiz ya da süresi dolmuş bağlantıda iken "geçersiz" sayfası görünür, düğme yok, odak başlıkta', async () => {
    const requests = unsubscribeApi(() => problem(404, 'Bulunamadı'));
    renderAt(`/ozet-kapat#${TOKEN}`);

    const heading = await screen.findByRole('heading', {
      level: 1,
      name: 'Bu bağlantı geçersiz ya da süresi dolmuş.',
    });
    expect(heading).toHaveFocus();
    expect(screen.getByText("Özeti Ayarlar › E-posta özeti'nden kapatabilirsiniz.")).toBeVisible();
    expect(screen.queryByRole('button', { name: 'Özeti kapat' })).not.toBeInTheDocument();
    expect(requests.map((r) => r.path)).toEqual([PREVIEW_PATH]);
  });

  it('kapatma sırasında bağlantı geçersizleşirse (404) iken "geçersiz" sayfası görünür', async () => {
    unsubscribeApi(
      () => json(200, PREVIEW),
      () => problem(404, 'Bulunamadı'),
    );
    renderAt(`/ozet-kapat#${TOKEN}`);
    await userEvent.setup().click(await screen.findByRole('button', { name: 'Özeti kapat' }));

    expect(
      await screen.findByRole('heading', {
        level: 1,
        name: 'Bu bağlantı geçersiz ya da süresi dolmuş.',
      }),
    ).toHaveFocus();
  });

  it.each(['', '#', '#%E0%A4%A'])(
    'bağlantı yoksa ya da çözülemezse ("%s") iken istek gönderilmez ve "geçersiz" sayfası görünür',
    (hash) => {
      const requests = unsubscribeApi(() => json(200, PREVIEW));
      renderAt(`/ozet-kapat${hash}`);

      expect(
        screen.getByRole('heading', {
          level: 1,
          name: 'Bu bağlantı geçersiz ya da süresi dolmuş.',
        }),
      ).toHaveFocus();
      expect(requests).toEqual([]);
    },
  );

  it('önizleme sunucu hatası verirse iken hata ve "Tekrar dene" görünür; yeniden denemede onay gelir', async () => {
    let calls = 0;
    unsubscribeApi(() => {
      calls += 1;
      return calls === 1 ? problem(500, 'x') : json(200, PREVIEW);
    });
    renderAt(`/ozet-kapat#${TOKEN}`);

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Bağlantınızı kontrol edip tekrar deneyin.',
    );
    expect(screen.queryByRole('button', { name: 'Özeti kapat' })).not.toBeInTheDocument();
    await userEvent.setup().click(screen.getByRole('button', { name: 'Tekrar dene' }));
    expect(await screen.findByRole('button', { name: 'Özeti kapat' })).toBeVisible();
  });
});
