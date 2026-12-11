// Hedef tablosu — spec 0015 Req 2–5, mockup 0015 #hedefler-dolu. 12 ay, her üç ayın ardından
// çeyrek satırı, en altta yıl satırı. Çeyrek ve yıl hedefi, ay toplamı, elle çeyrek farkı ve yönü,
// gerçekleşmeler sunucudan gelir; önyüz toplamaz ve karşılaştırmaz, yalnız biçimlendirir
// (docs/architecture.md, yasak 7). Ay ve çeyrek satırları klavyeyle seçilir; yıl satırı seçilemez.
import type { ReactNode } from 'react';
import type { TargetMonth, TargetQuarter, TargetYear } from '../api/client';
import type { TargetPanelRoute } from '../router';
import { formatPeriod } from '../quotes/formatAmount';
import { formatTargetAmount, quarterLabel, yearLabel } from './format';

interface TargetTableProps {
  data: TargetYear;
  /** Paneli açık dönem (satır vurgulanır). */
  selected: TargetPanelRoute;
  onSelect: (scope: 'month' | 'quarter', index: number) => void;
}

function Amount({ value }: { value: string | undefined }) {
  // Hedefi olmayan dönem ve gösterilmeyen gerçekleşme (bu aydan sonraki aylar) "—" (Req 2, 5).
  if (value === undefined) return <span className="cs-muted">—</span>;
  return <span className="sk-amount">{formatTargetAmount(value)}</span>;
}

/**
 * Elle çeyrek hedefinin notu (Req 4): "Elle · ay toplamı ₺1.200.000 (₺100.000 düşük)"; eşitse
 * fark yazılmaz; hiç ay hedefi yoksa "Elle · ay hedefi yok". Fark ve yönü sunucudan gelir.
 */
export function manualQuarterNote(quarter: TargetQuarter): string | undefined {
  if (quarter.manualTarget === undefined) return undefined;
  if (quarter.monthsTotal === undefined) return 'Elle · ay hedefi yok';
  const total = `Elle · ay toplamı ${formatTargetAmount(quarter.monthsTotal)}`;
  if (quarter.difference === undefined || quarter.differenceDirection === undefined) return total;
  const direction = quarter.differenceDirection === 'lower' ? 'düşük' : 'yüksek';
  return `${total} (${formatTargetAmount(quarter.difference)} ${direction})`;
}

/** Ayın çeyreği (1–12 → 1–4): yalnız satır sırası içindir, tutar hesabı değildir. */
function quarterOf(month: number): number {
  return Math.ceil(month / 3);
}

export function TargetTable({ data, selected, onSelect }: TargetTableProps) {
  return (
    <div className="sk-table-wrap">
      <table className="sk-table">
        <caption className="cs-sr">{data.year} hedefleri</caption>
        <thead>
          <tr>
            <th scope="col">Dönem</th>
            <th scope="col" className="num">
              Hedef
            </th>
            <th scope="col" className="num">
              Gerçekleşme {data.year}
            </th>
            <th scope="col" className="num">
              Gerçekleşme {data.year - 1}
            </th>
          </tr>
        </thead>
        <tbody>
          {data.quarters.map((quarter) => (
            <QuarterRows
              key={quarter.quarter}
              quarter={quarter}
              months={data.months.filter((month) => quarterOf(month.month) === quarter.quarter)}
              selected={selected}
              onSelect={onSelect}
            />
          ))}
          <tr className="tg-y">
            <th scope="row">{yearLabel(data.year)}</th>
            <td className="num">
              <Amount value={data.total.target} />
            </td>
            <td className="num">
              <Amount value={data.total.actual} />
            </td>
            <td className="num">
              <Amount value={data.total.previousYearActual} />
            </td>
          </tr>
        </tbody>
      </table>
    </div>
  );
}

interface QuarterRowsProps {
  quarter: TargetQuarter;
  months: TargetMonth[];
  selected: TargetPanelRoute;
  onSelect: (scope: 'month' | 'quarter', index: number) => void;
}

function QuarterRows({ quarter, months, selected, onSelect }: QuarterRowsProps) {
  const note = manualQuarterNote(quarter);
  return (
    <>
      {months.map((month) => (
        <SelectableRow
          key={month.period}
          label={formatPeriod(month.period)}
          selected={selected.kind === 'month' && selected.index === month.month}
          onSelect={() => {
            onSelect('month', month.month);
          }}
        >
          <td className="num">
            <Amount value={month.target} />
          </td>
          <td className="num">
            <Amount value={month.actual} />
          </td>
          <td className="num">
            <Amount value={month.previousYearActual} />
          </td>
        </SelectableRow>
      ))}
      <SelectableRow
        className="tg-q"
        label={quarterLabel(quarter.quarter)}
        selected={selected.kind === 'quarter' && selected.index === quarter.quarter}
        onSelect={() => {
          onSelect('quarter', quarter.quarter);
        }}
      >
        <td className="num">
          <Amount value={quarter.target} />
          {note !== undefined && <span className="tg-warn">{note}</span>}
        </td>
        <td className="num">
          <Amount value={quarter.actual} />
        </td>
        <td className="num">
          <Amount value={quarter.previousYearActual} />
        </td>
      </SelectableRow>
    </>
  );
}

interface SelectableRowProps {
  label: string;
  className?: string;
  selected: boolean;
  onSelect: () => void;
  children: ReactNode;
}

/** Ay ya da çeyrek satırı: tıklama ya da Tab + Enter/Boşluk paneli açar (spec UX). */
function SelectableRow({ label, className, selected, onSelect, children }: SelectableRowProps) {
  const classes = [className, selected ? 'is-selected' : undefined].filter(Boolean).join(' ');
  return (
    <tr
      tabIndex={0}
      className={classes === '' ? undefined : classes}
      aria-current={selected ? 'true' : undefined}
      onClick={onSelect}
      onKeyDown={(event) => {
        if (event.key === 'Enter' || event.key === ' ') {
          event.preventDefault();
          onSelect();
        }
      }}
    >
      <th scope="row">{label}</th>
      {children}
    </tr>
  );
}
