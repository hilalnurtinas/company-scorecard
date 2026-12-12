// Excel'den müşteri aktarımı paneli — spec 0021 Req 1–9, mockup 0021 #aktar-*. Dosya güvenilmeyen girdidir;
// biçim, sınır, doğrulama ve yazma sunucudadır. Önizleme hiçbir şey yazmaz; "Aktar" aynı dosyayı yeniden
// gönderir ve sunucu yeniden doğrular (hep-ya-hiç). Hücre değerleri ve dosya adı loglanmaz.
import { useId, useRef, useState } from 'react';
import {
  api,
  type CustomerImportPreview,
  type ImportCellError,
  type ProblemDetails,
} from '../api/client';

export const NETWORK_MESSAGE = 'Bağlantınızı kontrol edip tekrar deneyin.';
export const TOO_LARGE_MESSAGE = "Dosya 5 MB'tan büyük.";
export const SERVER_MESSAGE =
  'Sunucu isteği tamamlayamadı; hiçbir müşteri aktarılmadı. Yeniden deneyin.';
/** Sunucu sınırıyla aynı (CustomerImportValidation.MaxFileBytes): büyük dosya gönderilmeden reddedilir. */
const MAX_FILE_BYTES = 5 * 1024 * 1024;
const ACCEPT = '.xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet';
const SAMPLE_COLUMNS = ['Unvan', 'Yetkili kişi', 'E-posta', 'Telefon', 'Etiketler'];

type State =
  | { kind: 'idle' }
  | { kind: 'checking'; file: File }
  | { kind: 'preview'; file: File; data: CustomerImportPreview }
  | { kind: 'errors'; file: File; errors: ImportCellError[]; more: number }
  | { kind: 'rejected'; message: string }
  | { kind: 'importing'; file: File; data: CustomerImportPreview }
  | { kind: 'done'; count: number }
  | {
      kind: 'network';
      file: File;
      retry: 'preview' | 'import';
      data?: CustomerImportPreview;
      /** Ağ hatası değilse sunucunun iletisi (409 çakışma, 5xx). */
      message?: string;
    };

function formData(file: File): FormData {
  const form = new FormData();
  form.append('file', file);
  return form;
}

/** 400 dosya reddi: sunucunun iletisi; 413 (istek sınırı): boyut iletisi. */
function rejection(status: number, problem: ProblemDetails | undefined): string | undefined {
  if (status === 413) return TOO_LARGE_MESSAGE;
  if (status === 400 && problem?.code === 'import.file_rejected') return problem.title;
  return undefined;
}

/** Ağ dışı başarısızlık iletisi: 409 çakışmada sunucunun başlığı, diğerlerinde genel ileti (review 1 L-1). */
function serverMessage(status: number, problem: ProblemDetails | undefined): string {
  return status === 409 && problem?.title !== undefined ? problem.title : SERVER_MESSAGE;
}

interface CustomerImportPanelProps {
  onClose: () => void;
  /** Aktarım başarılı: liste yenilenir. */
  onImported: () => void;
}

export function CustomerImportPanel({ onClose, onImported }: CustomerImportPanelProps) {
  const [state, setState] = useState<State>({ kind: 'idle' });
  const inputRef = useRef<HTMLInputElement>(null);
  const inputId = useId();
  const busy = state.kind === 'checking' || state.kind === 'importing';

  async function preview(file: File) {
    if (file.size > MAX_FILE_BYTES) {
      setState({ kind: 'rejected', message: TOO_LARGE_MESSAGE });
      return;
    }
    setState({ kind: 'checking', file });
    try {
      const { data, error, response } = await api.POST('/api/customer-imports/preview', {
        body: formData(file) as never,
        bodySerializer: (body) => body as FormData,
      });
      if (data !== undefined) {
        setState(
          data.valid
            ? { kind: 'preview', file, data }
            : { kind: 'errors', file, errors: data.errors, more: data.moreErrorCount },
        );
        return;
      }
      const message = rejection(response.status, error);
      setState(
        message === undefined
          ? {
              kind: 'network',
              file,
              retry: 'preview',
              message: serverMessage(response.status, error),
            }
          : { kind: 'rejected', message },
      );
    } catch {
      setState({ kind: 'network', file, retry: 'preview' });
    }
  }

  async function importFile(file: File, data: CustomerImportPreview) {
    setState({ kind: 'importing', file, data });
    try {
      const result = await api.POST('/api/customer-imports', {
        body: formData(file) as never,
        bodySerializer: (body) => body as FormData,
      });
      if (result.data !== undefined) {
        setState({ kind: 'done', count: result.data.importedCount });
        onImported();
        return;
      }
      if (result.response.status === 422) {
        // 422 gövdesi aktarım sonucudur (CustomerImportResult): satır hataları ya da çakışma.
        const body = result.error as
          { errors?: ImportCellError[]; moreErrorCount?: number } | undefined;
        setState({
          kind: 'errors',
          file,
          errors: body?.errors ?? [],
          more: body?.moreErrorCount ?? 0,
        });
        return;
      }
      const problem = result.error as ProblemDetails | undefined;
      const message = rejection(result.response.status, problem);
      setState(
        message === undefined
          ? {
              kind: 'network',
              file,
              retry: 'import',
              data,
              message: serverMessage(result.response.status, problem),
            }
          : { kind: 'rejected', message },
      );
    } catch {
      setState({ kind: 'network', file, retry: 'import', data });
    }
  }

  async function downloadTemplate() {
    const { data } = await api.GET('/api/customer-imports/template', { parseAs: 'blob' });
    if (data === undefined || typeof URL.createObjectURL !== 'function') return;
    const url = URL.createObjectURL(data);
    const link = document.createElement('a');
    link.href = url;
    link.download = 'musteri-sablonu.xlsx';
    link.click();
    URL.revokeObjectURL(url);
  }

  function chooseFile() {
    inputRef.current?.click();
  }

  const picker = (
    <input
      ref={inputRef}
      id={inputId}
      className="cs-sr"
      type="file"
      accept={ACCEPT}
      // Etiketi ("Dosya seç") yalnız boş panelde; başka durumda "Başka dosya seç" düğmesi seçiciyi açar ve gizli
      // giriş sekme sırasından çıkar (review 3 R3-L-1).
      tabIndex={state.kind === 'idle' ? undefined : -1}
      aria-hidden={state.kind === 'idle' ? undefined : true}
      onChange={(event) => {
        const file = event.target.files?.[0];
        event.target.value = '';
        if (file !== undefined) void preview(file);
      }}
    />
  );
  const otherFile = (
    <div className="ix-actions">
      <button className="sk-btn" type="button" onClick={chooseFile}>
        Başka dosya seç
      </button>
    </div>
  );
  const fileLine =
    'file' in state ? <p className="ix-note">Seçilen dosya: {state.file.name}</p> : null;

  return (
    <section className="cs-panel" aria-label="Excel'den müşteri aktar" aria-busy={busy}>
      <div className="cs-panel-head">
        <h3>Excel'den müşteri aktar</h3>
        <button
          className="cs-x"
          type="button"
          aria-label="Paneli kapat"
          onClick={onClose}
          disabled={busy}
        >
          ×
        </button>
      </div>
      {picker}
      {(state.kind === 'idle' || state.kind === 'rejected') && (
        <>
          <p className="ix-note">
            Yalnız Unvan zorunlu; etiketleri virgülle ayırın. En fazla 5 MB, 10.000 satır; yalnız
            .xlsx.
          </p>
          <p>
            <button className="ix-link" type="button" onClick={() => void downloadTemplate()}>
              Şablonu indir
            </button>{' '}
            <span className="ix-note">(musteri-sablonu.xlsx)</span>
          </p>
        </>
      )}
      {state.kind === 'idle' && (
        <div
          className="ix-drop"
          onDragOver={(event) => {
            event.preventDefault();
          }}
          onDrop={(event) => {
            event.preventDefault();
            const file = event.dataTransfer.files[0];
            if (file !== undefined) void preview(file);
          }}
        >
          <label className="sk-btn" htmlFor={inputId}>
            Dosya seç
          </label>
          <p className="ix-note">ya da dosyayı buraya bırakın</p>
        </div>
      )}
      {state.kind === 'rejected' && (
        <>
          <div className="sk-state sk-state-error" role="alert">
            <h3>{state.message === TOO_LARGE_MESSAGE ? 'Dosya çok büyük' : 'Dosya reddedildi'}</h3>
            <p>{state.message}</p>
          </div>
          {otherFile}
        </>
      )}
      {fileLine}
      {state.kind === 'checking' && <p role="status">Dosya denetleniyor…</p>}
      {(state.kind === 'preview' || state.kind === 'importing') && (
        <>
          <p className="ix-sum" role="status">
            {state.kind === 'importing'
              ? 'Aktarılıyor…'
              : `${String(state.data.customerCount)} müşteri aktarılmaya hazır.`}
          </p>
          {state.data.ignoredColumns.length > 0 && (
            <p className="ix-note">Okunmayan sütunlar: {state.data.ignoredColumns.join(', ')}</p>
          )}
          <div className="sk-table-wrap">
            <table className="sk-table">
              <caption className="cs-sr">Önizleme: ilk 10 satır</caption>
              <thead>
                <tr>
                  {SAMPLE_COLUMNS.map((c) => (
                    <th key={c} scope="col">
                      {c}
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {state.data.sample.map((row, i) => (
                  <tr key={i}>
                    <td>{row.title}</td>
                    <td>{row.contactName ?? '—'}</td>
                    <td>{row.email ?? '—'}</td>
                    <td>{row.phone ?? '—'}</td>
                    <td>{row.tags.length > 0 ? row.tags.join(', ') : '—'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <p className="ix-note">İlk 10 satır gösteriliyor.</p>
          <div className="ix-actions">
            <button
              className="sk-btn sk-btn-primary"
              type="button"
              disabled={busy}
              onClick={() => {
                if (state.kind === 'preview') void importFile(state.file, state.data);
              }}
            >
              Aktar
            </button>
            <button className="sk-btn" type="button" disabled={busy} onClick={onClose}>
              Vazgeç
            </button>
          </div>
        </>
      )}
      {state.kind === 'errors' && (
        <>
          <p className="ix-sum" role="status">
            {`${String(state.errors.length + state.more)} hata bulundu. Dosyayı düzeltip yeniden yükleyin; hiçbir müşteri aktarılmadı.`}
          </p>
          <h4>Hatalar</h4>
          <ul className="ix-err">
            {state.errors.map((e) => (
              <li key={`${e.cell}-${e.message}`}>
                {e.cell}: {e.message}
              </li>
            ))}
          </ul>
          {state.more > 0 && <p className="ix-note">ve {state.more} hata daha</p>}
          {otherFile}
        </>
      )}
      {state.kind === 'done' && (
        <>
          <p className="ix-ok" role="status">
            {state.count} müşteri aktarıldı.
          </p>
          <div className="ix-actions">
            <button className="sk-btn" type="button" onClick={onClose}>
              Kapat
            </button>
          </div>
        </>
      )}
      {state.kind === 'network' && (
        <div className="sk-state sk-state-error" role="alert">
          <h3>{state.message === undefined ? 'Dosya gönderilemedi' : 'Aktarım tamamlanamadı'}</h3>
          <p>{state.message ?? NETWORK_MESSAGE}</p>
          <button
            className="sk-btn"
            type="button"
            onClick={() => {
              if (state.retry === 'import' && state.data !== undefined) {
                void importFile(state.file, state.data);
              } else {
                void preview(state.file);
              }
            }}
          >
            Yeniden dene
          </button>
        </div>
      )}
    </section>
  );
}
