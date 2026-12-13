// Teklif PDF'i — spec 0027 (mockup 0027 #teklif-panel-gonderildi, -taslak, -kaydedilmemis, -hazirlaniyor,
// -hata, -goruntuleyici, #teklif-eski-surum). Belge sunucuda üretilir; önyüz yalnız indirir.
import { useId, useRef, useState } from 'react';
import { api, type Quote } from '../api/client';
import { UNSAVED_CHANGES_HINT } from './messages';

/** "R1" → 1. */
function revisionNo(label: string): number {
  return Number.parseInt(label.slice(1), 10);
}

/**
 * Panelin indirdiği sürüm (Req 1, 3): REVİZYONDA'da açık (taslak) revizyon, diğerlerinde geçerli sürüm.
 * Taslak = sürüm gönderilmemiş (TASLAK teklif, açık revizyon, hiç gönderilmeden kapanmış teklif).
 */
export function currentPdfRevision(quote: Quote): { revision: string; draft: boolean } {
  if (quote.draftRevision !== undefined)
    return { revision: quote.draftRevision.revision, draft: true };
  return { revision: quote.currentRevision, draft: quote.sentDate === undefined };
}

function fileNameFrom(response: Response, fallback: string): string {
  const header = response.headers.get('Content-Disposition') ?? '';
  const match = /filename="?([^";]+)"?/i.exec(header);
  return match?.[1] ?? fallback;
}

interface QuotePdfButtonProps {
  quote: Pick<Quote, 'id' | 'number'>;
  /** Sürüm etiketi: "R0", "R1", … */
  revision: string;
  /** Sürüm gönderilmemiş: "Taslak filigranlı iner." notu. */
  draft: boolean;
  /** Düğme metni: panelde "PDF indir", sürüm görünümünde "Bu sürümü PDF indir". */
  label?: string;
  /** Kaydedilmemiş değişiklik: düğme pasif ve ipucu (Req 2). */
  unsaved?: boolean;
  /**
   * Panelin mevcut "Önce değişiklikleri kaydedin." ipucunun kimliği: verilirse düğme ona bağlanır ve ipucu
   * ikinci kez yazılmaz (review 1 L-2); verilmezse düğme kendi ipucunu gösterir.
   */
  unsavedHintId?: string;
}

type Status = 'idle' | 'busy' | 'error';

/**
 * "PDF indir" (Req 1–3, UX): indirirken pasif ve "PDF hazırlanıyor…" (tek istek), hata iletisi ve "Tekrar dene",
 * taslak notu, kaydedilmemiş değişiklikte pasif + ipucu. Hazırlanırken düğme `aria-disabled` olur
 * (gerçek `disabled` odağı düşürürdü; odak düğmede kalır).
 */
export function QuotePdfButton({
  quote,
  revision,
  draft,
  label = 'PDF indir',
  unsaved = false,
  unsavedHintId,
}: QuotePdfButtonProps) {
  const [status, setStatus] = useState<Status>('idle');
  const pending = useRef(false);
  const buttonRef = useRef<HTMLButtonElement>(null);
  const ownHintId = useId();
  const hintId = unsavedHintId ?? ownHintId;
  const busy = status === 'busy';

  async function download() {
    if (pending.current || unsaved) return;
    pending.current = true;
    setStatus('busy');
    try {
      const { data, response } = await api.GET('/api/quotes/{id}/revisions/{no}/pdf', {
        params: { path: { id: quote.id, no: revisionNo(revision) } },
        parseAs: 'blob',
      });
      if (data === undefined || !response.ok) {
        setStatus('error');
        return;
      }
      const fallback = `${quote.number}-${revision}${draft ? '-TASLAK' : ''}.pdf`;
      if (typeof URL.createObjectURL === 'function') {
        const url = URL.createObjectURL(data);
        const link = document.createElement('a');
        link.href = url;
        link.download = fileNameFrom(response, fallback);
        link.click();
        URL.revokeObjectURL(url);
      }
      setStatus('idle');
    } catch {
      setStatus('error');
    } finally {
      pending.current = false;
    }
  }

  return (
    <>
      <div className="qt-doc">
        <button
          ref={buttonRef}
          className="sk-btn"
          type="button"
          aria-label={`Teklif PDF'ini indir (${quote.number} ${revision})`}
          aria-disabled={busy || undefined}
          disabled={unsaved}
          aria-describedby={unsaved ? hintId : undefined}
          onClick={() => void download()}
        >
          <svg
            viewBox="0 0 24 24"
            fill="none"
            stroke="currentColor"
            strokeWidth="2"
            strokeLinecap="round"
            strokeLinejoin="round"
            aria-hidden="true"
          >
            <path d="M12 4v11M7 10l5 5 5-5M5 20h14" />
          </svg>
          {busy ? 'PDF hazırlanıyor…' : label}
        </button>
        {unsaved
          ? unsavedHintId === undefined && (
              <span className="qt-doc-note" id={ownHintId}>
                {UNSAVED_CHANGES_HINT}
              </span>
            )
          : draft && <span className="qt-doc-note">Taslak filigranlı iner.</span>}
        <span className="qt-sr" role="status" aria-live="polite">
          {busy ? 'PDF hazırlanıyor…' : ''}
        </span>
      </div>
      {status === 'error' && (
        <div className="qt-doc-error" role="alert">
          <span>PDF oluşturulamadı. Tekrar deneyin.</span>
          <button
            className="sk-btn"
            type="button"
            onClick={() => {
              // "Tekrar dene" hata kutusuyla kaybolur: odak ana düğmeye taşınır (review 1 L-1).
              buttonRef.current?.focus();
              void download();
            }}
          >
            Tekrar dene
          </button>
        </div>
      )}
    </>
  );
}
