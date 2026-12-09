import type { Quote } from '../api/client';

/** Durum rozeti — tek kaynak: design-system Badge README (TASLAK, VAZGEÇİLDİ nötr; GÖNDERİLDİ bilgi; REVİZYONDA uyarı; KAZANILDI başarı; KAYBEDİLDİ tehlike). */
const STATUS_BADGES: Record<Quote['status'], { label: string; className: string }> = {
  draft: { label: 'TASLAK', className: 'sk-badge' },
  sent: { label: 'GÖNDERİLDİ', className: 'sk-badge sk-badge-info' },
  revised: { label: 'REVİZYONDA', className: 'sk-badge sk-badge-warning' },
  won: { label: 'KAZANILDI', className: 'sk-badge sk-badge-success' },
  lost: { label: 'KAYBEDİLDİ', className: 'sk-badge sk-badge-danger' },
  abandoned: { label: 'VAZGEÇİLDİ', className: 'sk-badge' },
};

export function StatusBadge({ status }: { status: Quote['status'] }) {
  const badge = STATUS_BADGES[status];
  return <span className={badge.className}>{badge.label}</span>;
}
