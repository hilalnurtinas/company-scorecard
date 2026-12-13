// Spec 0029 — AC-2 (yalnız GÖNDERİLDİ; neden metni; Finans/Görüntüleyici salt okunur), AC-9 (mockup 0029
// #teklif-baglanti-*: yok · oluşturuluyor · hazır · etkin · geri alma onayı · hata · revizyonda · Görüntüleyici;
// "Kopyalandı" ve hatalar duyurulur).
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { deferred, json, mockFetch, problem, type Handler } from '../test/fetch';
import { signIn } from '../test/render';
import {
  QuoteShareLinkSection,
  SHARE_COPY_FAILED,
  SHARE_CREATE_ERROR,
  SHARE_INTRO,
  SHARE_LOAD_ERROR,
  SHARE_ONCE_NOTE,
  SHARE_REVOKE_CONFIRM,
  SHARE_REVOKE_ERROR,
} from './QuoteShareLinkSection';

const ID = 'c0000041-0000-4000-8000-000000000041';
const LINK_PATH = `/api/quotes/${ID}/share-link`;
const TOKEN = 'Qm9yZWFzLWxpbmstOGYzYzJh0d1e7b4c9a2f6e1xyz12';
const ACTIVE = {
  revision: 'R1',
  createdAt: '2026-12-13T07:30:00Z',
  expiresAt: '2027-01-12T07:30:00Z',
  createdByName: 'Ayşe Demir',
};
const CREATED = {
  token: TOKEN,
  revision: 'R1',
  createdAt: ACTIVE.createdAt,
  expiresAt: ACTIVE.expiresAt,
};

function noContent(): Response {
  return new Response(null, { status: 204 });
}

/** Bağlantı API'si: GET durumu, POST oluşturma, DELETE geri alma; istekleri kaydeder. */
function linkApi(options: { get?: Handler; post?: Handler; del?: Handler } = {}) {
  const requests: { method: string; path: string }[] = [];
  const spy = mockFetch((request) => {
    requests.push({ method: request.method, path: new URL(request.url).pathname });
    if (request.method === 'POST') return (options.post ?? (() => json(200, CREATED)))(request);
    if (request.method === 'DELETE') return (options.del ?? (() => noContent()))(request);
    return (options.get ?? (() => noContent()))(request);
  });
  return { requests, spy };
}

function renderSection(status: string, canWrite = true) {
  return render(
    <QuoteShareLinkSection quote={{ id: ID, status: status as never }} canWrite={canWrite} />,
  );
}

describe('QuoteShareLinkSection', () => {
  beforeEach(() => {
    signIn();
  });
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it.each([
    ['draft', 'Teklif gönderilince müşteri bağlantısı oluşturabilirsiniz.'],
    [
      'revised',
      'Teklif revizyonda. Revizyon gönderilince yeni sürüm için bağlantı oluşturabilirsiniz.',
    ],
    ['won', 'Teklif kapandı; müşteri bağlantısı oluşturulamaz.'],
    ['lost', 'Teklif kapandı; müşteri bağlantısı oluşturulamaz.'],
    ['abandoned', 'Teklif kapandı; müşteri bağlantısı oluşturulamaz.'],
  ])('%s teklifte iken nedeni gösterir, düğme ve istek yoktur', (status, reason) => {
    const { requests } = linkApi();
    renderSection(status);

    expect(screen.getByRole('heading', { name: 'Müşteri bağlantısı' })).toBeVisible();
    expect(screen.getByText(reason)).toBeVisible();
    expect(screen.queryByRole('button')).not.toBeInTheDocument();
    expect(requests).toHaveLength(0);
  });

  it('GÖNDERİLDİ teklifte bağlantı yokken iken tanıtım ve "Bağlantı oluştur" görünür; oluştururken pasif ve "Oluşturuluyor…"; sonra bağlantı bir kez görünür ve kopyalanır', async () => {
    const pending = deferred();
    const { requests } = linkApi({ post: () => pending.promise });
    // userEvent kendi pano sahtesini kurar; kopyalanan değer oradan okunur.
    const user = userEvent.setup();
    renderSection('sent');

    const create = await screen.findByRole('button', { name: 'Bağlantı oluştur' });
    expect(screen.getByText(SHARE_INTRO)).toBeVisible();
    await user.click(create);

    const busy = screen.getByRole('button', { name: 'Oluşturuluyor…' });
    expect(busy).toBeDisabled();
    pending.resolve(json(200, CREATED));
    const input = await screen.findByRole('textbox', { name: 'Müşteri bağlantısı' });
    expect(input).toHaveValue(`${window.location.origin}/musteri-teklif#${TOKEN}`);
    expect(input).toHaveAttribute('readonly');
    expect(screen.getByText(SHARE_ONCE_NOTE)).toBeVisible();
    expect(screen.getByRole('status')).toBeEmptyDOMElement();

    await user.click(screen.getByRole('button', { name: 'Bağlantıyı kopyala' }));

    expect(await navigator.clipboard.readText()).toBe(
      `${window.location.origin}/musteri-teklif#${TOKEN}`,
    );
    expect(screen.getByRole('status')).toHaveTextContent('Kopyalandı');
    expect(requests.map((r) => `${r.method} ${r.path}`)).toEqual([
      `GET ${LINK_PATH}`,
      `POST ${LINK_PATH}`,
    ]);
  });

  it('pano izni yokken iken "Kopyalandı" yerine "Kopyalanamadı…" duyurulur ve bağlantı seçili kalır (review 1 L-1)', async () => {
    linkApi();
    const user = userEvent.setup();
    renderSection('sent');
    await user.click(await screen.findByRole('button', { name: 'Bağlantı oluştur' }));
    const input = await screen.findByRole('textbox', { name: 'Müşteri bağlantısı' });
    vi.spyOn(navigator.clipboard, 'writeText').mockRejectedValue(new Error('izin yok'));

    await user.click(screen.getByRole('button', { name: 'Bağlantıyı kopyala' }));

    expect(screen.getByRole('status')).toHaveTextContent(SHARE_COPY_FAILED);
    expect(screen.getByRole('status')).not.toHaveTextContent('Kopyalandı');
    expect(input).toHaveFocus();
    expect((input as HTMLInputElement).selectionStart).toBe(0);
    expect((input as HTMLInputElement).selectionEnd).toBe((input as HTMLInputElement).value.length);
  });

  it('etkin bağlantıda iken durum, sürüm, oluşturma, oluşturan ve son geçerlilik görünür; bağlantının kendisi görünmez', async () => {
    linkApi({ get: () => json(200, ACTIVE) });
    renderSection('sent');

    const terms = await screen.findAllByRole('term');
    expect(terms.map((t) => t.textContent)).toEqual(['Durum', 'Oluşturma', 'Son geçerlilik']);
    expect(screen.getAllByRole('definition').map((d) => d.textContent)).toEqual([
      'Etkin · R1',
      '13.12.2026 · Ayşe Demir',
      '12.01.2027',
    ]);
    expect(screen.queryByRole('textbox')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Yeni bağlantı' })).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Bağlantıyı geri al' })).toBeEnabled();
  });

  it('"Yeni bağlantı" iken yeni bağlantı oluşturur ve bir kez gösterir', async () => {
    const { requests } = linkApi({ get: () => json(200, ACTIVE) });
    renderSection('sent');

    await userEvent.setup().click(await screen.findByRole('button', { name: 'Yeni bağlantı' }));

    expect(await screen.findByRole('textbox', { name: 'Müşteri bağlantısı' })).toBeVisible();
    expect(requests.filter((r) => r.method === 'POST')).toHaveLength(1);
  });

  it('geri alma onayı iken uyarıyı gösterir; "Vazgeç" geri döner, "Geri al" bağlantıyı kaldırır', async () => {
    const { requests } = linkApi({ get: () => json(200, ACTIVE) });
    const user = userEvent.setup();
    renderSection('sent');

    await user.click(await screen.findByRole('button', { name: 'Bağlantıyı geri al' }));
    const confirm = screen.getByRole('alertdialog', { name: 'Bağlantıyı geri al' });
    expect(confirm).toHaveTextContent(SHARE_REVOKE_CONFIRM);
    await user.click(within(confirm).getByRole('button', { name: 'Vazgeç' }));
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument();
    expect(requests.filter((r) => r.method === 'DELETE')).toHaveLength(0);

    await user.click(screen.getByRole('button', { name: 'Bağlantıyı geri al' }));
    await user.click(
      within(screen.getByRole('alertdialog', { name: 'Bağlantıyı geri al' })).getByRole('button', {
        name: 'Geri al',
      }),
    );

    expect(await screen.findByRole('button', { name: 'Bağlantı oluştur' })).toBeVisible();
    expect(requests.filter((r) => r.method === 'DELETE').map((r) => r.path)).toEqual([LINK_PATH]);
  });

  it('oluşturma ve geri alma başarısız olduğunda iken hata iletisi duyurulur, teknik ayrıntı görünmez', async () => {
    linkApi({ post: () => problem(500, 'NullReferenceException') });
    const user = userEvent.setup();
    const { unmount } = renderSection('sent');

    await user.click(await screen.findByRole('button', { name: 'Bağlantı oluştur' }));

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent(SHARE_CREATE_ERROR);
    expect(alert).not.toHaveTextContent('NullReference');
    unmount();

    linkApi({ get: () => json(200, ACTIVE), del: () => problem(500, 'Sunucu') });
    renderSection('sent');
    await user.click(await screen.findByRole('button', { name: 'Bağlantıyı geri al' }));
    await user.click(screen.getByRole('button', { name: 'Geri al' }));
    expect(await screen.findByRole('alert')).toHaveTextContent(SHARE_REVOKE_ERROR);
  });

  it('durum yüklenemediğinde iken "Tekrar dene" yeniden ister', async () => {
    let calls = 0;
    linkApi({
      get: () => {
        calls += 1;
        return calls === 1 ? problem(500, 'Sunucu') : json(200, ACTIVE);
      },
    });
    renderSection('sent');

    expect(await screen.findByText(SHARE_LOAD_ERROR)).toBeVisible();
    await userEvent.setup().click(screen.getByRole('button', { name: 'Tekrar dene' }));

    expect(await screen.findByText('Etkin · R1')).toBeVisible();
  });

  it('Finans/Görüntüleyici iken durum görünür, düğme yoktur; bağlantı yoksa bunu söyler', async () => {
    linkApi({ get: () => json(200, ACTIVE) });
    const { unmount } = renderSection('sent', false);

    expect(await screen.findByText('Etkin · R1')).toBeVisible();
    expect(screen.queryByRole('button')).not.toBeInTheDocument();
    unmount();

    linkApi();
    renderSection('sent', false);
    expect(await screen.findByText('Etkin müşteri bağlantısı yok.')).toBeVisible();
    expect(screen.queryByRole('button')).not.toBeInTheDocument();
  });

  it('yüklenirken iken iskelet gösterilir', async () => {
    const pending = deferred();
    linkApi({ get: () => pending.promise });
    renderSection('sent');

    expect(screen.getByLabelText('Bağlantı durumu yükleniyor')).toHaveAttribute(
      'aria-busy',
      'true',
    );
    pending.resolve(noContent());
    await waitFor(() => {
      expect(screen.getByRole('button', { name: 'Bağlantı oluştur' })).toBeVisible();
    });
  });
});
