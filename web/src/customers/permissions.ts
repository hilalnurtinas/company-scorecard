import type { Role } from '../api/client';

/**
 * Müşteri kartı yazma kontrollerini göster mi? Yalnız Sahip ve Satış (spec 0005 Req 7).
 * Yalnız arayüz kararıdır; yetkinin son sözü sunucudadır.
 */
export function canWriteCustomers(role: Role | undefined): boolean {
  return role === 'owner' || role === 'sales';
}
