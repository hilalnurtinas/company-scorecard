import type { Role } from '../api/client';

/**
 * "Tahsil edildi" düğmesini göster mi? Yalnız Sahip ve Finans (spec 0012 Req 6, 15); Satış ve
 * Görüntüleyici görmez. Yalnız arayüz kararıdır; sunucu bu rollerin isteğini reddeder.
 */
export function canCollect(role: Role | undefined): boolean {
  return role === 'owner' || role === 'finance';
}
