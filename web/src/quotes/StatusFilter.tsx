// Durum süzgeci — spec 0007 Req 10 (mockup #teklifler-durum-acik); KAZANILDI spec 0011 Req 14. Tek seçimli; süzme sunucuda.
import type { QuoteStatusFilter } from '../api/client';

export const STATUS_FILTER_OPTIONS: readonly { value: QuoteStatusFilter; label: string }[] = [
  { value: 'all', label: 'Tümü' },
  { value: 'open', label: 'Açık' },
  { value: 'draft', label: 'TASLAK' },
  { value: 'sent', label: 'GÖNDERİLDİ' },
  { value: 'won', label: 'KAZANILDI' },
  { value: 'lost', label: 'KAYBEDİLDİ' },
  { value: 'abandoned', label: 'VAZGEÇİLDİ' },
];

interface StatusFilterProps {
  value: QuoteStatusFilter;
  onChange: (value: QuoteStatusFilter) => void;
}

export function StatusFilter({ value, onChange }: StatusFilterProps) {
  return (
    <div className="qt-filters" role="group" aria-label="Durum süzgeci">
      {STATUS_FILTER_OPTIONS.map((option) => (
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
