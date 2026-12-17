// Gelir planı ve tahsilat testleri için uydurma veri (spec 0012, mockup 0012). Tutarlar sunucu
// sözleşmesindeki gibi dizedir: `amount` değişmez kültürde tam tutar, `amountWhole` sunucunun
// kuruşsuz yuvarladığı tutar. Durum (GECİKTİ ve gün sayısı), kalan tutar ve kart toplamları
// sunucunun hesabıdır; burada yalnız sabit yanıt olarak durur.

export const DORUKKAYA_TITLE = 'Dorukkaya İnşaat A.Ş.';

/** İŞ-001 · Kasım 2026 — GECİKTİ (bugün 06.12.2026). */
export const LINE_001 = {
  id: 'd0000001-0000-4000-8000-000000000001',
  jobNumber: 'İŞ-001',
  customerTitle: DORUKKAYA_TITLE,
  period: '2026-11',
  amount: '416666.83',
  amountWhole: '416667',
  status: 'overdue',
  overdueDays: 6,
} as const;

/** İŞ-004 · Aralık 2026 — BEKLİYOR. */
export const LINE_004 = {
  id: 'd0000004-0000-4000-8000-000000000004',
  jobNumber: 'İŞ-004',
  customerTitle: 'Kuzeyrüzgarı Enerji A.Ş.',
  period: '2026-12',
  amount: '612000.00',
  amountWhole: '612000',
  status: 'pending',
} as const;

/** İŞ-003 · Ekim 2026 — TAHSİL EDİLDİ (02.12.2026). */
export const LINE_003 = {
  id: 'd0000003-0000-4000-8000-000000000003',
  jobNumber: 'İŞ-003',
  customerTitle: 'Mavitaş Gıda A.Ş.',
  period: '2026-10',
  amount: '95000.00',
  amountWhole: '95000',
  status: 'collected',
  collectedDate: '2026-12-02',
} as const;

/** İŞ-001 · Kasım 2026 — kısmi tahsilattan kalan satır (bölünerek oluştu), GECİKTİ. */
export const LINE_001_REMAINDER = {
  id: 'd0000005-0000-4000-8000-000000000005',
  jobNumber: 'İŞ-001',
  customerTitle: DORUKKAYA_TITLE,
  period: '2026-11',
  amount: '166666.83',
  amountWhole: '166667',
  status: 'overdue',
  overdueDays: 6,
} as const;

export function linePage(
  items: readonly unknown[],
  overrides: { total?: number; organizationTotal?: number; page?: number; pageSize?: number } = {},
) {
  return {
    items,
    total: overrides.total ?? items.length,
    organizationTotal: overrides.organizationTotal ?? 13,
    page: overrides.page ?? 1,
    pageSize: overrides.pageSize ?? 50,
  };
}

/** Özet kartlar (mockup #gelir-plani-dolu; ay sunucunun "bu ay"ı). */
export const SUMMARY = {
  month: '2026-12',
  collectedWhole: '135000',
  collectedCount: 2,
  overdueWhole: '591667',
  overdueCount: 4,
  pendingWhole: '1525334',
  pendingCount: 5,
};

/** Kurumda hiç satır yok (mockup #gelir-plani-bos). */
export const SUMMARY_EMPTY = {
  month: '2026-12',
  collectedWhole: '0',
  collectedCount: 0,
  overdueWhole: '0',
  overdueCount: 0,
  pendingWhole: '0',
  pendingCount: 0,
};

const QUOTE_041_ID = 'c0000041-0000-4000-8000-000000000041';

/** LINE_001'in paneli: GECİKTİ, henüz olay yok. */
export const DETAIL_001 = {
  id: LINE_001.id,
  jobNumber: LINE_001.jobNumber,
  customerTitle: LINE_001.customerTitle,
  quoteId: QUOTE_041_ID,
  quoteNumber: 'TKF-2026-041',
  wonDate: '2026-11-05',
  period: LINE_001.period,
  amount: LINE_001.amount,
  status: 'overdue',
  overdueDays: 6,
  version: 7,
  jobStatus: 'active',
  events: [],
};

/** LINE_004'ün paneli: BEKLİYOR. */
export const DETAIL_004 = {
  id: LINE_004.id,
  jobNumber: LINE_004.jobNumber,
  customerTitle: LINE_004.customerTitle,
  quoteId: 'c0000044-0000-4000-8000-000000000044',
  quoteNumber: 'TKF-2026-044',
  wonDate: '2026-12-01',
  period: LINE_004.period,
  amount: LINE_004.amount,
  status: 'pending',
  version: 2,
  jobStatus: 'active',
  events: [],
};

/** LINE_003'ün paneli: TAHSİL EDİLDİ (tam). */
export const DETAIL_003 = {
  id: LINE_003.id,
  jobNumber: LINE_003.jobNumber,
  customerTitle: LINE_003.customerTitle,
  quoteId: 'c0000033-0000-4000-8000-000000000033',
  quoteNumber: 'TKF-2026-033',
  wonDate: '2026-09-15',
  period: LINE_003.period,
  amount: LINE_003.amount,
  status: 'collected',
  collectedDate: '2026-12-02',
  note: 'Havale, 2 ay gecikmeli',
  collectedBy: 'Derya Akın',
  collectedAt: '2026-12-02T11:20:00Z',
  version: 4,
  jobStatus: 'active',
  events: [
    {
      type: 'collected',
      occurredAt: '2026-12-02T11:20:00Z',
      userName: 'Derya Akın',
      amount: '95000.00',
      date: '2026-12-02',
      partial: false,
      pastMonthCorrection: false,
    },
  ],
  // Geri almanın etkisi sunucudan (spec 0013 Req 2, plan R8): Aralık gerçekleşmesi düşer, dönemi
  // (Ekim) geçmiş satır GECİKTİ · 36 g olur.
  reversalPreview: { actualMonth: '2026-12', pastMonth: false, overdueDaysAfter: 36 },
};

/** LINE_001 kısmi tahsilattan sonra (sunucunun POST yanıtı): ₺250.000,00 TAHSİL EDİLDİ. */
export const DETAIL_001_PARTIAL = {
  ...DETAIL_001,
  amount: '250000.00',
  status: 'collected',
  overdueDays: undefined,
  collectedDate: '2026-12-06',
  note: 'Müşteri kalanı ay sonunda ödeyecek.',
  collectedBy: 'Selim Boreas',
  collectedAt: '2026-12-06T07:42:00Z',
  version: 8,
  events: [
    {
      type: 'collected',
      occurredAt: '2026-12-06T07:42:00Z',
      userName: 'Selim Boreas',
      amount: '250000.00',
      date: '2026-12-06',
      partial: true,
      pastMonthCorrection: false,
    },
    {
      type: 'split',
      occurredAt: '2026-12-06T07:42:00Z',
      userName: 'Selim Boreas',
      amount: '166666.83',
      period: '2026-11',
    },
  ],
  reversalPreview: {
    actualMonth: '2026-12',
    pastMonth: false,
    overdueDaysAfter: 6,
    splitRemainderAmount: '166666.83',
  },
};

/** Kısmi tahsilattan kalan satırın paneli: Geçmiş'te "Bölünerek oluştu". */
export const DETAIL_001_REMAINDER = {
  ...DETAIL_001,
  id: LINE_001_REMAINDER.id,
  amount: LINE_001_REMAINDER.amount,
  version: 1,
  events: [
    {
      type: 'split_created',
      occurredAt: '2026-12-06T07:42:00Z',
      userName: 'Derya Akın',
      amount: '166666.83',
      period: '2026-11',
    },
  ],
};

/** Tam tahsilat önizlemesi (sunucu: kalan 0, bu ayın gerçekleşmesi). */
export const PREVIEW_FULL = {
  amount: '416666.83',
  remaining: '0.00',
  actualMonth: '2026-12',
  pastMonth: false,
  partial: false,
};

/** Kısmi tahsilat önizlemesi: kalan sunucudan. */
export const PREVIEW_PARTIAL = {
  amount: '250000.00',
  remaining: '166666.83',
  actualMonth: '2026-12',
  pastMonth: false,
  partial: true,
};

/** Kısmi ve geçmiş ay tarihli tahsilat önizlemesi. */
export const PREVIEW_PARTIAL_PAST = {
  amount: '250000.00',
  remaining: '166666.83',
  actualMonth: '2026-11',
  pastMonth: true,
  partial: true,
};

// Spec 0013 — tahsilatı geri alma (mockup 0013). Geri almanın etkisi (`reversalPreview`: ay, geçmiş
// ay, sonraki gecikme günü, bölünmüş satırın kalanı) sunucunun hesabıdır; burada sabit yanıttır.

export const REVERSAL_REASON = "Yanlış satıra işlendi; ödeme İŞ-005'e aitti.";

/** DETAIL_003'ün geri alınmış hali (sunucunun POST yanıtı): GECİKTİ · 36 g, Geçmiş'te iki olay. */
export const DETAIL_003_REVERSED = {
  id: LINE_003.id,
  jobNumber: LINE_003.jobNumber,
  customerTitle: LINE_003.customerTitle,
  quoteId: DETAIL_003.quoteId,
  quoteNumber: DETAIL_003.quoteNumber,
  wonDate: DETAIL_003.wonDate,
  period: LINE_003.period,
  amount: LINE_003.amount,
  status: 'overdue',
  overdueDays: 36,
  version: 5,
  jobStatus: 'active',
  events: [
    ...DETAIL_003.events,
    {
      type: 'collection_reversed',
      occurredAt: '2026-12-06T08:05:00Z',
      userName: 'Derya Akın',
      amount: '95000.00',
      date: '2026-12-02',
      pastMonthCorrection: false,
      reason: REVERSAL_REASON,
    },
  ],
};

/** LINE_004 bu ay tahsil edilmiş: dönemi bu ay, geri alınınca BEKLİYOR (gecikme günü yok). */
export const DETAIL_004_COLLECTED = {
  ...DETAIL_004,
  status: 'collected',
  collectedDate: '2026-12-05',
  collectedBy: 'Selim Boreas',
  collectedAt: '2026-12-05T08:00:00Z',
  version: 3,
  events: [
    {
      type: 'collected',
      occurredAt: '2026-12-05T08:00:00Z',
      userName: 'Selim Boreas',
      amount: '612000.00',
      date: '2026-12-05',
      partial: false,
      pastMonthCorrection: false,
    },
  ],
  reversalPreview: { actualMonth: '2026-12', pastMonth: false },
};

/**
 * LINE_001 geçmiş ayda (28.11.2026) kısmi tahsil edilmiş ve bölünmüş (mockup 0013
 * #geri-alma-gecmis-ay-bolunmus): Kasım gerçekleşmesi düşer, kalan satır ayrı kalır.
 */
export const DETAIL_001_PARTIAL_PAST = {
  ...DETAIL_001,
  amount: '250000.00',
  status: 'collected',
  overdueDays: undefined,
  collectedDate: '2026-11-28',
  collectedBy: 'Derya Akın',
  collectedAt: '2026-11-28T13:05:00Z',
  version: 8,
  events: [
    {
      type: 'collected',
      occurredAt: '2026-11-28T13:05:00Z',
      userName: 'Derya Akın',
      amount: '250000.00',
      date: '2026-11-28',
      partial: true,
      pastMonthCorrection: false,
    },
    {
      type: 'split',
      occurredAt: '2026-11-28T13:05:00Z',
      userName: 'Derya Akın',
      amount: '166666.83',
      period: '2026-11',
    },
  ],
  reversalPreview: {
    actualMonth: '2026-11',
    pastMonth: true,
    overdueDaysAfter: 6,
    splitRemainderAmount: '166666.83',
  },
};

/** İŞ-006 · Aralık 2026 — iptal edilmiş işin tahsil edilmemiş satırı: İPTAL (spec 0031 Req 6). */
export const LINE_006_CANCELLED = {
  id: 'd0000006-0000-4000-8000-000000000006',
  jobNumber: 'İŞ-006',
  customerTitle: 'Şimşek Elektrik Taahhüt',
  period: '2026-12',
  amount: '105000.00',
  amountWhole: '105000',
  status: 'cancelled',
} as const;

/** LINE_006_CANCELLED'ın paneli: iş İPTAL, satır İPTAL; Geçmiş'te iş olayı (spec 0031 Req 9, 11). */
export const DETAIL_006_CANCELLED = {
  id: LINE_006_CANCELLED.id,
  jobNumber: LINE_006_CANCELLED.jobNumber,
  customerTitle: LINE_006_CANCELLED.customerTitle,
  quoteId: 'c0000013-0000-4000-8000-000000000013',
  quoteNumber: 'TKF-2026-013',
  wonDate: '2026-10-10',
  period: LINE_006_CANCELLED.period,
  amount: LINE_006_CANCELLED.amount,
  status: 'cancelled',
  version: 3,
  jobStatus: 'cancelled',
  events: [
    {
      type: 'job_cancelled',
      jobNumber: 'İŞ-006',
      occurredAt: '2026-12-06T07:05:00Z',
      userName: 'Derya Akın',
    },
  ],
};

/** DETAIL_003'ün işi tamamlanmış hali: satır TAHSİL EDİLDİ, iş TAMAMLANDI (spec 0031 Req 9). */
export const DETAIL_003_JOB_COMPLETED = {
  ...DETAIL_003,
  jobStatus: 'completed',
  events: [
    ...DETAIL_003.events,
    {
      type: 'job_completed',
      jobNumber: 'İŞ-003',
      occurredAt: '2026-12-06T07:02:00Z',
      userName: 'Derya Akın',
    },
  ],
};

// Spec 0036 — teklifsiz doğrudan sözleşmeyle açılan iş (mockup 0036 #yeni-is-*, #gelir-plani-dogrudan-is).
// Önizleme satırları, toplam ve sözleşme tutarı sunucunun hesabıdır; burada sabit yanıttır.

export const KARTAL = { id: 'b0000009-0000-4000-8000-000000000009', title: 'Kartal Makine Ltd.' };
export const DIRECT_SUBJECT = 'Kompresör bakım sözleşmesi 2027';

/** İŞ-009 · Ocak 2027 — teklifsiz işin ilk satırı, BEKLİYOR. */
export const LINE_009_DIRECT = {
  id: 'd0000009-0000-4000-8000-000000000009',
  jobNumber: 'İŞ-009',
  customerTitle: KARTAL.title,
  period: '2027-01',
  amount: '90000.00',
  amountWhole: '90000',
  status: 'pending',
} as const;

/** LINE_009_DIRECT'in paneli: teklif yok; konu ve sözleşme tarihi (`wonDate`) var (Req 10). */
export const DETAIL_009_DIRECT = {
  id: LINE_009_DIRECT.id,
  jobNumber: LINE_009_DIRECT.jobNumber,
  customerTitle: LINE_009_DIRECT.customerTitle,
  subject: DIRECT_SUBJECT,
  wonDate: '2026-12-01',
  period: LINE_009_DIRECT.period,
  amount: LINE_009_DIRECT.amount,
  status: 'pending',
  version: 1,
  jobStatus: 'active',
  events: [{ type: 'job_opened', occurredAt: '2026-12-06T07:42:00Z', userName: 'Derya Akın' }],
};

/** `POST /api/jobs` 201 yanıtı. */
export const CREATED_DIRECT_JOB = {
  id: 'e0000009-0000-4000-8000-000000000009',
  number: 'İŞ-009',
  firstLineId: LINE_009_DIRECT.id,
};

/** Tek seferlik önizleme: ₺360.000,00, sözleşme ayı (Aralık 2026). */
export const DIRECT_PREVIEW_ONE_TIME = {
  contractAmount: '360000.00',
  lines: [{ period: '2026-12', amount: '360000.00' }],
  total: '360000.00',
  difference: '0.00',
};

/** 4 eşit taksit, başlangıç 2027-01 (AC-1). */
export const DIRECT_PREVIEW_FOUR = {
  contractAmount: '360000.00',
  lines: [
    { period: '2027-01', amount: '90000.00' },
    { period: '2027-02', amount: '90000.00' },
    { period: '2027-03', amount: '90000.00' },
    { period: '2027-04', amount: '90000.00' },
  ],
  total: '360000.00',
  difference: '0.00',
};

/** Aylık tekrarlı: aylık bedel ₺45.000,00 × 12 = ₺540.000,00 (sunucunun hesabı). */
export const DIRECT_PREVIEW_RECURRING_12 = {
  contractAmount: '540000.00',
  lines: Array.from({ length: 12 }, (_, index) => ({
    period: `${index < 1 ? '2026' : '2027'}-${String(((index + 11) % 12) + 1).padStart(2, '0')}`,
    amount: '45000.00',
  })),
  total: '540000.00',
  difference: '0.00',
};
