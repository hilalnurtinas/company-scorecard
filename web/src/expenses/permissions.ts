import type { Role } from '../api/client';

/**
 * Gider ekleme, düzenleme, silme, öneri onayı/atlama ve kategori düğmeleri gösterilsin mi? Sahip ve
 * Finans (spec 0019 Req 12); Satış ve Görüntüleyici ekranı, listeyi, özeti ve önerileri görür. Yalnız
 * arayüz kararıdır; sunucu bu rollerin isteğini reddeder.
 */
export function canEditExpenses(role: Role | undefined): boolean {
  return role === 'owner' || role === 'finance';
}

export const READ_ONLY_NOTE = 'Giderleri yalnız şirket sahibi ve finans değiştirebilir.';
