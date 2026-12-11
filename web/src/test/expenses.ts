// Gider fikstürleri — spec 0019, mockup 0019 (Aralık 2026). Değerler sunucunun yanıt biçimindedir:
// tutarlar değişmez kültürde, toplam ve paylar hesaplanmış.
export const CATEGORIES = [
  { id: 'c0000001-0000-4000-8000-000000000001', name: 'Personel' },
  { id: 'c0000001-0000-4000-8000-000000000002', name: 'Taşeron / dış hizmet' },
  { id: 'c0000001-0000-4000-8000-000000000003', name: 'Ofis ve operasyon' },
  { id: 'c0000001-0000-4000-8000-000000000004', name: 'Pazarlama' },
] as const;

const [PERSONNEL, CONTRACTOR, OFFICE, MARKETING] = CATEGORIES;

export const RENT_RULE_ID = 'e0000001-0000-4000-8000-000000000001';
export const SOFTWARE_RULE_ID = 'e0000001-0000-4000-8000-000000000002';
export const ACCOUNTING_RULE_ID = 'e0000001-0000-4000-8000-000000000003';

export const RENT = {
  id: 'd0000001-0000-4000-8000-000000000001',
  date: '2026-12-01',
  period: '2026-12',
  categoryId: OFFICE.id,
  categoryName: OFFICE.name,
  amount: '46000.00',
  amountWhole: '46000',
  description: 'Ofis kirası',
  recurrenceId: RENT_RULE_ID,
  pastPeriod: false,
  version: 11,
};

export const SALARIES = {
  ...RENT,
  id: 'd0000001-0000-4000-8000-000000000002',
  date: '2026-12-03',
  categoryId: PERSONNEL.id,
  categoryName: PERSONNEL.name,
  amount: '310000.00',
  amountWhole: '310000',
  description: 'Aralık maaşları',
  recurrenceId: 'e0000001-0000-4000-8000-000000000009',
  version: 12,
};

export const MONTAGE = {
  id: 'd0000001-0000-4000-8000-000000000003',
  date: '2026-12-05',
  period: '2026-12',
  categoryId: CONTRACTOR.id,
  categoryName: CONTRACTOR.name,
  amount: '92000.00',
  amountWhole: '92000',
  description: 'Saha montaj ekibi',
  pastPeriod: false,
  version: 13,
};

export const FAIR = {
  ...MONTAGE,
  id: 'd0000001-0000-4000-8000-000000000004',
  date: '2026-12-08',
  categoryId: MARKETING.id,
  categoryName: MARKETING.name,
  amount: '30000.00',
  amountWhole: '30000',
  description: 'Fuar standı',
  version: 14,
};

export const SUGGESTIONS = [
  {
    recurrenceId: SOFTWARE_RULE_ID,
    period: '2026-12',
    date: '2026-12-15',
    categoryId: OFFICE.id,
    categoryName: OFFICE.name,
    amount: '4500.00',
    amountWhole: '4500',
    description: 'Yazılım abonelikleri',
    pastPeriod: false,
  },
  {
    recurrenceId: ACCOUNTING_RULE_ID,
    period: '2026-12',
    date: '2026-12-20',
    categoryId: CONTRACTOR.id,
    categoryName: CONTRACTOR.name,
    amount: '12000.00',
    amountWhole: '12000',
    description: 'Muhasebe danışmanlığı',
    pastPeriod: false,
  },
];

export const MONTH_DEC = {
  period: '2026-12',
  currentPeriod: '2026-12',
  selectableFrom: '2025-01',
  selectableTo: '2027-12',
  expenses: [RENT, SALARIES, MONTAGE, FAIR],
  suggestions: SUGGESTIONS,
  total: '478000.00',
  totalWhole: '478000',
  byCategory: [
    {
      categoryId: PERSONNEL.id,
      categoryName: PERSONNEL.name,
      amount: '310000.00',
      amountWhole: '310000',
      sharePercent: 64,
    },
    {
      categoryId: CONTRACTOR.id,
      categoryName: CONTRACTOR.name,
      amount: '92000.00',
      amountWhole: '92000',
      sharePercent: 19,
    },
    {
      categoryId: OFFICE.id,
      categoryName: OFFICE.name,
      amount: '46000.00',
      amountWhole: '46000',
      sharePercent: 9,
    },
    {
      categoryId: MARKETING.id,
      categoryName: MARKETING.name,
      amount: '30000.00',
      amountWhole: '30000',
      sharePercent: 6,
    },
  ],
  categories: CATEGORIES,
};

export const MONTH_NOV_EMPTY = {
  ...MONTH_DEC,
  period: '2026-11',
  expenses: [],
  suggestions: [],
  total: '0.00',
  totalWhole: '0',
  byCategory: [],
};

export const RENT_RULE = {
  id: RENT_RULE_ID,
  startPeriod: '2026-01',
  dayOfMonth: 1,
  categoryId: OFFICE.id,
  categoryName: OFFICE.name,
  amount: '46000.00',
  amountWhole: '46000',
  description: 'Ofis kirası',
  version: 21,
};

export const CATEGORY_LIST = {
  categories: [
    { id: PERSONNEL.id, name: PERSONNEL.name, expenseCount: 3, recurrenceCount: 1 },
    { id: CONTRACTOR.id, name: CONTRACTOR.name, expenseCount: 2, recurrenceCount: 1 },
    { id: OFFICE.id, name: OFFICE.name, expenseCount: 4, recurrenceCount: 2 },
    { id: MARKETING.id, name: MARKETING.name, expenseCount: 1, recurrenceCount: 0 },
    {
      id: 'c0000001-0000-4000-8000-000000000005',
      name: 'Seyahat',
      expenseCount: 0,
      recurrenceCount: 0,
    },
  ],
};
