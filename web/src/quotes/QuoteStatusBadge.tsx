// Teklifin durum rozeti — spec 0011 Req 14: kazanılmış teklif iş numarasını taşır
// ("KAZANILDI → İŞ-001", design-system Badge README). Diğer durumlar StatusBadge'in eşlemesiyle.
import type { Quote } from '../api/client';
import { StatusBadge } from './StatusBadge';

export function QuoteStatusBadge({ quote }: { quote: Pick<Quote, 'status' | 'jobNumber'> }) {
  if (quote.status === 'won' && quote.jobNumber !== undefined) {
    return <span className="sk-badge sk-badge-success">KAZANILDI → {quote.jobNumber}</span>;
  }
  return <StatusBadge status={quote.status} />;
}
