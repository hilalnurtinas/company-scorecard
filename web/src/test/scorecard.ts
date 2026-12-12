// Karne testleri için uydurma veri (spec 0016 ve 0020, mockup 0016 ve 0020 #karne-*). Tutarlar sunucu sözleşmesindeki
// gibi kuruşsuz dizedir. Oran, kalan, aşılan, fark ve yönü, geçmiş ay işareti ve boşluk bilgisi
// sunucunun hesabıdır; burada yalnız sabit yanıt olarak durur (önyüz hesaplamaz — yasak 7).
import type { Scorecard } from '../scorecard/useScorecard';
import { json, ORGANIZATION, type Handler } from './fetch';

/** Mockup #karne-dolu: Aralık 2026, hedef ₺450.000, gerçekleşme ₺135.000, Kasım düzeltildi. */
export const SCORECARD_FILLED: Scorecard = {
  month: '2026-12',
  isEmpty: false,
  target: {
    actualWhole: '135000',
    targetWhole: '450000',
    percent: 30,
    remainingWhole: '315000',
  },
  pipeline: { openTotalWhole: '4500000', openCount: 12, averageAgeDays: 18 },
  income: { incomeWhole: '135000', expenseWhole: '478000', netWhole: '-343000', hasExpenses: true },
  overdue: { overdueWhole: '612000', overdueCount: 7 },
  months: [
    { period: '2026-07', targetWhole: '300000', actualWhole: '0', pastMonthChanged: false },
    { period: '2026-08', targetWhole: '300000', actualWhole: '40000', pastMonthChanged: false },
    { period: '2026-09', targetWhole: '350000', actualWhole: '180000', pastMonthChanged: false },
    { period: '2026-10', targetWhole: '350000', actualWhole: '0', pastMonthChanged: false },
    { period: '2026-11', targetWhole: '400000', actualWhole: '250000', pastMonthChanged: true },
    { period: '2026-12', targetWhole: '450000', actualWhole: '135000', pastMonthChanged: false },
  ],
  projection: [
    {
      period: '2027-01',
      targetWhole: '500000',
      plannedWhole: '420000',
      differenceWhole: '80000',
      differenceDirection: 'short',
      plannedExpenseWhole: '372500',
      netWhole: '47500',
    },
    {
      period: '2027-02',
      targetWhole: '500000',
      plannedWhole: '385500',
      differenceWhole: '114500',
      differenceDirection: 'short',
      plannedExpenseWhole: '372500',
      netWhole: '13000',
    },
    {
      period: '2027-03',
      plannedWhole: '210000',
      plannedExpenseWhole: '372500',
      netWhole: '-162500',
    },
  ],
  // Mockup 0020 #karne-dolu: Aralık gider dağılımı (sunucunun aşağı yuvarlanmış payları).
  expenses: [
    { categoryId: 'c-personel', categoryName: 'Personel', amountWhole: '310000', sharePercent: 64 },
    {
      categoryId: 'c-taseron',
      categoryName: 'Taşeron / dış hizmet',
      amountWhole: '92000',
      sharePercent: 19,
    },
    {
      categoryId: 'c-ofis',
      categoryName: 'Ofis ve operasyon',
      amountWhole: '46000',
      sharePercent: 9,
    },
    { categoryId: 'c-pazarlama', categoryName: 'Pazarlama', amountWhole: '30000', sharePercent: 6 },
  ],
};

/** Mockup 0020 #karne-gider-yok: bu ay gider girilmedi; net gelire eşit. */
export const SCORECARD_NO_EXPENSES: Scorecard = {
  ...SCORECARD_FILLED,
  income: { incomeWhole: '135000', expenseWhole: '0', netWhole: '135000', hasExpenses: false },
  projection: SCORECARD_FILLED.projection.map((m) => ({
    ...m,
    plannedExpenseWhole: '0',
    netWhole: m.plannedWhole,
  })),
  expenses: [],
};

const FILLED_DECEMBER = SCORECARD_FILLED.months[5] ?? {
  period: '2026-12',
  actualWhole: '0',
  pastMonthChanged: false,
};

/** Mockup #karne-hedef-yok: Aralık'ın ay hedefi yok. */
export const SCORECARD_NO_TARGET: Scorecard = {
  ...SCORECARD_FILLED,
  target: { actualWhole: '135000' },
  months: [
    ...SCORECARD_FILLED.months.slice(0, 5),
    { period: '2026-12', actualWhole: '135000', pastMonthChanged: false },
  ],
};

/** Mockup #karne-hedef-asildi: ₺504.000 tahsil edildi (%112), geciken tahsilat yok. */
export const SCORECARD_EXCEEDED: Scorecard = {
  ...SCORECARD_FILLED,
  target: {
    actualWhole: '504000',
    targetWhole: '450000',
    percent: 112,
    exceededWhole: '54000',
  },
  income: { incomeWhole: '504000', expenseWhole: '478000', netWhole: '26000', hasExpenses: true },
  overdue: { overdueWhole: '0', overdueCount: 0 },
  months: [...SCORECARD_FILLED.months.slice(0, 5), { ...FILLED_DECEMBER, actualWhole: '504000' }],
};

const EMPTY_PERIODS = ['2026-07', '2026-08', '2026-09', '2026-10', '2026-11', '2026-12'];

/** Mockup #karne-bos: yeni kurum — kartlar sıfır, grafik ve projeksiyon boş değerlerle. */
export const SCORECARD_EMPTY: Scorecard = {
  month: '2026-12',
  isEmpty: true,
  target: { actualWhole: '0' },
  pipeline: { openTotalWhole: '0', openCount: 0 },
  income: { incomeWhole: '0', expenseWhole: '0', netWhole: '0', hasExpenses: false },
  overdue: { overdueWhole: '0', overdueCount: 0 },
  months: EMPTY_PERIODS.map((period) => ({ period, actualWhole: '0', pastMonthChanged: false })),
  projection: ['2027-01', '2027-02', '2027-03'].map((period) => ({
    period,
    plannedWhole: '0',
    plannedExpenseWhole: '0',
    netWhole: '0',
  })),
  expenses: [],
};

/** Karne ekranının iki isteği: `/api/scorecard` karneyi, geri kalanı kurum bilgisini döner. */
export function scorecardApi(
  scorecard: Scorecard = SCORECARD_FILLED,
  organization: unknown = ORGANIZATION,
): Handler {
  return (request) =>
    new URL(request.url).pathname === '/api/scorecard'
      ? json(200, scorecard)
      : json(200, organization);
}
