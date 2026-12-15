// Teklif testleri için uydurma veri (spec 0006). Tutarlar sunucu sözleşmesindeki gibi dizedir:
// `amount` değişmez kültürde tam tutar, `amountWhole` sunucunun kuruşsuz yuvarladığı tutar.
import { CINAR, SELVI } from './customers';

export const GIZEM = { id: 'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa', name: 'Gizem Yalın' };
export const SELIM = { id: 'bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb', name: 'Selim Boreas' };

export const DORUKKAYA = {
  id: '55555555-5555-4555-8555-555555555555',
  title: 'Dorukkaya İnşaat A.Ş.',
  tags: [],
  version: 2,
};

export const QUOTE_041 = {
  id: 'c0000041-0000-4000-8000-000000000041',
  number: 'TKF-2026-041',
  revision: 'R0',
  currentRevision: 'R0',
  status: 'draft',
  customerId: DORUKKAYA.id,
  customerTitle: DORUKKAYA.title,
  subject: 'Şantiye aydınlatma projesi',
  amount: '1250000.50',
  amountWhole: '1250001',
  quoteDate: '2026-12-06',
  validUntil: '2027-01-05',
  assigneeId: GIZEM.id,
  assigneeName: GIZEM.name,
  note: 'Gece çalışması fiyata dahil.',
  updatedAt: '2026-12-06T08:00:00Z',
  version: 4,
};

export const QUOTE_040 = {
  id: 'c0000040-0000-4000-8000-000000000040',
  number: 'TKF-2026-040',
  revision: 'R0',
  currentRevision: 'R0',
  status: 'draft',
  customerId: CINAR.id,
  customerTitle: CINAR.title,
  subject: 'Ofis elektrik tesisatı yenileme',
  amount: '1250000.49',
  amountWhole: '1250000',
  quoteDate: '2026-12-05',
  assigneeId: SELIM.id,
  assigneeName: SELIM.name,
  updatedAt: '2026-12-05T08:00:00Z',
  version: 1,
};

export const QUOTE_038 = {
  id: 'c0000038-0000-4000-8000-000000000038',
  number: 'TKF-2026-038',
  revision: 'R0',
  currentRevision: 'R0',
  status: 'draft',
  customerId: SELVI.id,
  customerTitle: SELVI.title,
  subject: 'Konut sitesi zayıf akım',
  amount: '999999999999.99',
  amountWhole: '1000000000000',
  quoteDate: '2026-12-02',
  assigneeId: GIZEM.id,
  assigneeName: GIZEM.name,
  updatedAt: '2026-12-02T08:00:00Z',
  version: 1,
};

export function quotePage(items: unknown[], total = items.length, page = 1) {
  return { items, total, page, pageSize: 50 };
}

/** Açık hat özeti: açık teklif yok (spec 0007 — `₺0`, `0`, `—`). */
export const SUMMARY_NONE = { openTotal: '0.00', openTotalWhole: '0', openCount: 0 };

/** Açık hat özeti: bilinen veri (spec 0007 AC-8: 1.250.000,50 + 395.000 → ₺1.645.001; 6 gün). */
export const SUMMARY_OPEN = {
  openTotal: '1645000.50',
  openTotalWhole: '1645001',
  openCount: 2,
  averageAgeDays: 6,
};

/** GÖNDERİLDİ teklif (spec 0007): gönderim 03.12.2026, yaş 3 gün. */
export const QUOTE_041_SENT = {
  ...QUOTE_041,
  status: 'sent',
  sentDate: '2026-12-03',
  ageDays: 3,
  version: 5,
};

/** KAYBEDİLDİ teklif (spec 0007): fiyat nedeniyle, kapanış açıklamalı. */
export const QUOTE_037_LOST = {
  ...QUOTE_040,
  id: 'c0000037-0000-4000-8000-000000000037',
  number: 'TKF-2026-037',
  subject: 'Trafo bakım sözleşmesi',
  amount: '148750.00',
  amountWhole: '148750',
  status: 'lost',
  sentDate: '2026-11-20',
  closedDate: '2026-12-02',
  lossReason: 'price',
  closingNote: 'Rakip yüzde on daha ucuz verdi.',
  version: 3,
};

/**
 * REVİZYONDA teklif (spec 0008 AC-7): R0 ₺90.000 ve R1 ₺100.000 gönderilmiş, R2 ₺120.000 taslak.
 * Geçerli sürüm R1; konu ve tutar geçerli sürümden, taslak tutarı ayrı alanda.
 */
export const QUOTE_040_REVISED = {
  ...QUOTE_040,
  status: 'revised',
  currentRevision: 'R1',
  amount: '100000.00',
  amountWhole: '100000',
  quoteDate: '2026-11-29',
  sentDate: '2026-12-03',
  ageDays: 7,
  draftRevision: { revision: 'R2', amount: '120000.00', amountWhole: '120000' },
  version: 7,
};

/** Teklif 040'ın sürümleri (mockup 0008): R0 ve R1 gönderilmiş, R2 taslak. */
export const REVISION_040_R0 = {
  revision: 'R0',
  subject: 'Ofis elektrik tesisatı yenileme',
  amount: '90000.00',
  amountWhole: '90000',
  validUntil: '2026-12-15',
  note: 'Malzeme müşteriden.',
  sentDate: '2026-11-29',
  state: 'sent',
};
export const REVISION_040_R1 = {
  revision: 'R1',
  subject: 'Ofis elektrik tesisatı yenileme',
  amount: '100000.00',
  amountWhole: '100000',
  validUntil: '2026-12-31',
  sentDate: '2026-12-03',
  state: 'sent',
};
export const REVISION_040_R2_DRAFT = {
  revision: 'R2',
  subject: 'Ofis elektrik tesisatı yenileme (ek kat)',
  amount: '120000.00',
  amountWhole: '120000',
  validUntil: '2026-12-31',
  note: 'Ek kablo tavası dahil.',
  state: 'draft',
};

/** GÖNDERİLDİ teklif, geçerli sürüm R1 (R0 29.11.2026'da, R1 03.12.2026'da gönderildi). */
export const QUOTE_040_SENT_R1 = {
  ...QUOTE_040_REVISED,
  status: 'sent',
  draftRevision: undefined,
  version: 6,
};

/**
 * KAZANILDI teklif (spec 0011): GÖNDERİLDİ 041'den 06.12.2026'da kazanıldı, İŞ-001 açıldı. Yaş
 * yalnız açık tekliflerde gelir; kazanma tarihi `closedDate`'te (plan 0011 R3).
 */
export const QUOTE_041_WON = {
  ...QUOTE_041_SENT,
  status: 'won',
  closedDate: '2026-12-06',
  ageDays: undefined,
  jobNumber: 'İŞ-001',
  version: 6,
};

/** İŞ-001: ₺1.250.000,50, 3 eşit aylık taksit (spec 0011 AC-6 örneği), Aralık 2026'dan. */
export const JOB_001 = {
  id: 'd0000001-0000-4000-8000-000000000001',
  number: 'İŞ-001',
  status: 'active',
  contractAmount: '1250000.50',
  wonDate: '2026-12-06',
  template: 'equal_installments',
  installments: 3,
  startPeriod: '2026-12',
  lines: [
    { id: 'line-1', period: '2026-12', amount: '416666.83', status: 'pending' },
    { id: 'line-2', period: '2027-01', amount: '416666.83', status: 'pending' },
    { id: 'line-3', period: '2027-02', amount: '416666.84', status: 'pending' },
  ],
  version: 3,
  // Satır özeti sunucunun hesabıdır (spec 0031; yasak 7): önyüz satırları saymaz, toplamaz.
  lineSummary: {
    collectedCount: 0,
    collectedAmount: '0.00',
    openCount: 3,
    openAmount: '1250000.50',
  },
};

/** Tek seferlik iş: başlangıç döneminde tek satır. */
export const JOB_001_ONE_TIME = {
  ...JOB_001,
  template: 'one_time',
  installments: 1,
  lines: [{ id: 'line-1', period: '2026-12', amount: '1250000.50', status: 'pending' }],
  lineSummary: {
    collectedCount: 0,
    collectedAmount: '0.00',
    openCount: 1,
    openAmount: '1250000.50',
  },
};

/** İŞ-001, bir satırı tahsil edilmiş, ikisi bekliyor (biri GECİKTİ): iptal diyaloğu (spec 0031 Req 5). */
export const JOB_001_PARTLY_COLLECTED = {
  ...JOB_001,
  lines: [
    { id: 'line-1', period: '2026-11', amount: '416666.83', status: 'collected' },
    { id: 'line-2', period: '2026-12', amount: '416666.83', status: 'overdue', overdueDays: 5 },
    { id: 'line-3', period: '2027-01', amount: '416666.84', status: 'pending' },
  ],
  lineSummary: {
    collectedCount: 1,
    collectedAmount: '416666.83',
    openCount: 2,
    openAmount: '833333.67',
  },
};

/** İŞ-001, tüm satırları TAHSİL EDİLDİ: "İşi tamamla" etkin (spec 0031 Req 3). */
export const JOB_001_ALL_COLLECTED = {
  ...JOB_001,
  lines: [
    { id: 'line-1', period: '2026-10', amount: '416666.83', status: 'collected' },
    { id: 'line-2', period: '2026-11', amount: '416666.83', status: 'collected' },
    { id: 'line-3', period: '2026-12', amount: '416666.84', status: 'collected' },
  ],
  lineSummary: {
    collectedCount: 3,
    collectedAmount: '1250000.50',
    openCount: 0,
    openAmount: '0.00',
  },
};

/** JOB_001_ALL_COLLECTED'ın tamamlanmış hali (sunucunun POST yanıtı; spec 0031 Req 10). */
export const JOB_001_COMPLETED = {
  ...JOB_001_ALL_COLLECTED,
  status: 'completed',
  version: 4,
  closedOn: '2026-12-06',
  closedBy: SELIM.name,
};

export const CANCEL_REASON = 'Müşteri projeyi durdurdu; kalan taksitler sözleşme feshiyle düştü.';

/** JOB_001_PARTLY_COLLECTED'ın iptal edilmiş hali: tahsil edilmemiş satırlar İPTAL (spec 0031 Req 6). */
export const JOB_001_CANCELLED = {
  ...JOB_001_PARTLY_COLLECTED,
  status: 'cancelled',
  version: 4,
  closedOn: '2026-12-06',
  closedBy: SELIM.name,
  cancelReason: CANCEL_REASON,
  lines: [
    { id: 'line-1', period: '2026-11', amount: '416666.83', status: 'collected' },
    { id: 'line-2', period: '2026-12', amount: '416666.83', status: 'cancelled' },
    { id: 'line-3', period: '2027-01', amount: '416666.84', status: 'cancelled' },
  ],
};

/** Önizleme (sunucunun hesabı): tek seferlik, Aralık 2026. */
export const PREVIEW_ONE_TIME = {
  contractAmount: '1250000.50',
  lines: [{ period: '2026-12', amount: '1250000.50' }],
  total: '1250000.50',
  difference: '0.00',
};

/** Önizleme (sunucunun hesabı): 3 eşit aylık taksit, kuruş farkı son taksitte. */
export const PREVIEW_THREE = {
  contractAmount: '1250000.50',
  lines: [
    { period: '2026-12', amount: '416666.83' },
    { period: '2027-01', amount: '416666.83' },
    { period: '2027-02', amount: '416666.84' },
  ],
  total: '1250000.50',
  difference: '0.00',
};

/** GÖNDERİLDİ 041, geçerli tutarı aylık bedel olarak kazanılacak ₺45.000,00 (spec 0032 AC-2). */
export const QUOTE_041_MONTHLY = {
  ...QUOTE_041_SENT,
  amount: '45000.00',
  amountWhole: '45000',
};

const MONTHS_FROM_2026_12 = [
  '2026-12',
  '2027-01',
  '2027-02',
  '2027-03',
  '2027-04',
  '2027-05',
  '2027-06',
  '2027-07',
  '2027-08',
  '2027-09',
  '2027-10',
  '2027-11',
];

/** Önizleme (sunucunun hesabı): aylık tekrarlı, 12 ay × ₺45.000,00, Aralık 2026'dan. */
export const PREVIEW_RECURRING_12 = {
  contractAmount: '540000.00',
  lines: MONTHS_FROM_2026_12.map((period) => ({ period, amount: '45000.00' })),
  total: '540000.00',
  difference: '0.00',
};

/** Aylık tekrarlı iş (spec 0032 AC-9): 12 ay × ₺45.000,00, aylık bedel sunucudan (`monthlyAmount`). */
export const JOB_001_RECURRING = {
  ...JOB_001,
  contractAmount: '540000.00',
  template: 'recurring',
  installments: 12,
  monthlyAmount: '45000.00',
  lines: MONTHS_FROM_2026_12.map((period, index) => ({
    id: `line-${index + 1}`,
    period,
    amount: '45000.00',
    status: 'pending',
  })),
  lineSummary: {
    collectedCount: 0,
    collectedAmount: '0.00',
    openCount: 12,
    openAmount: '540000.00',
  },
};

/** Elle iş (spec 0032 AC-4, AC-9): 2026-12 ₺375.000,15 ve 2027-03 ₺875.000,35, dönem sırasıyla. */
export const JOB_001_MANUAL = {
  ...JOB_001,
  template: 'manual',
  installments: 2,
  lines: [
    { id: 'line-1', period: '2026-12', amount: '375000.15', status: 'pending' },
    { id: 'line-2', period: '2027-03', amount: '875000.35', status: 'pending' },
  ],
  lineSummary: {
    collectedCount: 0,
    collectedAmount: '0.00',
    openCount: 2,
    openAmount: '1250000.50',
  },
};

/**
 * Önizleme (sunucunun hesabı): süresiz aylık tekrarlı, ilk plan 12 ay × ₺45.000,00, Aralık 2026'dan
 * (spec 0033 Req 2–3; sözleşme = ilk plandaki satırların toplamı, fark 0).
 */
export const PREVIEW_OPEN_ENDED_12 = { ...PREVIEW_RECURRING_12 };

/**
 * Süresiz aylık tekrarlı iş (spec 0033 AC-8): aylık bedel sunucudan (`monthlyAmount`), sözleşme
 * tutarı planlanan satırların toplamı (₺540.000,00), `installments` ilk plandaki satır sayısı.
 */
export const JOB_001_OPEN_ENDED = {
  ...JOB_001_RECURRING,
  template: 'recurring_open_ended',
};

/**
 * JOB_001_OPEN_ENDED, plan iki ay uzamış (Şubat 2027; spec 0033 AC-3, mockup
 * #teklif-kazanildi-suresiz-uzamis): 14 satır, ilk ikisi tahsil edilmiş, sözleşme ₺630.000,00 (sunucudan).
 */
export const JOB_001_OPEN_ENDED_EXTENDED = {
  ...JOB_001_OPEN_ENDED,
  contractAmount: '630000.00',
  lines: [...MONTHS_FROM_2026_12, '2027-12', '2028-01'].map((period, index) => ({
    id: `line-${index + 1}`,
    period,
    amount: '45000.00',
    status: index < 2 ? 'collected' : 'pending',
  })),
  lineSummary: {
    collectedCount: 2,
    collectedAmount: '90000.00',
    openCount: 12,
    openAmount: '540000.00',
  },
};

const MONTHS_FROM_2026_10 = ['2026-10', '2026-11', ...MONTHS_FROM_2026_12];

/**
 * İŞ-006 (spec 0034 AC-4, mockup 0034): süresiz aylık tekrarlı, Ekim 2026'dan 14 satır × ₺45.000,00,
 * Ekim ve Kasım 2026 tahsil edilmiş; sözleşme (planlanan) ₺630.000,00 — sunucudan.
 */
export const JOB_006_OPEN_ENDED = {
  ...JOB_001_OPEN_ENDED,
  id: 'd0000006-0000-4000-8000-000000000006',
  number: 'İŞ-006',
  contractAmount: '630000.00',
  wonDate: '2026-10-10',
  startPeriod: '2026-10',
  version: 7,
  lines: MONTHS_FROM_2026_10.map((period, index) => ({
    id: `line-${index + 1}`,
    period,
    amount: '45000.00',
    status: index < 2 ? 'collected' : 'pending',
  })),
  lineSummary: {
    collectedCount: 2,
    collectedAmount: '90000.00',
    openCount: 12,
    openAmount: '540000.00',
  },
};

/** Sonlandırma önizlemesi (sunucunun hesabı; spec 0034 AC-3): son ay Mart 2027. */
export const END_PREVIEW_2027_03 = {
  endPeriod: '2027-03',
  earliestPeriod: '2026-11',
  latestPeriod: '2027-11',
  removedCount: 8,
  removedAmount: '360000.00',
  remainingCount: 6,
  newContractAmount: '270000.00',
  collectedCount: 2,
  collectedAmount: '90000.00',
};

/** Sonlandırma önizlemesi: varsayılan son ay (kurumun bu ayı, Aralık 2026). */
export const END_PREVIEW_2026_12 = {
  ...END_PREVIEW_2027_03,
  endPeriod: '2026-12',
  removedCount: 11,
  removedAmount: '495000.00',
  remainingCount: 3,
  newContractAmount: '135000.00',
};

/** JOB_006_OPEN_ENDED, son ay Mart 2027 ile sonlandırılmış (sunucunun POST yanıtı; spec 0034 Req 8). */
export const JOB_006_ENDED = {
  ...JOB_006_OPEN_ENDED,
  contractAmount: '270000.00',
  version: 8,
  lines: JOB_006_OPEN_ENDED.lines.slice(0, 6),
  endedPeriod: '2027-03',
  endedOn: '2026-12-14',
  endedBy: 'Derya Akın',
  lineSummary: {
    collectedCount: 2,
    collectedAmount: '90000.00',
    openCount: 4,
    openAmount: '180000.00',
  },
};
