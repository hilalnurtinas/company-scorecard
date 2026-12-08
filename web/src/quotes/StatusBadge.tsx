import type { Quote } from '../api/client';

/** Durum rozeti — tek kaynak: design-system Badge README (TASLAK = nötr `sk-badge`). */
const STATUS_BADGES: Record<Quote['status'], { label: string; className: string }> = {
  draft: { label: 'TASLAK', className: 'sk-badge' },
};

export function StatusBadge({ status }: { status: Quote['status'] }) {
  const badge = STATUS_BADGES[status];
  return <span className={badge.className}>{badge.label}</span>;
}
