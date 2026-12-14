// Spec 0030 — AC-7 (panelin "Müşteri kararı" bölümü: bekleniyor · onaylandı · reddedildi gerekçeli/gerekçesiz ·
// Görüntüleyici; yol gösterici metin yalnız Sahip/Satış'a ve yalnız GÖNDERİLDİ'de; geçmiş kararlar revizyondan sonra da
// görünür), AC-10 (mockup 0030 #panel-*). Kararı içeride düzenleyen ya da silen bir kontrol yoktur.
import { render, screen } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { json, mockFetch, problem } from '../test/fetch';
import { signIn } from '../test/render';
import {
  DECISION_HINT_APPROVED,
  DECISION_HINT_REJECTED,
  QuoteDecisionSection,
} from './QuoteDecisionSection';

const ID = 'c0000041-0000-4000-8000-000000000041';
const PATH = `/api/quotes/${ID}/customer-decisions`;
const APPROVED = {
  kind: 'approved',
  revision: 'R1',
  name: 'Can Yıldız',
  decidedAt: '2026-12-13T11:20:00Z',
};
const REJECTED = {
  kind: 'rejected',
  revision: 'R1',
  name: 'Can Yıldız',
  reason: 'Bütçemiz bu yıl için ₺170.000 ile sınırlı.',
  decidedAt: '2026-12-13T11:20:00Z',
};

function decisionsApi(body: unknown, status = 200) {
  const paths: string[] = [];
  mockFetch((request) => {
    paths.push(new URL(request.url).pathname);
    return status === 200 ? json(200, body) : problem(status, 'Hata');
  });
  return paths;
}

function renderSection(status: string, canAct: boolean, currentRevision = 'R1') {
  return render(
    <QuoteDecisionSection
      quote={{ id: ID, status: status as never, currentRevision, version: 1 }}
      canAct={canAct}
    />,
  );
}

function pairs() {
  const terms = screen.getAllByRole('term').map((t) => t.textContent);
  const values = screen.getAllByRole('definition').map((d) => d.textContent);
  return terms.map((term, i) => [term, values[i]]);
}

describe('QuoteDecisionSection', () => {
  beforeEach(() => {
    signIn();
  });
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('karar beklenirken iken "Bekleniyor · R1" görünür', async () => {
    const paths = decisionsApi({ decisions: [], waitingRevision: 'R1' });
    renderSection('sent', true);

    expect(await screen.findByRole('heading', { name: 'Müşteri kararı' })).toBeVisible();
    expect(pairs()).toEqual([['Durum', 'Bekleniyor · R1']]);
    expect(paths).toEqual([PATH]);
  });

  it('onaylanmışken iken karar, tarih, onaylayan ve Sahip/Satış için "Kazanıldı" yönlendirmesi görünür; düğme yok', async () => {
    decisionsApi({ decisions: [APPROVED] });
    renderSection('sent', true);

    await screen.findByRole('heading', { name: 'Müşteri kararı' });
    expect(pairs()).toEqual([
      ['Karar', 'Onayladı · R1'],
      ['Tarih', '13.12.2026 14:20'],
      ['Onaylayan', 'Can Yıldız'],
    ]);
    expect(screen.getByText(DECISION_HINT_APPROVED)).toBeVisible();
    expect(screen.queryByRole('button')).not.toBeInTheDocument();
  });

  it('gerekçeyle reddedilmişken iken gerekçe ve "Revize et"/"Kaybedildi" yönlendirmesi görünür', async () => {
    decisionsApi({ decisions: [REJECTED] });
    renderSection('sent', true);

    await screen.findByRole('heading', { name: 'Müşteri kararı' });
    expect(pairs()).toEqual([
      ['Karar', 'Reddetti · R1'],
      ['Tarih', '13.12.2026 14:20'],
      ['Reddeden', 'Can Yıldız'],
      ['Gerekçe', REJECTED.reason],
    ]);
    expect(screen.getByText(DECISION_HINT_REJECTED)).toBeVisible();
  });

  it('gerekçesiz reddedilmişken iken gerekçe "—" görünür', async () => {
    decisionsApi({ decisions: [{ ...REJECTED, reason: undefined }] });
    renderSection('sent', true);

    await screen.findByRole('heading', { name: 'Müşteri kararı' });
    expect(pairs().at(-1)).toEqual(['Gerekçe', '—']);
  });

  it('Görüntüleyici/Finans için iken karar görünür, yönlendirme metni görünmez', async () => {
    decisionsApi({ decisions: [APPROVED] });
    renderSection('sent', false);

    expect(await screen.findByText('Can Yıldız')).toBeVisible();
    expect(screen.queryByText(DECISION_HINT_APPROVED)).not.toBeInTheDocument();
  });

  it('teklif revize edilip kapanmışken iken geçmiş karar görünür, yönlendirme görünmez', async () => {
    decisionsApi({ decisions: [{ ...APPROVED, revision: 'R0' }] });
    renderSection('lost', true, 'R1');

    expect(await screen.findByText('Onayladı')).toBeVisible();
    expect(pairs()[0]).toEqual(['Karar', 'Onayladı · R0']);
    expect(screen.queryByText(DECISION_HINT_APPROVED)).not.toBeInTheDocument();
  });

  it('HTML içeren ad ve gerekçe iken düz metin görünür', async () => {
    decisionsApi({
      decisions: [{ ...REJECTED, name: '<b>Can</b>', reason: '<img src=x onerror=alert(1)>' }],
    });
    renderSection('sent', true);

    expect(await screen.findByText('<b>Can</b>')).toBeVisible();
    expect(screen.getByText('<img src=x onerror=alert(1)>')).toBeVisible();
    expect(document.querySelector('img')).toBeNull();
  });

  it('karar ve bekleyen sürüm yokken ya da yükleme başarısızken iken bölüm görünmez', async () => {
    const paths = decisionsApi({ decisions: [] });
    const { unmount } = renderSection('sent', true);
    await vi.waitFor(() => {
      expect(paths).toHaveLength(1);
    });
    expect(screen.queryByRole('heading', { name: 'Müşteri kararı' })).not.toBeInTheDocument();
    unmount();

    const failed = decisionsApi(null, 500);
    renderSection('sent', true);
    await vi.waitFor(() => {
      expect(failed).toHaveLength(1);
    });
    expect(screen.queryByRole('heading', { name: 'Müşteri kararı' })).not.toBeInTheDocument();
  });
});
