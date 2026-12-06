// Müşteri testleri için uydurma veri ve URL'ye göre yanıt veren sahte API.
import { json, ORGANIZATION, type Handler } from './fetch';

type Role = 'owner' | 'sales' | 'finance' | 'viewer';

export const SELVI = {
  id: '11111111-1111-4111-8111-111111111111',
  title: 'Selvi Yapı Ltd. Şti.',
  contactName: 'Burak Selvi',
  email: 'burak@selvi.example',
  phone: '0232 555 09 90',
  tags: ['inşaat'],
  version: 7,
};

export const MAVIKENT = {
  id: '22222222-2222-4222-8222-222222222222',
  title: 'Mavikent Gıda',
  phone: '0242 555 08 80',
  tags: ['gıda'],
  version: 3,
};

export const CINAR = {
  id: '33333333-3333-4333-8333-333333333333',
  title: 'Çınar Mimarlık',
  contactName: 'Elif Çınar',
  email: 'elif@cinar.example',
  phone: '0312 555 03 30',
  tags: ['mimari', 'kamu'],
  version: 1,
};

export function customerPage(items: unknown[], total = items.length, page = 1) {
  return { items, total, page, pageSize: 50 };
}

/** /api/organizations/current → verilen rol; diğer istekler `api` işleyicisine. */
export function withOrganization(role: Role, api: Handler): Handler {
  return (request) =>
    new URL(request.url).pathname === '/api/organizations/current'
      ? json(200, { ...ORGANIZATION, role })
      : api(request);
}
