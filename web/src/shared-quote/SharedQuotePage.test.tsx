// Spec 0029 — AC-3 (bağlı sürümün alanları; iletişim, sorumlu, durum yok; PDF), AC-5/AC-6 (geçersiz, güncellendi,
// kapalı: teklif ayrıntısı yok), AC-9 (mockup 0029 #musteri-*: yükleniyor · teklif · geçersiz · güncellendi · kapalı ·
// hata · PDF hatası). Oturumsuz; bağlantı fragment'tan okunur ve gövdeyle gönderilir, adrese yazılmaz.
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { session } from '../session/session';
import { deferred, json, mockFetch, problem, type Handler } from '../test/fetch';
import { renderAt } from '../test/render';
import {
  SHARED_CLOSED_TITLE,
  SHARED_ERROR_TITLE,
  SHARED_INVALID_TITLE,
  SHARED_UPDATED_TITLE,
} from './SharedQuotePage';

const TOKEN = 'Qm9yZWFzLWxpbmstOGYzYzJh0d1e7b4c9a2f6e1xyz12';
const OPEN = {
  state: 'open',
  organizationName: 'Boreas Mühendislik A.Ş.',
  number: 'TKF-2026-018',
  revision: 'R1',
  quoteDate: '2026-12-07',
  validUntil: '2027-01-06',
  customerTitle: 'Meltem Turizm Ltd.',
  subject: 'Havuz ısı pompası',
  amount: '195000.00',
  note: 'Fiyata montaj ve ilk yıl bakımı dahildir.',
};

/** Müşteri API'si: görünüm ve PDF; istekleri (yol + gövde) kaydeder. */
function sharedApi(view: Handler, pdf?: Handler) {
  const requests: { path: string; body: unknown }[] = [];
  mockFetch(async (request) => {
    const path = new URL(request.url).pathname;
    requests.push({
      path: `${path}${new URL(request.url).search}`,
      body: await request.clone().json(),
    });
    if (path === '/api/shared-quotes/pdf')
      return (pdf ?? (() => new Response(new Blob(['%PDF']), { status: 200 })))(request);
    return view(request);
  });
  return requests;
}

describe('SharedQuotePage', () => {
  beforeEach(() => {
    session.clear();
  });
  afterEach(() => {
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
  });

  it('geçerli bağlantıda iken kurum adı, teklif no ve sürüm, tarihler, müşteri, konu, KDV hariç tutar ve not görünür; bağlantı gövdede gider', async () => {
    const requests = sharedApi(() => json(200, OPEN));
    renderAt(`/musteri-teklif#${TOKEN}`);

    expect(
      await screen.findByRole('heading', { level: 1, name: 'Teklif TKF-2026-018' }),
    ).toBeVisible();
    expect(screen.getByText('Boreas Mühendislik A.Ş.')).toBeVisible();
    expect(screen.getByText('Sürüm R1')).toBeVisible();
    const terms = screen.getAllByRole('term').map((t) => t.textContent);
    const values = screen.getAllByRole('definition').map((d) => d.textContent);
    expect(terms).toEqual(['Teklif tarihi', 'Geçerlilik tarihi', 'Müşteri', 'Konu']);
    expect(values).toEqual(['07.12.2026', '06.01.2027', 'Meltem Turizm Ltd.', 'Havuz ısı pompası']);
    expect(screen.getByText('₺195.000,00')).toBeVisible();
    expect(screen.getByText('KDV hariç')).toBeVisible();
    expect(screen.getByText('Fiyata montaj ve ilk yıl bakımı dahildir.')).toBeVisible();
    expect(screen.getByRole('button', { name: /PDF indir/ })).toBeEnabled();
    // Uygulama menüsü yok; bağlantı adreste değil gövdede.
    expect(screen.queryByRole('navigation', { name: 'Ana menü' })).not.toBeInTheDocument();
    expect(requests).toEqual([{ path: '/api/shared-quotes/view', body: { token: TOKEN } }]);
  });

  it('geçerlilik ve not yokken iken o satırlar görünmez', async () => {
    sharedApi(() => json(200, { ...OPEN, validUntil: undefined, note: undefined }));
    renderAt(`/musteri-teklif#${TOKEN}`);

    await screen.findByRole('heading', { level: 1, name: 'Teklif TKF-2026-018' });
    expect(screen.queryByText('Geçerlilik tarihi')).not.toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Not' })).not.toBeInTheDocument();
  });

  it('yüklenirken iken iskelet gösterilir', async () => {
    const pending = deferred();
    sharedApi(() => pending.promise);
    renderAt(`/musteri-teklif#${TOKEN}`);

    expect(screen.getByLabelText('Teklif yükleniyor')).toHaveAttribute('aria-busy', 'true');
    pending.resolve(json(200, OPEN));
    expect(
      await screen.findByRole('heading', { level: 1, name: 'Teklif TKF-2026-018' }),
    ).toBeVisible();
  });

  it.each([['404', () => problem(404, 'Kayıt bulunamadı.')]])(
    'geçersiz bağlantıda (%s) iken tek ileti gösterilir, teklif ayrıntısı yoktur',
    async (_name, handler) => {
      sharedApi(handler);
      renderAt(`/musteri-teklif#${TOKEN}`);

      const alert = await screen.findByRole('alert');
      expect(alert).toHaveTextContent(SHARED_INVALID_TITLE);
      expect(alert).toHaveTextContent('Teklifi gönderen kişiden yeni bağlantı isteyin.');
      expect(screen.queryByText(/TKF-/)).not.toBeInTheDocument();
    },
  );

  it('bağlantısız adreste iken istek atılmadan geçersiz iletisi görünür', () => {
    const requests = sharedApi(() => json(200, OPEN));
    renderAt('/musteri-teklif');

    expect(screen.getByRole('alert')).toHaveTextContent(SHARED_INVALID_TITLE);
    expect(requests).toHaveLength(0);
  });

  it.each([
    ['updated', SHARED_UPDATED_TITLE, 'Güncel bağlantıyı teklifi gönderen kişiden isteyin.'],
    ['closed', SHARED_CLOSED_TITLE, 'Sorunuz varsa teklifi gönderen kişiyle iletişime geçin.'],
  ])(
    'teklif %s iken ileti ve kurum adı görünür; numara, tutar, PDF yoktur',
    async (state, title, text) => {
      sharedApi(() => json(200, { state, organizationName: 'Boreas Mühendislik A.Ş.' }));
      renderAt(`/musteri-teklif#${TOKEN}`);

      const status = await screen.findByRole('status');
      expect(status).toHaveTextContent(title);
      expect(status).toHaveTextContent(text);
      expect(screen.getByText('Boreas Mühendislik A.Ş.')).toBeVisible();
      expect(screen.queryByText(/TKF-|₺/)).not.toBeInTheDocument();
      expect(screen.queryByRole('button', { name: /PDF/ })).not.toBeInTheDocument();
    },
  );

  it('sunucu hatasında iken "Teklif şu an açılamıyor" ve "Tekrar dene" görünür; tekrar dene yeniden ister', async () => {
    let calls = 0;
    sharedApi(() => {
      calls += 1;
      return calls === 1 ? problem(500, 'NullReferenceException') : json(200, OPEN);
    });
    renderAt(`/musteri-teklif#${TOKEN}`);

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent(SHARED_ERROR_TITLE);
    expect(alert).not.toHaveTextContent('NullReference');
    await userEvent.setup().click(screen.getByRole('button', { name: 'Tekrar dene' }));

    expect(
      await screen.findByRole('heading', { level: 1, name: 'Teklif TKF-2026-018' }),
    ).toBeVisible();
  });

  it('"PDF indir" iken bağlı sürümün belgesini gövdedeki bağlantıyla ister; hata olursa ileti ve tekrar dene', async () => {
    let pdfCalls = 0;
    const requests = sharedApi(
      () => json(200, OPEN),
      () => {
        pdfCalls += 1;
        return pdfCalls === 1
          ? problem(500, 'Sunucu')
          : new Response(new Blob(['%PDF']), {
              status: 200,
              headers: { 'Content-Type': 'application/pdf' },
            });
      },
    );
    const names: string[] = [];
    vi.stubGlobal(
      'URL',
      class extends URL {
        static override createObjectURL = () => 'blob:pdf';
        static override revokeObjectURL = () => undefined;
      },
    );
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (
      this: HTMLAnchorElement,
    ) {
      names.push(this.download);
    });
    const user = userEvent.setup();
    renderAt(`/musteri-teklif#${TOKEN}`);

    await user.click(await screen.findByRole('button', { name: /PDF indir/ }));
    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('PDF oluşturulamadı. Tekrar deneyin.');
    await user.click(screen.getByRole('button', { name: 'Tekrar dene' }));

    await waitFor(() => {
      expect(names).toEqual(['TKF-2026-018-R1.pdf']);
    });
    expect(requests.filter((r) => r.path === '/api/shared-quotes/pdf').map((r) => r.body)).toEqual([
      { token: TOKEN },
      { token: TOKEN },
    ]);
  });

  it('aynı sekmede yalnız # değiştiğinde iken yeni bağlantıyı okur ve onun durumunu gösterir (review 1 L-2)', async () => {
    const OTHER = 'Yenilenmis-baglanti-0000000000000000000000';
    const requests = sharedApi(async (request) => {
      const body = (await request.clone().json()) as { token: string };
      return body.token === OTHER ? json(200, OPEN) : problem(404, 'Kayıt bulunamadı.');
    });
    renderAt(`/musteri-teklif#${TOKEN}`);
    expect(await screen.findByRole('alert')).toHaveTextContent(SHARED_INVALID_TITLE);

    window.location.hash = OTHER;
    // Aynı bağlantı için ikinci olay durumu sıfırlamamalı.
    window.dispatchEvent(new HashChangeEvent('hashchange'));
    window.dispatchEvent(new HashChangeEvent('hashchange'));

    expect(
      await screen.findByRole('heading', { level: 1, name: 'Teklif TKF-2026-018' }),
    ).toBeVisible();
    expect(screen.queryByText(SHARED_INVALID_TITLE)).not.toBeInTheDocument();
    expect(requests.map((r) => r.body)).toEqual([{ token: TOKEN }, { token: OTHER }]);
  });

  it('eski bağlantının yanıtı bağlantı değiştikten sonra gelirse iken yok sayılır; ekran yeni bağlantının durumunda kalır (review 2 I-1)', async () => {
    const OTHER = 'Yenilenmis-baglanti-0000000000000000000000';
    const first = deferred();
    sharedApi(async (request) => {
      const body = (await request.clone().json()) as { token: string };
      return body.token === OTHER ? json(200, OPEN) : first.promise;
    });
    renderAt(`/musteri-teklif#${TOKEN}`);
    expect(screen.getByLabelText('Teklif yükleniyor')).toBeVisible();

    window.location.hash = OTHER;
    window.dispatchEvent(new HashChangeEvent('hashchange'));
    expect(
      await screen.findByRole('heading', { level: 1, name: 'Teklif TKF-2026-018' }),
    ).toBeVisible();

    // Eski bağlantının (geçersiz) yanıtı şimdi gelir: ekran değişmemeli.
    first.resolve(problem(404, 'Kayıt bulunamadı.'));
    await new Promise((resolve) => setTimeout(resolve, 50));

    expect(screen.getByRole('heading', { level: 1, name: 'Teklif TKF-2026-018' })).toBeVisible();
    expect(screen.queryByText(SHARED_INVALID_TITLE)).not.toBeInTheDocument();
  });
});
