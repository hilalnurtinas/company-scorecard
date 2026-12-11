// Hedef testleri için uydurma veri (spec 0015, mockup 0015 #hedefler-*, #hedef-*). Tutarlar
// sunucu sözleşmesindeki gibi kuruşsuz dizedir. Çeyrek ve yıl hedefi, ay toplamı, elle çeyrek farkı
// ve yönü, gerçekleşmeler ve geçmiş dönem bilgisi sunucunun hesabıdır; burada yalnız sabit yanıt
// olarak durur (önyüz toplamaz — yasak 7).

const MONTH_TARGETS: Partial<Record<number, { target: string; version: number }>> = {
  7: { target: '300000', version: 1 },
  8: { target: '300000', version: 1 },
  9: { target: '350000', version: 1 },
  10: { target: '350000', version: 1 },
  11: { target: '400000', version: 2 },
  12: { target: '450000', version: 2 },
};

const MONTH_ACTUALS: Partial<Record<number, string>> = {
  8: '40000',
  9: '180000',
  11: '250000',
  12: '135000',
};

function months(withTargets: boolean) {
  return Array.from({ length: 12 }, (_, i) => {
    const month = i + 1;
    const target = withTargets ? MONTH_TARGETS[month] : undefined;
    return {
      month,
      period: `2026-${String(month).padStart(2, '0')}`,
      ...(target ?? {}),
      actual: MONTH_ACTUALS[month] ?? '0',
      previousYearActual: '0',
    };
  });
}

const QUARTERS_EMPTY = [1, 2, 3, 4].map((quarter) => ({
  quarter,
  actual: quarter === 3 ? '220000' : quarter === 4 ? '385000' : '0',
  previousYearActual: '0',
}));

/** 2026 — dolu (mockup #hedefler-dolu): 4. çeyrekte elle hedef ₺1.300.000, ay toplamı ₺100.000 düşük. */
export const YEAR_2026 = {
  year: 2026,
  selectableYears: [2025, 2026, 2027],
  hasAnyTarget: true,
  months: months(true),
  quarters: [
    { quarter: 1, actual: '0', previousYearActual: '0' },
    { quarter: 2, actual: '0', previousYearActual: '0' },
    {
      quarter: 3,
      target: '950000',
      monthsTotal: '950000',
      actual: '220000',
      previousYearActual: '0',
    },
    {
      quarter: 4,
      target: '1300000',
      monthsTotal: '1200000',
      manualTarget: '1300000',
      difference: '100000',
      differenceDirection: 'lower',
      actual: '385000',
      previousYearActual: '0',
      version: 1,
    },
  ],
  total: { target: '2150000', actual: '605000', previousYearActual: '0' },
} as const;

/** 2026 — hiç hedef yok (mockup #hedefler-bos). */
export const YEAR_2026_EMPTY = {
  year: 2026,
  selectableYears: [2025, 2026, 2027],
  hasAnyTarget: false,
  months: months(false),
  quarters: QUARTERS_EMPTY,
  total: { actual: '605000', previousYearActual: '0' },
} as const;

/** 2025 — geçen yıl, hedef yok; sütun başlıkları 2025 ve 2024. */
export const YEAR_2025 = {
  ...YEAR_2026_EMPTY,
  year: 2025,
  months: months(false).map((m) => ({ ...m, period: m.period.replace('2026', '2025') })),
} as const;

const SELIM = 'Selim Boreas';

/** Aralık 2026 — ay hedefi ₺450.000, iki tarihçe satırı (mockup #hedef-ay). */
export const DETAIL_DEC = {
  year: 2026,
  scope: 'month',
  index: 12,
  pastPeriod: false,
  target: '450000',
  actual: '135000',
  previousYearActual: '0',
  version: 2,
  history: [
    {
      kind: 'set',
      value: '400000',
      pastMonthCorrection: false,
      userName: SELIM,
      occurredAt: '2026-06-15T07:20:00Z',
    },
    {
      kind: 'changed',
      previous: '400000',
      value: '450000',
      pastMonthCorrection: false,
      userName: SELIM,
      occurredAt: '2026-10-02T06:12:00Z',
    },
  ],
} as const;

/** Aralık 2026 — ₺500.000 kaydedildikten sonra sunucunun yanıtı. */
export const DETAIL_DEC_SAVED = {
  ...DETAIL_DEC,
  target: '500000',
  version: 3,
  history: [
    ...DETAIL_DEC.history,
    {
      kind: 'changed',
      previous: '450000',
      value: '500000',
      pastMonthCorrection: false,
      userName: SELIM,
      occurredAt: '2026-12-06T06:00:00Z',
    },
  ],
} as const;

/** Aralık 2026 — hedef kaldırıldıktan sonra sunucunun yanıtı. */
export const DETAIL_DEC_REMOVED = {
  year: 2026,
  scope: 'month',
  index: 12,
  pastPeriod: false,
  actual: '135000',
  previousYearActual: '0',
  history: [
    ...DETAIL_DEC.history,
    {
      kind: 'removed',
      previous: '450000',
      pastMonthCorrection: false,
      userName: SELIM,
      occurredAt: '2026-12-06T06:00:00Z',
    },
  ],
} as const;

/** Kasım 2026 — geçmiş ay; tarihçede geçmiş ay düzeltmesi (mockup #hedef-ay-gecmis-ay). */
export const DETAIL_NOV = {
  year: 2026,
  scope: 'month',
  index: 11,
  pastPeriod: true,
  target: '400000',
  actual: '250000',
  previousYearActual: '0',
  version: 2,
  history: [
    {
      kind: 'set',
      value: '450000',
      pastMonthCorrection: false,
      userName: SELIM,
      occurredAt: '2026-06-15T07:20:00Z',
    },
    {
      kind: 'changed',
      previous: '450000',
      value: '400000',
      pastMonthCorrection: true,
      userName: SELIM,
      occurredAt: '2026-12-05T14:48:00Z',
    },
  ],
} as const;

/** 4. Çeyrek 2026 — elle hedef ₺1.300.000, ay toplamı ₺1.200.000 (mockup #hedef-ceyrek). */
export const DETAIL_Q4 = {
  year: 2026,
  scope: 'quarter',
  index: 4,
  pastPeriod: false,
  target: '1300000',
  monthsTotal: '1200000',
  difference: '100000',
  differenceDirection: 'lower',
  actual: '385000',
  previousYearActual: '0',
  version: 1,
  history: [
    {
      kind: 'set',
      value: '1300000',
      pastMonthCorrection: false,
      userName: SELIM,
      occurredAt: '2026-06-15T07:25:00Z',
    },
  ],
} as const;

/** 3. Çeyrek 2026 — elle hedef yok; elle hedefin konup kaldırıldığı geçmiş çeyrek. */
export const DETAIL_Q3 = {
  year: 2026,
  scope: 'quarter',
  index: 3,
  pastPeriod: true,
  monthsTotal: '950000',
  actual: '220000',
  previousYearActual: '0',
  history: [
    {
      kind: 'set',
      value: '900000',
      pastMonthCorrection: false,
      userName: SELIM,
      occurredAt: '2026-06-15T07:25:00Z',
    },
    {
      kind: 'changed',
      previous: '900000',
      value: '1000000',
      pastMonthCorrection: false,
      userName: SELIM,
      occurredAt: '2026-08-01T07:00:00Z',
    },
    {
      kind: 'removed',
      previous: '1000000',
      pastMonthCorrection: true,
      userName: SELIM,
      occurredAt: '2026-11-02T07:00:00Z',
    },
  ],
} as const;

/** Ocak 2026 — hedefi ve tarihçesi olmayan ay (mockup #hedef-ay-bos). */
export const DETAIL_JAN = {
  year: 2026,
  scope: 'month',
  index: 1,
  pastPeriod: true,
  actual: '0',
  previousYearActual: '0',
  history: [],
} as const;
