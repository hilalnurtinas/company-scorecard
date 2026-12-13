// Müşteri bağlantısı bölümü — spec 0029 Req 1–3, mockup 0029 #teklif-baglanti-* (yok · oluşturuluyor · hazır · etkin ·
// geri alma onayı · hata · revizyonda · Görüntüleyici). Bağlantı yalnız oluşturma yanıtında görünür; sunucu yalnız
// özetini saklar. Bağlantı `/musteri-teklif#<token>` adresine konur (fragment sunucuya gitmez).
import { useEffect, useRef, useState } from 'react';
import { api, type Quote } from '../api/client';
import { SHARED_QUOTE_PATH } from '../router';
import { formatDate, todayInOrganization } from './formatAmount';

export const SHARE_INTRO =
  "Müşteri, teklifin bu sürümünü hesap açmadan görür ve PDF'ini indirir. Bağlantı 30 gün geçerlidir.";
export const SHARE_ONCE_NOTE =
  'Bağlantı yalnız şimdi görünür; 30 gün geçerlidir. Müşteriye kendi e-postanızla iletin.';
export const SHARE_CREATE_ERROR = 'Bağlantı oluşturulamadı. Tekrar deneyin.';
export const SHARE_REVOKE_ERROR = 'Bağlantı geri alınamadı. Tekrar deneyin.';
export const SHARE_LOAD_ERROR = 'Bağlantı durumu yüklenemedi.';
/** Pano izni yoksa (spec 0024 davet panelindeki metin; review 1 L-1). */
export const SHARE_COPY_FAILED = 'Kopyalanamadı; bağlantıyı seçip kendiniz kopyalayın.';
export const SHARE_REVOKE_CONFIRM =
  'Bağlantı hemen geçersiz olur. Müşteri teklifi bir daha açamaz.';

/** Bağlantı oluşturulamayan durumların nedeni (Req 1). */
export function shareUnavailableReason(status: Quote['status']): string | undefined {
  switch (status) {
    case 'sent':
      return undefined;
    case 'draft':
      return 'Teklif gönderilince müşteri bağlantısı oluşturabilirsiniz.';
    case 'revised':
      return 'Teklif revizyonda. Revizyon gönderilince yeni sürüm için bağlantı oluşturabilirsiniz.';
    default:
      return 'Teklif kapandı; müşteri bağlantısı oluşturulamaz.';
  }
}

/** Sunucunun zaman damgası → kurumun gününde "13.12.2026". */
function formatDay(iso: string): string {
  const date = new Date(iso);
  return Number.isNaN(date.getTime()) ? iso : formatDate(todayInOrganization(date));
}

interface ActiveLink {
  revision: string;
  createdAt: string;
  expiresAt: string;
  createdByName: string;
}

type State =
  | { kind: 'loading' }
  | { kind: 'load-error' }
  | { kind: 'none' }
  | { kind: 'active'; link: ActiveLink }
  | { kind: 'ready'; url: string };

interface QuoteShareLinkSectionProps {
  quote: Pick<Quote, 'id' | 'status'>;
  /** Sahip ve Satış (Req 1); Finans ve Görüntüleyici bölümü salt okunur görür. */
  canWrite: boolean;
}

export function QuoteShareLinkSection({ quote, canWrite }: QuoteShareLinkSectionProps) {
  const reason = shareUnavailableReason(quote.status);
  return (
    <div className="qt-hist-block">
      <h4 className="sk-kpi-eyebrow qt-hist-title">Müşteri bağlantısı</h4>
      {reason !== undefined ? (
        <p className="qt-doc-note">{reason}</p>
      ) : (
        <ShareLinkBody quoteId={quote.id} canWrite={canWrite} />
      )}
    </div>
  );
}

function ShareLinkBody({ quoteId, canWrite }: { quoteId: string; canWrite: boolean }) {
  const [state, setState] = useState<State>({ kind: 'loading' });
  const [busy, setBusy] = useState<'create' | 'revoke' | undefined>(undefined);
  const [error, setError] = useState<string | undefined>(undefined);
  const [confirming, setConfirming] = useState(false);
  const [copied, setCopied] = useState<'ok' | 'failed' | undefined>(undefined);
  const inputRef = useRef<HTMLInputElement>(null);

  const [attempt, setAttempt] = useState(0);

  // Yükleniyor durumu ilk çizimde ve "Tekrar dene" tıklamasında kurulur (efekt içinde eşzamanlı durum kurulmaz).
  useEffect(() => {
    let current = true;
    api
      .GET('/api/quotes/{id}/share-link', { params: { path: { id: quoteId } } })
      .then(({ data, response }) => {
        if (!current) return;
        if (response.status === 204) setState({ kind: 'none' });
        else if (data !== undefined) setState({ kind: 'active', link: data });
        else setState({ kind: 'load-error' });
      })
      .catch(() => {
        if (current) setState({ kind: 'load-error' });
      });
    return () => {
      current = false;
    };
  }, [quoteId, attempt]);

  async function create() {
    if (busy !== undefined) return;
    setBusy('create');
    setError(undefined);
    setConfirming(false);
    try {
      const { data } = await api.POST('/api/quotes/{id}/share-link', {
        params: { path: { id: quoteId } },
      });
      if (data === undefined) {
        setError(SHARE_CREATE_ERROR);
        return;
      }
      setCopied(undefined);
      setState({
        kind: 'ready',
        url: `${window.location.origin}${SHARED_QUOTE_PATH}#${data.token}`,
      });
    } catch {
      setError(SHARE_CREATE_ERROR);
    } finally {
      setBusy(undefined);
    }
  }

  async function revoke() {
    if (busy !== undefined) return;
    setBusy('revoke');
    setError(undefined);
    try {
      const { response } = await api.DELETE('/api/quotes/{id}/share-link', {
        params: { path: { id: quoteId } },
      });
      if (!response.ok) {
        setError(SHARE_REVOKE_ERROR);
        return;
      }
      setConfirming(false);
      setState({ kind: 'none' });
    } catch {
      setError(SHARE_REVOKE_ERROR);
    } finally {
      setBusy(undefined);
    }
  }

  async function copy(url: string) {
    try {
      await navigator.clipboard.writeText(url);
      setCopied('ok');
    } catch {
      // Pano izni yoksa bağlantı seçili kalır; kullanıcı kendisi kopyalar ve bunu duyar (review 1 L-1).
      inputRef.current?.focus();
      inputRef.current?.select();
      setCopied('failed');
    }
  }

  const alert =
    error === undefined ? null : (
      <div className="qt-doc-error" role="alert">
        <span>{error}</span>
      </div>
    );

  switch (state.kind) {
    case 'loading':
      return (
        <div aria-busy="true" aria-label="Bağlantı durumu yükleniyor">
          <div className="sk-skeleton" />
        </div>
      );
    case 'load-error':
      return (
        <div className="qt-hist-error">
          <span>{SHARE_LOAD_ERROR}</span>
          <button
            className="sk-btn"
            type="button"
            onClick={() => {
              setState({ kind: 'loading' });
              setAttempt((n) => n + 1);
            }}
          >
            Tekrar dene
          </button>
        </div>
      );
    case 'ready':
      return (
        <div className="qt-link-box">
          <div className="qt-link-row">
            <input
              ref={inputRef}
              className="qt-link-input"
              readOnly
              aria-label="Müşteri bağlantısı"
              value={state.url}
              onFocus={(event) => {
                event.currentTarget.select();
              }}
            />
            <button
              className="sk-btn sk-btn-primary"
              type="button"
              onClick={() => void copy(state.url)}
            >
              Bağlantıyı kopyala
            </button>
          </div>
          <span className="qt-link-ok" role="status" aria-live="polite">
            {copied === 'ok' ? 'Kopyalandı' : copied === 'failed' ? SHARE_COPY_FAILED : ''}
          </span>
          <p className="qt-doc-note">{SHARE_ONCE_NOTE}</p>
        </div>
      );
    case 'none':
      return (
        <>
          {canWrite ? (
            <>
              <p className="qt-doc-note">{SHARE_INTRO}</p>
              <div className="cs-actions">
                <button
                  className="sk-btn"
                  type="button"
                  disabled={busy !== undefined}
                  aria-busy={busy === 'create' || undefined}
                  onClick={() => void create()}
                >
                  {busy === 'create' ? 'Oluşturuluyor…' : 'Bağlantı oluştur'}
                </button>
              </div>
            </>
          ) : (
            <p className="qt-doc-note">Etkin müşteri bağlantısı yok.</p>
          )}
          {alert}
        </>
      );
    case 'active':
      return (
        <>
          <dl className="cs-dl">
            <dt>Durum</dt>
            <dd>Etkin · {state.link.revision}</dd>
            <dt>Oluşturma</dt>
            <dd>
              {formatDay(state.link.createdAt)} · {state.link.createdByName}
            </dd>
            <dt>Son geçerlilik</dt>
            <dd>{formatDay(state.link.expiresAt)}</dd>
          </dl>
          {canWrite && !confirming && (
            <div className="cs-actions">
              <button
                className="sk-btn"
                type="button"
                disabled={busy !== undefined}
                onClick={() => void create()}
              >
                {busy === 'create' ? 'Oluşturuluyor…' : 'Yeni bağlantı'}
              </button>
              <button
                className="sk-btn"
                type="button"
                disabled={busy !== undefined}
                onClick={() => {
                  setError(undefined);
                  setConfirming(true);
                }}
              >
                Bağlantıyı geri al
              </button>
            </div>
          )}
          {canWrite && confirming && (
            <div className="qt-link-confirm" role="alertdialog" aria-label="Bağlantıyı geri al">
              <span>{SHARE_REVOKE_CONFIRM}</span>
              <button
                className="sk-btn sk-btn-primary"
                type="button"
                disabled={busy !== undefined}
                onClick={() => void revoke()}
              >
                {busy === 'revoke' ? 'Geri alınıyor…' : 'Geri al'}
              </button>
              <button
                className="sk-btn"
                type="button"
                disabled={busy !== undefined}
                onClick={() => {
                  setConfirming(false);
                }}
              >
                Vazgeç
              </button>
            </div>
          )}
          {alert}
        </>
      );
  }
}
