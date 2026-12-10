import type { Role } from '../api/client';

/**
 * Hedef alanı, "Kaydet" ve "Hedefi kaldır" gösterilsin mi? Yalnız Sahip (spec 0015 Req 7, 12);
 * Finans, Satış ve Görüntüleyici ekranı, paneli ve tarihçeyi görür ama değiştiremez. Yalnız arayüz
 * kararıdır; sunucu bu rollerin isteğini reddeder.
 */
export function canSetTargets(role: Role | undefined): boolean {
  return role === 'owner';
}
