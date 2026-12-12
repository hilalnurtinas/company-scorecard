// Excel'den gider aktarımı paneli — spec 0023 Req 1–6, mockup 0023 #aktar-*. Ortak `ImportPanel` (0021–0022);
// gidere özgü: dört başlık, toplamlı özet, geçmiş ay notu (BR-12), olası tekrar uyarıları ve onay. Tutar ve toplam
// sunucudan kuruşsuz gelir; önyüz yalnız biçimler (yasak 7).
import { api, type ExpenseImportPreview } from '../api/client';
import { ImportPanel, serverMessage } from '../imports/ImportPanel';
import { formatAmountWhole, formatDate } from './format';

export const SERVER_MESSAGE = serverMessage('gider');

const COLUMNS = ['Tarih', 'Kategori', 'Tutar', 'Açıklama'] as const;

type SampleRow = ExpenseImportPreview['sample'][number];

interface ExpenseImportPanelProps {
  onClose: () => void;
  /** Aktarım başarılı: ay yenilenir. */
  onImported: () => void;
}

export function ExpenseImportPanel({ onClose, onImported }: ExpenseImportPanelProps) {
  return (
    <ImportPanel<ExpenseImportPreview, SampleRow>
      noun="gider"
      title="Excel'den gider aktar"
      rules="Zorunlu: Tarih, Kategori, Tutar (KDV hariç). Kategori Giderler ekranındaki bir kategorinin adı olmalı. Tarih geçen yılın Ocak ayından gelecek yılın Aralık ayına kadar. En fazla 5 MB, 10.000 satır; yalnız .xlsx."
      templateFile="gider-sablonu.xlsx"
      columns={COLUMNS}
      sample={(data) => data.sample}
      cells={(row) => [
        formatDate(row.date),
        row.categoryName,
        <span key="amount" className="sk-amount">
          {formatAmountWhole(row.amountWhole)}
        </span>,
        row.description ?? '—',
      ]}
      summary={(data) =>
        `${String(data.expenseCount)} gider aktarılmaya hazır · toplam ${formatAmountWhole(data.totalWhole)}`
      }
      notes={(data) =>
        data.pastCount > 0
          ? [`${String(data.pastCount)} gider geçmiş aylara yazılacak; olay kaydında işaretlenir.`]
          : []
      }
      duplicateNote="kurumda aynı tarih, kategori, tutar ve açıklamayla bir gider var."
      preview={(form) =>
        api.POST('/api/expense-imports/preview', {
          body: form as never,
          bodySerializer: (body) => body as FormData,
        })
      }
      importFile={(form, confirmDuplicates) =>
        api.POST('/api/expense-imports', {
          params: { query: confirmDuplicates ? { confirmDuplicates: true } : {} },
          body: form as never,
          bodySerializer: (body) => body as FormData,
        })
      }
      template={() => api.GET('/api/expense-imports/template', { parseAs: 'blob' })}
      onClose={onClose}
      onImported={onImported}
    />
  );
}
