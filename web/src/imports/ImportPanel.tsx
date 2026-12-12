// Excel'den aktarım paneli — spec 0021 (müşteri) ve 0022 (açık teklif) ortak bileşeni; mockup 0021/0022 #aktar-*.
// Dosya güvenilmeyen girdidir: biçim, sınır, doğrulama ve yazma sunucudadır. Önizleme hiçbir şey yazmaz; "Aktar"
// aynı dosyayı yeniden gönderir ve sunucu yeniden doğrular (hep-ya-hiç). Hücre değerleri ve dosya adı loglanmaz.
import { useId, useRef, useState, type ReactNode } from 'react';
import type { ImportCellError, ProblemDetails } from '../api/client';

export const NETWORK_MESSAGE = 'Bağlantınızı kontrol edip tekrar deneyin.';
export const TOO_LARGE_MESSAGE = "Dosya 5 MB'tan büyük.";
/** Sunucu sınırıyla aynı (ImportFile.MaxFileBytes): büyük dosya gönderilmeden reddedilir. */
const MAX_FILE_BYTES = 5 * 1024 * 1024;
const ACCEPT = '.xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet';

/** Önizleme yanıtlarının ortak alanları; olası tekrar yalnız teklif aktarımında (0022 Req 5). */
export interface ImportPreviewBase {
  valid: boolean;
  ignoredColumns: string[];
  errors: ImportCellError[];
  moreErrorCount: number;
  duplicates?: ImportCellError[];
  moreDuplicateCount?: number;
}

/** openapi-fetch sonucu (yalnız kullanılan alanlar). */
export interface ImportCall<T> {
  data?: T;
  error?: unknown;
  response: Response;
}

interface ImportFailure {
  errors?: ImportCellError[];
  moreErrorCount?: number;
  duplicates?: ImportCellError[];
  moreDuplicateCount?: number;
}

export interface ImportPanelProps<P extends ImportPreviewBase, S> {
  /** "müşteri", "teklif" — iletilerde. */
  noun: string;
  title: string;
  rules: string;
  templateFile: string;
  columns: readonly string[];
  sample: (preview: P) => readonly S[];
  cells: (row: S) => readonly ReactNode[];
  summary: (preview: P) => string;
  /** Özetin altındaki ek notlar (ör. geçmiş ay sayısı; spec 0023). */
  notes?: (preview: P) => readonly string[];
  /** Olası tekrar notunun "kurumda aynı …" kısmı (özelliğe göre). */
  duplicateNote?: string;
  preview: (form: FormData) => Promise<ImportCall<P>>;
  importFile: (
    form: FormData,
    confirmDuplicates: boolean,
  ) => Promise<ImportCall<{ importedCount: number }>>;
  template: () => Promise<{ data?: Blob }>;
  onClose: () => void;
  /** Aktarım başarılı: liste yenilenir. */
  onImported: () => void;
}

type State<P> =
  | { kind: 'idle' }
  | { kind: 'checking'; file: File }
  | { kind: 'preview'; file: File; data: P }
  | { kind: 'errors'; file: File; errors: ImportCellError[]; more: number }
  | { kind: 'rejected'; message: string }
  | { kind: 'importing'; file: File; data: P }
  | { kind: 'done'; count: number }
  | {
      kind: 'network';
      file: File;
      retry: 'preview' | 'import';
      data?: P;
      /** Ağ hatası değilse sunucunun iletisi (409 çakışma, 5xx). */
      message?: string;
    };

function formData(file: File): FormData {
  const form = new FormData();
  form.append('file', file);
  return form;
}

/** 400 dosya reddi: sunucunun iletisi; 413 (istek sınırı): boyut iletisi. */
function rejection(status: number, error: unknown): string | undefined {
  const problem = error as ProblemDetails | undefined;
  if (status === 413) return TOO_LARGE_MESSAGE;
  if (status === 400 && problem?.code === 'import.file_rejected') return problem.title;
  return undefined;
}

export function serverMessage(noun: string): string {
  return `Sunucu isteği tamamlayamadı; hiçbir ${noun} aktarılmadı. Yeniden deneyin.`;
}

export function ImportPanel<P extends ImportPreviewBase, S>(props: ImportPanelProps<P, S>) {
  const { noun, title, onClose, onImported } = props;
  const [state, setState] = useState<State<P>>({ kind: 'idle' });
  const [confirmed, setConfirmed] = useState(false);
  const inputRef = useRef<HTMLInputElement>(null);
  const inputId = useId();
  const busy = state.kind === 'checking' || state.kind === 'importing';

  /** Ağ dışı başarısızlık: 409 çakışmada sunucunun başlığı, diğerlerinde genel ileti (0021 review 1 L-1). */
  function failure(status: number, error: unknown): string {
    const problem = error as ProblemDetails | undefined;
    return status === 409 && problem?.title !== undefined ? problem.title : serverMessage(noun);
  }

  async function preview(file: File) {
    if (file.size > MAX_FILE_BYTES) {
      setState({ kind: 'rejected', message: TOO_LARGE_MESSAGE });
      return;
    }
    setConfirmed(false);
    setState({ kind: 'checking', file });
    try {
      const { data, error, response } = await props.preview(formData(file));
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
          ? { kind: 'network', file, retry: 'preview', message: failure(response.status, error) }
          : { kind: 'rejected', message },
      );
    } catch {
      setState({ kind: 'network', file, retry: 'preview' });
    }
  }

  async function importFile(file: File, data: P) {
    setState({ kind: 'importing', file, data });
    try {
      const result = await props.importFile(formData(file), confirmed);
      if (result.data !== undefined) {
        setState({ kind: 'done', count: result.data.importedCount });
        onImported();
        return;
      }
      if (result.response.status === 422) {
        // 422 gövdesi aktarım sonucudur: satır hataları, çakışma ya da onaylanmamış olası tekrar.
        const body = result.error as ImportFailure | undefined;
        const errors = body?.errors ?? [];
        if (errors.length === 0 && (body?.duplicates?.length ?? 0) > 0) {
          setConfirmed(false);
          setState({
            kind: 'preview',
            file,
            data: {
              ...data,
              duplicates: body?.duplicates,
              moreDuplicateCount: body?.moreDuplicateCount ?? 0,
            },
          });
          return;
        }
        setState({ kind: 'errors', file, errors, more: body?.moreErrorCount ?? 0 });
        return;
      }
      const message = rejection(result.response.status, result.error);
      setState(
        message === undefined
          ? {
              kind: 'network',
              file,
              retry: 'import',
              data,
              message: failure(result.response.status, result.error),
            }
          : { kind: 'rejected', message },
      );
    } catch {
      setState({ kind: 'network', file, retry: 'import', data });
    }
  }

  async function downloadTemplate() {
    const { data } = await props.template();
    if (data === undefined || typeof URL.createObjectURL !== 'function') return;
    const url = URL.createObjectURL(data);
    const link = document.createElement('a');
    link.href = url;
    link.download = props.templateFile;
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
      // giriş sekme sırasından çıkar (0021 review 3 R3-L-1).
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

  const duplicates =
    state.kind === 'preview' || state.kind === 'importing' ? (state.data.duplicates ?? []) : [];
  const moreDuplicates =
    state.kind === 'preview' || state.kind === 'importing'
      ? (state.data.moreDuplicateCount ?? 0)
      : 0;
  const needsConfirmation = duplicates.length > 0;

  return (
    <section className="cs-panel" aria-label={title} aria-busy={busy}>
      <div className="cs-panel-head">
        <h3>{title}</h3>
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
          <p className="ix-note">{props.rules}</p>
          <p>
            <button className="ix-link" type="button" onClick={() => void downloadTemplate()}>
              Şablonu indir
            </button>{' '}
            <span className="ix-note">({props.templateFile})</span>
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
            {state.kind === 'importing' ? 'Aktarılıyor…' : props.summary(state.data)}
          </p>
          {state.data.ignoredColumns.length > 0 && (
            <p className="ix-note">Okunmayan sütunlar: {state.data.ignoredColumns.join(', ')}</p>
          )}
          {props.notes?.(state.data).map((note) => (
            <p key={note} className="ix-note">
              {note}
            </p>
          ))}
          {needsConfirmation && (
            <>
              <p className="ix-note">
                {`${String(duplicates.length + moreDuplicates)} satır olası tekrar: ${props.duplicateNote ?? 'kurumda aynı müşteri, konu, tutar ve teklif tarihiyle bir teklif var.'}`}
              </p>
              <h4>Olası tekrarlar</h4>
              <ul className="ix-warn">
                {duplicates.map((d) => (
                  <li key={`${d.cell}-${d.message}`}>
                    {d.cell}: {d.message}
                  </li>
                ))}
              </ul>
              {moreDuplicates > 0 && (
                <p className="ix-note">ve {moreDuplicates} olası tekrar daha</p>
              )}
            </>
          )}
          <div className="sk-table-wrap">
            <table className="sk-table">
              <caption className="cs-sr">Önizleme: ilk 10 satır</caption>
              <thead>
                <tr>
                  {props.columns.map((c) => (
                    <th key={c} scope="col">
                      {c}
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {props.sample(state.data).map((row, i) => (
                  <tr key={i}>
                    {props.cells(row).map((cell, j) => (
                      <td key={j}>{cell}</td>
                    ))}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <p className="ix-note">İlk 10 satır gösteriliyor.</p>
          {needsConfirmation && (
            <p>
              <label>
                <input
                  type="checkbox"
                  checked={confirmed}
                  disabled={busy}
                  onChange={(event) => {
                    setConfirmed(event.target.checked);
                  }}
                />{' '}
                Tekrarları da aktar
              </label>
            </p>
          )}
          <div className="ix-actions">
            <button
              className="sk-btn sk-btn-primary"
              type="button"
              disabled={busy || (needsConfirmation && !confirmed)}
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
            {`${String(state.errors.length + state.more)} hata bulundu. Dosyayı düzeltip yeniden yükleyin; hiçbir ${noun} aktarılmadı.`}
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
            {state.count} {noun} aktarıldı.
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
