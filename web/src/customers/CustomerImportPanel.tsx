// Excel'den müşteri aktarımı paneli — spec 0021 Req 1–9, mockup 0021 #aktar-*. Davranış ortak `ImportPanel`
// bileşenindedir (spec 0022 ile çıkarıldı); burada yalnız müşteri uçları, başlıklar ve iletiler.
import { api, type CustomerImportPreview } from '../api/client';
import { ImportPanel, serverMessage } from '../imports/ImportPanel';

export { NETWORK_MESSAGE, TOO_LARGE_MESSAGE } from '../imports/ImportPanel';
export const SERVER_MESSAGE = serverMessage('müşteri');

const COLUMNS = ['Unvan', 'Yetkili kişi', 'E-posta', 'Telefon', 'Etiketler'] as const;

type SampleRow = CustomerImportPreview['sample'][number];

interface CustomerImportPanelProps {
  onClose: () => void;
  /** Aktarım başarılı: liste yenilenir. */
  onImported: () => void;
}

export function CustomerImportPanel({ onClose, onImported }: CustomerImportPanelProps) {
  return (
    <ImportPanel<CustomerImportPreview, SampleRow>
      noun="müşteri"
      title="Excel'den müşteri aktar"
      rules="Yalnız Unvan zorunlu; etiketleri virgülle ayırın. En fazla 5 MB, 10.000 satır; yalnız .xlsx."
      templateFile="musteri-sablonu.xlsx"
      columns={COLUMNS}
      sample={(data) => data.sample}
      cells={(row) => [
        row.title,
        row.contactName ?? '—',
        row.email ?? '—',
        row.phone ?? '—',
        row.tags.length > 0 ? row.tags.join(', ') : '—',
      ]}
      summary={(data) => `${String(data.customerCount)} müşteri aktarılmaya hazır.`}
      preview={(form) =>
        api.POST('/api/customer-imports/preview', {
          body: form as never,
          bodySerializer: (body) => body as FormData,
        })
      }
      importFile={(form) =>
        api.POST('/api/customer-imports', {
          body: form as never,
          bodySerializer: (body) => body as FormData,
        })
      }
      template={() => api.GET('/api/customer-imports/template', { parseAs: 'blob' })}
      onClose={onClose}
      onImported={onImported}
    />
  );
}
