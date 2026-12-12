// Excel'den açık teklif aktarımı paneli — spec 0022 Req 1–6, mockup 0022 #aktar-*. Ortak `ImportPanel` (0021);
// teklife özgü: sekiz başlık, toplam tutarlı özet, olası tekrar uyarıları ve "Tekrarları da aktar" onayı. Tutar ve
// toplam sunucudan kuruşsuz gelir; önyüz yalnız biçimler (yasak 7).
import { api, type QuoteImportPreview } from '../api/client';
import { ImportPanel, serverMessage } from '../imports/ImportPanel';
import { formatAmountWhole, formatDate } from './formatAmount';

export const SERVER_MESSAGE = serverMessage('teklif');

const COLUMNS = [
  'Müşteri',
  'Konu',
  'Tutar',
  'Teklif tarihi',
  'Gönderim tarihi',
  'Sorumlu',
] as const;

type SampleRow = QuoteImportPreview['sample'][number];

interface QuoteImportPanelProps {
  onClose: () => void;
  /** Aktarım başarılı: liste yenilenir. */
  onImported: () => void;
}

export function QuoteImportPanel({ onClose, onImported }: QuoteImportPanelProps) {
  return (
    <ImportPanel<QuoteImportPreview, SampleRow>
      noun="teklif"
      title="Excel'den teklif aktar"
      rules="Zorunlu: Müşteri, Konu, Tutar (KDV hariç), Teklif tarihi. Sorumluyu e-postayla yazın; müşterileri önce aktarın. En fazla 5 MB, 10.000 satır; yalnız .xlsx."
      templateFile="teklif-sablonu.xlsx"
      columns={COLUMNS}
      sample={(data) => data.sample}
      cells={(row) => [
        row.customerTitle,
        row.subject,
        <span key="amount" className="sk-amount">
          {formatAmountWhole(row.amountWhole)}
        </span>,
        formatDate(row.quoteDate),
        formatDate(row.sentDate),
        row.assigneeName,
      ]}
      summary={(data) =>
        `${String(data.quoteCount)} teklif aktarılmaya hazır · toplam ${formatAmountWhole(data.totalWhole)}`
      }
      preview={(form) =>
        api.POST('/api/quote-imports/preview', {
          body: form as never,
          bodySerializer: (body) => body as FormData,
        })
      }
      importFile={(form, confirmDuplicates) =>
        api.POST('/api/quote-imports', {
          params: { query: confirmDuplicates ? { confirmDuplicates: true } : {} },
          body: form as never,
          bodySerializer: (body) => body as FormData,
        })
      }
      template={() => api.GET('/api/quote-imports/template', { parseAs: 'blob' })}
      onClose={onClose}
      onImported={onImported}
    />
  );
}
