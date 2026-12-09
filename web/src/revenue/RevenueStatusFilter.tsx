// Gelir planı durum süzgeci — spec 0012 Req 3 (mockup 0012 #gelir-plani-dolu). Tek seçimli;
// süzme sunucuda. Açık = BEKLİYOR ve GECİKTİ (varsayılan).
import type { RevenueStatusFilter as Filter } from '../api/client';

export const REVENUE_FILTER_OPTIONS: readonly { value: Filter; label: string }[] = [
  { value: 'open', label: 'Açık' },
  { value: 'overdue', label: 'GECİKTİ' },
  { value: 'collected', label: 'TAHSİL EDİLDİ' },
  { value: 'all', label: 'Tümü' },
];

interface RevenueStatusFilterProps {
  value: Filter;
  onChange: (value: Filter) => void;
}

export function RevenueStatusFilter({ value, onChange }: RevenueStatusFilterProps) {
  return (
    <div className="qt-filters" role="group" aria-label="Durum süzgeci">
      {REVENUE_FILTER_OPTIONS.map((option) => (
        <button
          key={option.value}
          type="button"
          aria-pressed={option.value === value}
          onClick={() => {
            if (option.value !== value) onChange(option.value);
          }}
        >
          {option.label}
        </button>
      ))}
    </div>
  );
}
