// Müşteri teklif sayfası — spec 0029 Req 4–6, mockup 0029 #musteri-* (teklif · yükleniyor · geçersiz · güncellendi ·
// kapalı · hata · PDF hatası); spec 0030: teklifin altında müşteri kararı (SharedQuoteDecision). Oturumsuz, uygulama menüsü yok. Bağlantı adresin fragment'ındadır
// (`/musteri-teklif#<token>`: sunucuya gitmez) ve gövdeyle gönderilir (ADR-0010).
import { useEffect, useRef, useState } from 'react';
import { api, type SharedQuote } from '../api/client';
import { formatAmountFull, formatDate } from '../quotes/formatAmount';
import { SharedQuoteDecision } from './SharedQuoteDecision';

export const SHARED_INVALID_TITLE = 'Bu bağlantı geçerli değil';
export const SHARED_INVALID_TEXT = 'Teklifi gönderen kişiden yeni bağlantı isteyin.';
export const SHARED_UPDATED_TITLE = 'Bu teklif güncellendi';
export const SHARED_UPDATED_TEXT = 'Güncel bağlantıyı teklifi gönderen kişiden isteyin.';
export const SHARED_CLOSED_TITLE = 'Bu teklif artık açık değil';
export const SHARED_CLOSED_TEXT = 'Sorunuz varsa teklifi gönderen kişiyle iletişime geçin.';
export const SHARED_ERROR_TITLE = 'Teklif şu an açılamıyor';
export const SHARED_ERROR_TEXT = 'Biraz sonra tekrar deneyin.';
export const SHARED_FOOTER =
  'Bu sayfa teklifin size gönderilen sürümünü gösterir; bağlantıyı başkalarıyla paylaşmayın.';

type State =
  | { kind: 'loading' }
  | { kind: 'invalid' }
  | { kind: 'error' }
  | { kind: 'loaded'; quote: SharedQuote; alreadyDecided?: boolean; submitted?: boolean };

// Bağlantı base64url'dir; bozuk bir yüzde kodlaması sayfayı düşürmesin (davet sayfasıyla aynı, review 0024 L-3).
function readToken(): string {
  const raw = window.location.hash.replace(/^#/, '');
  try {
    return decodeURIComponent(raw);
  } catch {
    return '';
  }
}

export function SharedQuotePage() {
  const [token, setToken] = useState(readToken);
  const tokenRef = useRef(token);
  const [state, setState] = useState<State>(() =>
    token === '' ? { kind: 'invalid' } : { kind: 'loading' },
  );
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    document.title = 'Teklif';
  }, []);

  // Aynı sekmede yalnız `#` değişirse (yenilenmiş bağlantı yapıştırıldı) tarayıcı sayfayı yeniden yüklemez:
  // bağlantı ve durum sıfırlanır (review 1 L-2).
  useEffect(() => {
    function onHashChange() {
      const next = readToken();
      // Aynı bağlantı için gelen olay (ör. tekrarlanan hashchange) hiçbir şeyi sıfırlamaz.
      if (next === tokenRef.current) return;
      tokenRef.current = next;
      setToken(next);
      setState(next === '' ? { kind: 'invalid' } : { kind: 'loading' });
    }
    window.addEventListener('hashchange', onHashChange);
    return () => {
      window.removeEventListener('hashchange', onHashChange);
    };
  }, []);

  useEffect(() => {
    if (token === '') return;
    // Önceki bağlantının geç gelen yanıtı yeni bağlantının durumunu ezmesin.
    let current = true;
    api
      .POST('/api/shared-quotes/view', { body: { token } })
      .then(({ data, response }) => {
        if (!current) return;
        if (data !== undefined) setState({ kind: 'loaded', quote: data });
        else setState({ kind: response.status === 404 ? 'invalid' : 'error' });
      })
      .catch(() => {
        if (current) setState({ kind: 'error' });
      });
    return () => {
      current = false;
    };
  }, [token, attempt]);

  const organization = state.kind === 'loaded' ? state.quote.organizationName : undefined;
  return (
    <main className="mt">
      <div className="mt-wrap">
        {organization !== undefined && <div className="mt-org">{organization}</div>}
        {state.kind === 'loading' && (
          <article className="mt-card" aria-busy="true" aria-label="Teklif yükleniyor">
            <div className="sk-skeleton" style={{ width: '50%', height: 24 }} />
            <div className="sk-skeleton" />
            <div className="sk-skeleton" />
            <div className="sk-skeleton" style={{ height: 48 }} />
          </article>
        )}
        {state.kind === 'invalid' && (
          <Message role="alert" title={SHARED_INVALID_TITLE} text={SHARED_INVALID_TEXT} />
        )}
        {state.kind === 'error' && (
          <Message role="alert" title={SHARED_ERROR_TITLE} text={SHARED_ERROR_TEXT}>
            <div className="mt-actions mt-actions-center">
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
          </Message>
        )}
        {state.kind === 'loaded' && state.quote.state === 'updated' && (
          <Message role="status" title={SHARED_UPDATED_TITLE} text={SHARED_UPDATED_TEXT} />
        )}
        {state.kind === 'loaded' && state.quote.state === 'closed' && (
          <Message role="status" title={SHARED_CLOSED_TITLE} text={SHARED_CLOSED_TEXT} />
        )}
        {state.kind === 'loaded' && state.quote.state === 'open' && (
          <Offer
            quote={state.quote}
            token={token}
            alreadyDecided={state.alreadyDecided === true}
            submitted={state.submitted === true}
            onPage={(page, alreadyDecided) => {
              setState({ kind: 'loaded', quote: page, alreadyDecided, submitted: true });
            }}
            onInvalid={() => {
              setState({ kind: 'invalid' });
            }}
          />
        )}
        <div className="mt-foot">{SHARED_FOOTER}</div>
      </div>
    </main>
  );
}

function Message({
  role,
  title,
  text,
  children,
}: {
  role: 'alert' | 'status';
  title: string;
  text: string;
  children?: React.ReactNode;
}) {
  return (
    <article className="mt-card mt-msg" role={role}>
      <h1>{title}</h1>
      <p>{text}</p>
      {children}
    </article>
  );
}

interface OfferProps {
  quote: SharedQuote;
  token: string;
  alreadyDecided: boolean;
  submitted: boolean;
  onPage: (page: SharedQuote, alreadyDecided: boolean) => void;
  onInvalid: () => void;
}

function Offer({ quote, token, alreadyDecided, submitted, onPage, onInvalid }: OfferProps) {
  return (
    <article className="mt-card" aria-labelledby="mt-title">
      <div>
        <h1 id="mt-title">Teklif {quote.number}</h1>
        <div className="mt-no">Sürüm {quote.revision}</div>
      </div>
      <dl className="mt-dl">
        {quote.quoteDate !== undefined && (
          <>
            <dt>Teklif tarihi</dt>
            <dd>{formatDate(quote.quoteDate)}</dd>
          </>
        )}
        {quote.validUntil !== undefined && (
          <>
            <dt>Geçerlilik tarihi</dt>
            <dd>{formatDate(quote.validUntil)}</dd>
          </>
        )}
        <dt>Müşteri</dt>
        <dd>{quote.customerTitle}</dd>
        <dt>Konu</dt>
        <dd>{quote.subject}</dd>
      </dl>
      {quote.amount !== undefined && (
        <div className="mt-amount">
          <span>Tutar</span>
          <span>
            <b>{formatAmountFull(quote.amount)}</b>
            <small>KDV hariç</small>
          </span>
        </div>
      )}
      {quote.note !== undefined && quote.note !== '' && (
        <div className="mt-note">
          <h2>Not</h2>
          <p>{quote.note}</p>
        </div>
      )}
      <SharedPdfButton
        token={token}
        fileName={`${quote.number ?? 'teklif'}-${quote.revision ?? ''}.pdf`}
      />
      <SharedQuoteDecision
        quote={quote}
        token={token}
        alreadyDecided={alreadyDecided}
        submitted={submitted}
        onPage={onPage}
        onInvalid={onInvalid}
      />
    </article>
  );
}

type PdfStatus = 'idle' | 'busy' | 'error';

/** Bağlı sürümün PDF'i (spec 0027 belgesi): spec 0027 düğmesinin durumları, oturumsuz uçla. */
function SharedPdfButton({ token, fileName }: { token: string; fileName: string }) {
  const [status, setStatus] = useState<PdfStatus>('idle');
  const pending = useRef(false);
  const buttonRef = useRef<HTMLButtonElement>(null);
  const busy = status === 'busy';

  async function download() {
    if (pending.current) return;
    pending.current = true;
    setStatus('busy');
    try {
      const { data, response } = await api.POST('/api/shared-quotes/pdf', {
        body: { token },
        parseAs: 'blob',
      });
      if (data === undefined || !response.ok) {
        setStatus('error');
        return;
      }
      if (typeof URL.createObjectURL === 'function') {
        const url = URL.createObjectURL(data);
        const link = document.createElement('a');
        link.href = url;
        link.download = fileName;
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
      <div className="mt-actions">
        <button
          ref={buttonRef}
          className="sk-btn"
          type="button"
          aria-disabled={busy || undefined}
          onClick={() => void download()}
        >
          <svg
            viewBox="0 0 24 24"
            width="16"
            height="16"
            fill="none"
            stroke="currentColor"
            strokeWidth="2"
            strokeLinecap="round"
            strokeLinejoin="round"
            aria-hidden="true"
          >
            <path d="M12 4v11M7 10l5 5 5-5M5 20h14" />
          </svg>{' '}
          {busy ? 'PDF hazırlanıyor…' : 'PDF indir'}
        </button>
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
