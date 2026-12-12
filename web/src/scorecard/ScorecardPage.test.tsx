import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { deferred, json, mockFetch, ORGANIZATION, problem } from '../test/fetch';
import { freezeClock, renderAt, signIn } from '../test/render';
import { SCORECARD_EMPTY, SCORECARD_FILLED, scorecardApi } from '../test/scorecard';

const KPI_TITLES = [
  'Hedef → gerçekleşme',
  'Açık teklif hattı',
  'Bu ay gelir − gider',
  'Geciken tahsilat',
];

const EMPTY_MESSAGE =
  'Teklifler, işler, tahsilatlar ve hedefler girildikçe karne kendiliğinden dolar.';

function isScorecard(request: Request): boolean {
  return new URL(request.url).pathname === '/api/scorecard';
}

describe('ScorecardPage', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  // Spec 0016 Req 11 "Supersedes" 0004 boş karne beklentisi ("Henüz veri yok", kartlarda "—"):
  // boş karnede kartlar sıfır değerleriyle durur, grafik ve projeksiyon boş değerlerle çizilir.
  it('veri yokken iken dört kahraman kartı sıfır değerleriyle ve "Karne henüz boş" durumunu gösterir', async () => {
    mockFetch(scorecardApi(SCORECARD_EMPTY));
    renderAt('/');

    expect(await screen.findByRole('heading', { name: 'Karne henüz boş' })).toBeInTheDocument();
    expect(screen.getByText(EMPTY_MESSAGE)).toBeInTheDocument();
    expect(screen.getAllByRole('region').map((card) => card.getAttribute('aria-label'))).toEqual(
      KPI_TITLES,
    );
    for (const title of ['Hedef → gerçekleşme', 'Açık teklif hattı', 'Geciken tahsilat']) {
      const card = screen.getByRole('region', { name: title });
      expect(within(card).getByText('₺0')).toBeInTheDocument();
    }
    const income = screen.getByRole('region', { name: 'Bu ay gelir − gider' });
    expect(within(income).getByText('₺0')).toBeInTheDocument();
    expect(within(income).getByText('Gelir ₺0 · Gider ₺0')).toBeInTheDocument();
    expect(screen.getByText('Bu ay gider yok.')).toBeInTheDocument();
    expect(
      screen.getByRole('figure', { name: 'Son 6 ay · hedef ve gerçekleşme' }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole('table', { name: 'İleri 3 ay: hedef, planlı gelir ve planlı gider' }),
    ).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Karne' })).toBeInTheDocument();
    expect(screen.getByText('Aralık 2026 · Tüm tutarlar KDV hariç')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('dolu karnede iken başlık ayı, dört kart, grafik ve projeksiyon sırayla görünür; değiştiren öğe yoktur', async () => {
    mockFetch(scorecardApi(SCORECARD_FILLED));
    renderAt('/');

    expect(await screen.findByText('Aralık 2026 · Tüm tutarlar KDV hariç')).toBeInTheDocument();
    const main = screen.getByRole('main');
    expect(
      within(main)
        .getAllByRole('region')
        .map((r) => r.getAttribute('aria-label')),
    ).toEqual(KPI_TITLES);
    const target = screen.getByRole('region', { name: 'Hedef → gerçekleşme' });
    expect(within(target).getByText('₺135 B')).toBeInTheDocument();
    expect(within(target).getByText('%30 · kalan ₺315 B')).toBeInTheDocument();
    const figure = screen.getByRole('figure', { name: 'Son 6 ay · hedef ve gerçekleşme' });
    const projection = screen.getByRole('heading', { name: 'İleri 3 ay · projeksiyon' });
    expect(
      figure.compareDocumentPosition(projection) & Node.DOCUMENT_POSITION_FOLLOWING,
    ).toBeTruthy();
    // Spec 0020 CB-2, CB-6: gider dağılımı projeksiyondan sonra.
    const expenses = screen.getByRole('heading', { name: 'Gider dağılımı · Aralık' });
    expect(
      projection.compareDocumentPosition(expenses) & Node.DOCUMENT_POSITION_FOLLOWING,
    ).toBeTruthy();
    expect(screen.queryByText('Karne henüz boş')).not.toBeInTheDocument();
    // Salt okunur (Req 1): karnede düğme ya da giriş alanı yok.
    expect(within(main).queryAllByRole('button')).toHaveLength(0);
    expect(within(main).queryAllByRole('textbox')).toHaveLength(0);
  });

  it('kurum bilgisi gelirken iken iskelet kartları gösterir', async () => {
    const organization = deferred();
    const scorecard = deferred();
    mockFetch((request) => (isScorecard(request) ? scorecard.promise : organization.promise));
    renderAt('/');

    const kpis = screen.getByLabelText('Karne yükleniyor');
    expect(kpis).toHaveAttribute('aria-busy', 'true');
    expect(within(kpis).getAllByTestId('kpi-skeleton')).toHaveLength(4);
    expect(screen.getByTestId('chart-skeleton')).toBeInTheDocument();
    expect(screen.getByTestId('projection-skeleton')).toBeInTheDocument();
    expect(screen.getByTestId('expenses-skeleton')).toBeInTheDocument();
    expect(screen.getByRole('banner')).toHaveAttribute('aria-busy', 'true');
    expect(screen.queryByText('Karne henüz boş')).not.toBeInTheDocument();
    expect(screen.queryByText('—')).not.toBeInTheDocument();

    organization.resolve(json(200, ORGANIZATION));
    expect(await screen.findByText(ORGANIZATION.organizationName)).toBeInTheDocument();
    // Karne kısmi gösterilmez: karne yanıtı gelene dek iskelet kalır.
    expect(screen.getByLabelText('Karne yükleniyor')).toBeInTheDocument();
    expect(screen.queryAllByRole('region')).toHaveLength(0);

    scorecard.resolve(json(200, SCORECARD_EMPTY));
    expect(await screen.findByRole('heading', { name: 'Karne henüz boş' })).toBeInTheDocument();
  });

  it('sunucu hata verdiğinde iken "Karne yüklenemedi" ve "Yeniden dene" gösterir', async () => {
    mockFetch(() => problem(500, 'Sunucu hatası'));
    renderAt('/');

    const alert = await screen.findByRole('alert');
    expect(within(alert).getByRole('heading', { name: 'Karne yüklenemedi' })).toBeInTheDocument();
    expect(
      within(alert).getByText('Sunucuya ulaşılamadı. Verileriniz güvende.'),
    ).toBeInTheDocument();
    expect(within(alert).getByRole('button', { name: 'Yeniden dene' })).toBeEnabled();
    expect(alert).not.toHaveTextContent('500');
    expect(alert).not.toHaveTextContent('Sunucu hatası');
    expect(screen.queryByText('Karne henüz boş')).not.toBeInTheDocument();
    expect(window.location.pathname).toBe('/');
  });

  it('yalnız karne isteği hata verdiğinde iken kurum bilgisi gelse de kartlar gösterilmez, hata durumu çıkar', async () => {
    mockFetch((request) =>
      isScorecard(request) ? problem(500, 'Sunucu hatası') : json(200, ORGANIZATION),
    );
    renderAt('/');

    const alert = await screen.findByRole('alert');
    expect(within(alert).getByRole('heading', { name: 'Karne yüklenemedi' })).toBeInTheDocument();
    expect(screen.queryAllByRole('region')).toHaveLength(0);
    expect(screen.queryByRole('figure')).not.toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('ağ hatasında iken hata durumunu gösterir, "Yeniden dene" yükler ve dolu karneye geçer', async () => {
    // Ağ yok: iki ilk istek de düşer; "Yeniden dene" ikisini de yeniden ister.
    let organizationCalls = 0;
    let scorecardCalls = 0;
    const retryResponse = deferred();
    mockFetch((request) => {
      if (!isScorecard(request)) {
        organizationCalls += 1;
        return organizationCalls === 1
          ? Promise.reject(new TypeError('Failed to fetch'))
          : json(200, ORGANIZATION);
      }
      scorecardCalls += 1;
      return scorecardCalls === 1
        ? Promise.reject(new TypeError('Failed to fetch'))
        : retryResponse.promise;
    });
    renderAt('/');

    const user = userEvent.setup();
    const alert = await screen.findByRole('alert');
    expect(alert).not.toHaveTextContent('Failed to fetch');
    await user.click(within(alert).getByRole('button', { name: 'Yeniden dene' }));

    expect(screen.getByLabelText('Karne yükleniyor')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();

    retryResponse.resolve(json(200, SCORECARD_FILLED));
    const target = await screen.findByRole('region', { name: 'Hedef → gerçekleşme' });
    expect(within(target).getByText('₺135 B')).toBeInTheDocument();
    expect(screen.getByText(ORGANIZATION.organizationName)).toBeInTheDocument();
    expect(scorecardCalls).toBe(2);
    expect(organizationCalls).toBe(2);
  });
});
