import type { Role } from '../api/client';

/**
 * Teklif oluşturma/düzenleme kontrollerini göster mi? Yalnız Sahip ve Satış (spec 0006 Req 9).
 * Yalnız arayüz kararıdır; yetkinin son sözü sunucudadır.
 */
export function canWriteQuotes(role: Role | undefined): boolean {
  return role === 'owner' || role === 'sales';
}

/**
 * "Kazanıldı" düğmesini göster mi? Yalnız Sahip ve Satış (spec 0011 Req 15); Finans ve
 * Görüntüleyici görmez. Yalnız arayüz kararıdır; sunucu bu rollerin isteğini reddeder.
 */
export function canWinQuotes(role: Role | undefined): boolean {
  return role === 'owner' || role === 'sales';
}

/**
 * "İşi tamamla" ve "İşi iptal et" düğmelerini göster mi? Yalnız Sahip ve Finans (spec 0031 Req 2);
 * Satış ve Görüntüleyici görmez. Yalnız arayüz kararıdır; sunucu bu rollerin isteğini reddeder.
 */
export function canTransitionJob(role: Role | undefined): boolean {
  return role === 'owner' || role === 'finance';
}

/**
 * "Yeni iş" (teklifsiz doğrudan sözleşme) düğmesini göster mi? Sahip, Satış ve Finans (spec 0036
 * Req 1, 12); Görüntüleyici görmez. Yalnız arayüz kararıdır; sunucu Görüntüleyicinin isteğini reddeder.
 */
export function canOpenDirectJob(role: Role | undefined): boolean {
  return role === 'owner' || role === 'sales' || role === 'finance';
}
