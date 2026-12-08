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
