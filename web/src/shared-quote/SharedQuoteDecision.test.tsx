// Spec 0030 — müşteri kararı: AC-1/AC-2 (onay, red; istek yalnız bağlantı + karar + ad + (redde) gerekçe + kutu),
// AC-3 (doğrulama; HTML düz metin), AC-4 (zaten verilmiş), AC-5 (artık açık değil, geçersiz bağlantı), AC-10 (mockup 0030
// #musteri-*: karar · onay formu · red formu · doğrulama hatası · gönderiliyor · gönderme hatası · onaylandı ·
// reddedildi · karar zaten verilmiş; hatalar ve sonuç duyurulur; hata sonrası değerler korunur).
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { session } from '../session/session';
import { deferred, json, mockFetch, problem, type Handler } from '../test/fetch';
import { renderAt } from '../test/render';
import {
  DECISION_AFTER,
  DECISION_ALREADY,
  DECISION_CONFIRM_REQUIRED,
  DECISION_INTRO,
  DECISION_NAME_REQUIRED,
  DECISION_REASON_INVALID,
  DECISION_SEND_ERROR,
} from './SharedQuoteDecision';
import { SHARED_INVALID_TITLE, SHARED_UPDATED_TITLE } from './SharedQuotePage';

const TOKEN = 'Qm9yZWFzLWxpbmstOGYzYzJh0d1e7b4c9a2f6e1xyz12';
const OPEN = {
  state: 'open',
  organizationName: 'Boreas Mühendislik A.Ş.',
  number: 'TKF-2026-018',
  revision: 'R1',
  quoteDate: '2026-12-07',
  customerTitle: 'Meltem Turizm Ltd.',
  subject: 'Havuz ısı pompası',
  amount: '195000.00',
};
const DECIDED_AT = '2026-12-13T11:20:00Z'; // İstanbul 14:20
const REASON = 'Bütçemiz bu yıl için ₺170.000 ile sınırlı.';

function withDecision(kind: 'approved' | 'rejected', name = 'Can Yıldız', reason?: string) {
  return {
    ...OPEN,
    decision: { kind, decidedAt: DECIDED_AT, name, revision: 'R1', ...(reason ? { reason } : {}) },
  };
}

/** Görünüm ve karar uçları; karar isteklerinin gövdesini kaydeder. */
function decisionApi(decide: Handler, view: unknown = OPEN) {
  const bodies: unknown[] = [];
  mockFetch(async (request) => {
    const path = new URL(request.url).pathname;
    if (path === '/api/shared-quotes/decision') {
      bodies.push(await request.clone().json());
      return decide(request);
    }
    return json(200, view);
  });
  return bodies;
}

async function openForm(kind: 'Onayla' | 'Reddet') {
  const user = userEvent.setup();
  renderAt(`/musteri-teklif#${TOKEN}`);
  await user.click(await screen.findByRole('button', { name: kind }));
  return user;
}

describe('SharedQuoteDecision', () => {
  beforeEach(() => {
    session.clear();
  });
  afterEach(() => {
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
  });

  it('açık teklifte iken "Kararınız" bölümü tanıtım metni, Onayla ve Reddet ile görünür', async () => {
    decisionApi(() => json(200, {}));
    renderAt(`/musteri-teklif#${TOKEN}`);

    expect(await screen.findByRole('heading', { name: 'Kararınız' })).toBeVisible();
    expect(screen.getByText(DECISION_INTRO('R1'))).toBeVisible();
    expect(screen.getByRole('button', { name: 'Onayla' })).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Reddet' })).toBeEnabled();
  });

  it('onay formunda boş gönderilince iken alan iletileri görünür, alanlar işaretlenir ve istek gitmez', async () => {
    const bodies = decisionApi(() => json(200, {}));
    const user = await openForm('Onayla');

    expect(screen.getByRole('heading', { name: 'Teklifi onaylıyorsunuz' })).toBeVisible();
    expect(screen.getByLabelText('Ad soyad')).toHaveFocus();
    expect(screen.queryByLabelText('Gerekçe (isteğe bağlı)')).not.toBeInTheDocument();
    expect(
      screen.getByText('Teklifi (TKF-2026-018, R1, ₺195.000,00 KDV hariç) okudum.'),
    ).toBeVisible();
    await user.click(screen.getByRole('button', { name: 'Onayı gönder' }));

    expect(screen.getByText(DECISION_NAME_REQUIRED)).toBeVisible();
    expect(screen.getByText(DECISION_CONFIRM_REQUIRED)).toBeVisible();
    expect(screen.getByLabelText('Ad soyad')).toHaveAttribute('aria-invalid', 'true');
    expect(screen.getByLabelText('Ad soyad')).toHaveAccessibleDescription(DECISION_NAME_REQUIRED);
    expect(screen.getByRole('checkbox')).toHaveAttribute('aria-invalid', 'true');
    expect(bodies).toHaveLength(0);
  });

  it('onay gönderilince iken gövdede yalnız bağlantı, karar, ad ve kutu gider; "Onayınız alındı" sonucu odak alır', async () => {
    const bodies = decisionApi(() =>
      json(200, { outcome: 'recorded', page: withDecision('approved') }),
    );
    const user = await openForm('Onayla');

    await user.type(screen.getByLabelText('Ad soyad'), '  Can Yıldız ');
    await user.click(screen.getByRole('checkbox'));
    await user.click(screen.getByRole('button', { name: 'Onayı gönder' }));

    const heading = await screen.findByRole('heading', { name: 'Onayınız alındı' });
    expect(heading).toHaveFocus();
    expect(screen.getByText('13.12.2026 14:20 · Can Yıldız · R1')).toBeVisible();
    expect(screen.getByText(DECISION_AFTER)).toBeVisible();
    expect(screen.queryByRole('button', { name: 'Onayla' })).not.toBeInTheDocument();
    expect(bodies).toEqual([
      { token: TOKEN, decision: 'approve', name: '  Can Yıldız ', confirmed: true },
    ]);
  });

  it('red formunda iken gerekçe sayacı ilerler; gönderilince gerekçe gider ve "Reddiniz alındı" ile "Gerekçeniz" görünür', async () => {
    const bodies = decisionApi(() =>
      json(200, { outcome: 'recorded', page: withDecision('rejected', 'Can Yıldız', REASON) }),
    );
    const user = await openForm('Reddet');

    expect(screen.getByRole('heading', { name: 'Teklifi reddediyorsunuz' })).toBeVisible();
    expect(screen.getByText('0 / 500')).toBeVisible();
    await user.type(screen.getByLabelText('Ad soyad'), 'Can Yıldız');
    await user.type(screen.getByLabelText('Gerekçe (isteğe bağlı)'), REASON);
    expect(screen.getByText(`${String(REASON.length)} / 500`)).toBeVisible();
    expect(screen.getByLabelText('Gerekçe (isteğe bağlı)')).toHaveAttribute('maxlength', '500');
    await user.click(screen.getByRole('checkbox'));
    await user.click(screen.getByRole('button', { name: 'Reddi gönder' }));

    expect(await screen.findByRole('heading', { name: 'Reddiniz alındı' })).toBeVisible();
    expect(screen.getByRole('heading', { name: 'Gerekçeniz' })).toBeVisible();
    expect(screen.getByText(REASON)).toBeVisible();
    expect(bodies).toEqual([
      { token: TOKEN, decision: 'reject', name: 'Can Yıldız', reason: REASON, confirmed: true },
    ]);
  });

  it('gönderilirken iken düğme "Gönderiliyor…" ve pasif, alanlar kilitli', async () => {
    const pending = deferred();
    decisionApi(() => pending.promise);
    const user = await openForm('Onayla');
    await user.type(screen.getByLabelText('Ad soyad'), 'Can Yıldız');
    await user.click(screen.getByRole('checkbox'));
    await user.click(screen.getByRole('button', { name: 'Onayı gönder' }));

    const busy = await screen.findByRole('button', { name: 'Gönderiliyor…' });
    expect(busy).toBeDisabled();
    expect(busy).toHaveAttribute('aria-busy', 'true');
    expect(screen.getByLabelText('Ad soyad')).toBeDisabled();
    expect(screen.getByRole('checkbox')).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Vazgeç' })).toBeDisabled();
    pending.resolve(json(200, { outcome: 'recorded', page: withDecision('approved') }));
    await screen.findByRole('heading', { name: 'Onayınız alındı' });
  });

  it('gönderme hatasında iken hata duyurulur ve girilen değerler korunur', async () => {
    decisionApi(() => problem(500, 'Sunucu hatası'));
    const user = await openForm('Reddet');
    await user.type(screen.getByLabelText('Ad soyad'), 'Can Yıldız');
    await user.type(screen.getByLabelText('Gerekçe (isteğe bağlı)'), 'Pahalı');
    await user.click(screen.getByRole('checkbox'));
    await user.click(screen.getByRole('button', { name: 'Reddi gönder' }));

    expect(await screen.findByRole('alert')).toHaveTextContent(DECISION_SEND_ERROR);
    expect(screen.getByLabelText('Ad soyad')).toHaveValue('Can Yıldız');
    expect(screen.getByLabelText('Gerekçe (isteğe bağlı)')).toHaveValue('Pahalı');
    expect(screen.getByRole('checkbox')).toBeChecked();
    expect(screen.getByRole('button', { name: 'Reddi gönder' })).toBeEnabled();
    // Odak gövdeye düşmez: yeniden denemek için gönder düğmesine döner (VERIFY 1 F-5).
    expect(screen.getByRole('button', { name: 'Reddi gönder' })).toHaveFocus();
  });

  it('karar zaten verilmişken iken "Bu teklif için karar zaten verilmiş." ve mevcut karar görünür', async () => {
    decisionApi(() =>
      json(200, { outcome: 'already_decided', page: withDecision('approved', 'Başka Kişi') }),
    );
    const user = await openForm('Reddet');
    await user.type(screen.getByLabelText('Ad soyad'), 'Can Yıldız');
    await user.click(screen.getByRole('checkbox'));
    await user.click(screen.getByRole('button', { name: 'Reddi gönder' }));

    expect(await screen.findByText(DECISION_ALREADY)).toBeVisible();
    expect(screen.getByRole('heading', { name: 'Onayınız alındı' })).toBeVisible();
    expect(screen.getByText('13.12.2026 14:20 · Başka Kişi · R1')).toBeVisible();
  });

  it('teklif artık açık değilken iken sayfa "güncellendi" iletisine döner; teklif ve form görünmez', async () => {
    decisionApi(() =>
      json(200, {
        outcome: 'not_open',
        page: { state: 'updated', organizationName: OPEN.organizationName },
      }),
    );
    const user = await openForm('Onayla');
    await user.type(screen.getByLabelText('Ad soyad'), 'Can Yıldız');
    await user.click(screen.getByRole('checkbox'));
    await user.click(screen.getByRole('button', { name: 'Onayı gönder' }));

    expect(await screen.findByRole('heading', { name: SHARED_UPDATED_TITLE })).toBeVisible();
    expect(screen.queryByText('TKF-2026-018', { exact: false })).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Ad soyad')).not.toBeInTheDocument();
  });

  it('bağlantı geçersizleşmişken iken (404) geçersiz bağlantı iletisi görünür', async () => {
    decisionApi(() => problem(404, 'Kayıt bulunamadı.'));
    const user = await openForm('Onayla');
    await user.type(screen.getByLabelText('Ad soyad'), 'Can Yıldız');
    await user.click(screen.getByRole('checkbox'));
    await user.click(screen.getByRole('button', { name: 'Onayı gönder' }));

    expect(await screen.findByRole('heading', { name: SHARED_INVALID_TITLE })).toBeVisible();
  });

  it('sunucu alan hatası döndürünce iken ileti ilgili alanın altında görünür', async () => {
    decisionApi(() =>
      json(400, {
        title: 'Doğrulama hatası',
        status: 400,
        errors: { name: ['Ad soyad en çok 100 karakter olabilir ve satır sonu içeremez.'] },
      }),
    );
    const user = await openForm('Onayla');
    await user.type(screen.getByLabelText('Ad soyad'), 'Can');
    await user.click(screen.getByRole('checkbox'));
    await user.click(screen.getByRole('button', { name: 'Onayı gönder' }));

    expect(
      await screen.findByText('Ad soyad en çok 100 karakter olabilir ve satır sonu içeremez.'),
    ).toBeVisible();
    expect(screen.getByLabelText('Ad soyad')).toHaveAttribute('aria-invalid', 'true');
  });

  it('gerekçede kontrol karakteri varken iken ileti alanın altında görünür ve istek gitmez', async () => {
    const bodies = decisionApi(() => json(200, {}));
    const user = await openForm('Reddet');
    await user.type(screen.getByLabelText('Ad soyad'), 'Can');
    // Klavyeden yazılamayan karakter: yapıştırma ile gelir.
    await user.click(screen.getByLabelText('Gerekçe (isteğe bağlı)'));
    await user.paste('a\u0000b');
    await user.click(screen.getByRole('checkbox'));
    await user.click(screen.getByRole('button', { name: 'Reddi gönder' }));

    expect(screen.getByText(DECISION_REASON_INVALID)).toBeVisible();
    expect(screen.getByLabelText('Gerekçe (isteğe bağlı)')).toHaveAttribute('aria-invalid', 'true');
    expect(bodies).toHaveLength(0);
  });

  it('"Vazgeç" seçilince iken seçim adımına döner, odak "Onayla"ya gelir ve istek gitmez', async () => {
    const bodies = decisionApi(() => json(200, {}));
    const user = await openForm('Reddet');
    await user.type(screen.getByLabelText('Ad soyad'), 'Can');
    await user.click(screen.getByRole('button', { name: 'Vazgeç' }));

    await waitFor(() => {
      expect(screen.getByRole('button', { name: 'Onayla' })).toHaveFocus();
    });
    expect(screen.queryByLabelText('Ad soyad')).not.toBeInTheDocument();
    expect(bodies).toHaveLength(0);
  });

  it('karar verilmiş teklif açılınca iken sonuç görünür, form görünmez; HTML içeren ad ve gerekçe düz metindir', async () => {
    decisionApi(
      () => json(200, {}),
      withDecision('rejected', '<b>Can</b>', '<img src=x onerror=alert(1)>'),
    );
    renderAt(`/musteri-teklif#${TOKEN}`);

    expect(await screen.findByRole('heading', { name: 'Reddiniz alındı' })).toBeVisible();
    expect(screen.getByText('13.12.2026 14:20 · <b>Can</b> · R1')).toBeVisible();
    expect(screen.getByText('<img src=x onerror=alert(1)>')).toBeVisible();
    expect(document.querySelector('img')).toBeNull();
    expect(Array.from(document.querySelectorAll('b')).some((b) => b.textContent === 'Can')).toBe(
      false,
    );
    expect(screen.queryByRole('button', { name: 'Onayla' })).not.toBeInTheDocument();
    expect(screen.queryByText(DECISION_ALREADY)).not.toBeInTheDocument();
    // İlk açılışta odak sonuca taşınmaz: okuma teklif içeriğinden başlar (review 1 L-1).
    expect(screen.getByRole('heading', { name: 'Reddiniz alındı' })).not.toHaveFocus();
  });
});
