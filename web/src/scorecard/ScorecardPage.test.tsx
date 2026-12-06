import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { deferred, json, mockFetch, ORGANIZATION, problem } from '../test/fetch';
import { freezeClock, renderAt, signIn } from '../test/render';

const KPI_TITLES = [
  'Hedef → gerçekleşme',
  'Açık teklif hattı',
  'Bu ay gelir − gider',
  'Geciken tahsilat',
];

describe('ScorecardPage', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('veri yokken iken dört kahraman kartı "—" ile ve "Henüz veri yok" durumunu gösterir', async () => {
    mockFetch(() => json(200, ORGANIZATION));
    renderAt('/');

    expect(await screen.findByRole('heading', { name: 'Henüz veri yok' })).toBeInTheDocument();
    for (const title of KPI_TITLES) {
      const card = screen.getByRole('region', { name: title });
      expect(within(card).getByText('—')).toBeInTheDocument();
    }
    expect(screen.getAllByRole('region')).toHaveLength(4);
    expect(screen.getByRole('heading', { name: 'Karne' })).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('kurum bilgisi gelirken iken iskelet kartları gösterir', async () => {
    const pending = deferred();
    mockFetch(() => pending.promise);
    renderAt('/');

    const kpis = screen.getByLabelText('Karne yükleniyor');
    expect(kpis).toHaveAttribute('aria-busy', 'true');
    expect(within(kpis).getAllByTestId('kpi-skeleton')).toHaveLength(4);
    expect(screen.getByRole('banner')).toHaveAttribute('aria-busy', 'true');
    expect(screen.queryByText('Henüz veri yok')).not.toBeInTheDocument();
    expect(screen.queryByText('—')).not.toBeInTheDocument();

    pending.resolve(json(200, ORGANIZATION));
    expect(await screen.findByRole('heading', { name: 'Henüz veri yok' })).toBeInTheDocument();
  });

  it('sunucu hata verdiğinde iken "Karne yüklenemedi" ve "Yeniden dene" gösterir', async () => {
    mockFetch(() => problem(500, 'Sunucu hatası'));
    renderAt('/');

    const alert = await screen.findByRole('alert');
    expect(within(alert).getByRole('heading', { name: 'Karne yüklenemedi' })).toBeInTheDocument();
    expect(within(alert).getByRole('button', { name: 'Yeniden dene' })).toBeEnabled();
    expect(alert).not.toHaveTextContent('500');
    expect(screen.queryByText('Henüz veri yok')).not.toBeInTheDocument();
    expect(window.location.pathname).toBe('/');
  });

  it('ağ hatasında iken hata durumunu gösterir, "Yeniden dene" yükler ve boş karneye geçer', async () => {
    let calls = 0;
    const retryResponse = deferred();
    mockFetch(() => {
      calls += 1;
      return calls === 1 ? Promise.reject(new TypeError('Failed to fetch')) : retryResponse.promise;
    });
    renderAt('/');

    const user = userEvent.setup();
    await user.click(await screen.findByRole('button', { name: 'Yeniden dene' }));

    expect(screen.getByLabelText('Karne yükleniyor')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();

    retryResponse.resolve(json(200, ORGANIZATION));
    expect(await screen.findByRole('heading', { name: 'Henüz veri yok' })).toBeInTheDocument();
    expect(calls).toBe(2);
  });
});
