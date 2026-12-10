import type { Role } from '../api/client';

/**
 * "Tahsil edildi" düğmesini göster mi? Yalnız Sahip ve Finans (spec 0012 Req 6, 15); Satış ve
 * Görüntüleyici görmez. Yalnız arayüz kararıdır; sunucu bu rollerin isteğini reddeder.
 */
export function canCollect(role: Role | undefined): boolean {
  return role === 'owner' || role === 'finance';
}

/**
 * "Tahsilatı geri al" düğmesini göster mi? Tahsil edebilen roller: Sahip ve Finans (spec 0013
 * Req 1, 12). Yalnız arayüz kararıdır; sunucu Satış ve Görüntüleyici isteğini reddeder.
 */
export function canReverse(role: Role | undefined): boolean {
  return canCollect(role);
}
