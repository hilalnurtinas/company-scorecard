import type { Role } from '../api/client';

/**
 * Teklif oluşturma/düzenleme kontrollerini göster mi? Yalnız Sahip ve Satış (spec 0006 Req 9).
 * Yalnız arayüz kararıdır; yetkinin son sözü sunucudadır.
 */
export function canWriteQuotes(role: Role | undefined): boolean {
  return role === 'owner' || role === 'sales';
}
