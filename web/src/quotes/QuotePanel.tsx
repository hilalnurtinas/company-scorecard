// Teklif paneli — spec 0006 Req 1–4, 9–10; UX "Teklif paneli" durumları (mockup #teklif-*).
// Spec 0008: GÖNDERİLDİ'de "Revize et", REVİZYONDA paneli (yalnız sürüm alanları düzenlenir),
// Sürümler listesi ve eski sürüm görünümü (TASLAK dışındaki her teklifte).
// Doğrulamanın son sözü sunucuda: alan mesajları 400 yanıtının `errors` haritasından gelir.
// Tutar tr-TR dizesi olarak olduğu gibi gönderilir; ayrıştırma ve yuvarlama sunucuda (plan R3).
import {
  useEffect,
  useId,
  useLayoutEffect,
  useRef,
  useState,
  type ReactNode,
  type Ref,
  type SubmitEvent,
} from 'react';
import {
  api,
  type Assignee,
  type CreateQuoteRequest,
  type ProblemDetails,
  type Quote,
  type QuoteRevision,
  type Role,
  type UpdateQuoteRequest,
} from '../api/client';
import { CUSTOMERS_PATH, navigate } from '../router';
import { ROLE_LABELS } from '../shell/AppShell';
import { CustomerPicker, type PickedCustomer } from './CustomerPicker';
import { formatAmountFull, formatDate, toAmountInput, todayInOrganization } from './formatAmount';
import { canWinQuotes, canWriteQuotes } from './permissions';
import { JobSection } from './JobSection';
import {
  JOB_CANCELLED_MESSAGE,
  JOB_COMPLETED_MESSAGE,
  JOB_ENDED_MESSAGE,
} from './JobTransitionDialogs';
import { QuoteHistory } from './QuoteHistory';
import { UNSAVED_CHANGES_HINT } from './messages';
import { currentPdfRevision, QuotePdfButton } from './QuotePdfButton';
import { QuoteDecisionSection } from './QuoteDecisionSection';
import { QuoteShareLinkSection } from './QuoteShareLinkSection';
import { lossReasonLabel, QuoteTransitions, TRANSITION_CONFLICT_MESSAGE } from './QuoteTransitions';
import { QuoteVersions, useVersionView, VersionView } from './QuoteVersions';
import { QuoteStatusBadge } from './QuoteStatusBadge';
import { useAssignees, useCustomerCount, useQuote, useQuoteRevisions } from './useQuotes';
import { WinAction } from './WinWizard';

/** Ortak ileti (messages.ts); mevcut içe aktaranlar için buradan da verilir. */
export { UNSAVED_CHANGES_HINT };

export const SAVE_ERROR_MESSAGE =
  'Teklif kaydedilemedi. Bağlantınızı kontrol edip tekrar deneyin. Girdiğiniz bilgiler korunuyor.';
export const CONFLICT_MESSAGE =
  'Bu teklif siz düzenlerken başka biri tarafından değiştirildi; kaydınız uygulanmadı. Girdiğiniz değerler aşağıda duruyor — gerekirse kopyalayın ve teklifi yeniden açın.';
/** 404 (müşteri ya da sorumlu bu kurumda yok): hangisinin, neden olmadığı söylenmez (Req 10). */
export const NOT_FOUND_MESSAGE =
  'Seçilen müşteri ya da sorumlu bulunamadı. Listeyi yenileyip tekrar seçin.';
/** Seçilmemiş müşteri: sunucu "Müşteri seçin." alan hatasıyla reddeder. */
const NO_CUSTOMER_ID = '00000000-0000-0000-0000-000000000000';
const QUOTE_DATE_REQUIRED_MESSAGE = 'Teklif tarihi zorunludur.';
const CUSTOMER_HINT = 'Yazdıkça arar; en çok 50 sonuç.';
const AMOUNT_HINT = 'Örnek: 1.250.000,50';
export const REVISION_SAVE_ERROR_MESSAGE =
  'Revizyon kaydedilemedi. Bağlantınızı kontrol edip tekrar deneyin. Girdiğiniz bilgiler korunuyor.';

type Field = 'customer' | 'subject' | 'amount' | 'quoteDate' | 'validUntil' | 'assignee' | 'note';
type FieldErrors = Partial<Record<Field, string[]>>;

/** Hata yanıtından sonra odak sırası (formdaki sıra). */
const FIELD_ORDER: readonly Field[] = [
  'customer',
  'subject',
  'amount',
  'quoteDate',
  'validUntil',
  'assignee',
  'note',
];

/** Sunucunun alan anahtarı → form alanı. */
const SERVER_FIELDS: Record<string, Field> = {
  customerId: 'customer',
  subject: 'subject',
  amount: 'amount',
  quoteDate: 'quoteDate',
  validUntil: 'validUntil',
  assigneeId: 'assignee',
  note: 'note',
};

interface Values {
  customer: PickedCustomer | undefined;
  subject: string;
  /** tr-TR biçiminde, kullanıcının yazdığı gibi ("1.250.000,50"). */
  amount: string;
  quoteDate: string;
  validUntil: string;
  /** '' = varsayılan (oluşturan kullanıcı; sunucu belirler). */
  assigneeId: string;
  note: string;
}

function toValues(quote: Quote): Values {
  return {
    customer: { id: quote.customerId, title: quote.customerTitle },
    subject: quote.subject,
    amount: toAmountInput(quote.amount),
    quoteDate: quote.quoteDate,
    validUntil: quote.validUntil ?? '',
    assigneeId: quote.assigneeId,
    note: quote.note ?? '',
  };
}

/** Sunucunun alan anahtarı ("Subject", "$.amount", "customerId") → form alanı. */
function fieldOf(key: string): Field | undefined {
  const base = key.replace(/^\$\./, '').replace(/\[\d+\]$/, '');
  return SERVER_FIELDS[base.charAt(0).toLowerCase() + base.slice(1)];
}

function readErrors(errors: Record<string, string[]>): { fields: FieldErrors; other: string[] } {
  const fields: FieldErrors = {};
  const other: string[] = [];
  for (const [key, messages] of Object.entries(errors)) {
    const field = fieldOf(key);
    if (field === undefined) {
      other.push(...messages);
      continue;
    }
    fields[field] = [...new Set([...(fields[field] ?? []), ...messages])];
  }
  return { fields, other };
}

type Alert =
  | { kind: 'none' }
  | { kind: 'save-error' }
  | { kind: 'conflict' }
  | { kind: 'state-conflict' }
  | { kind: 'not-found' }
  | { kind: 'other'; messages: string[] };

type SaveOutcome =
  | { kind: 'saved'; quote: Quote }
  | { kind: 'invalid'; fields: FieldErrors; other: string[] }
  | { kind: 'conflict' }
  | { kind: 'state-conflict' }
  | { kind: 'not-found' }
  | { kind: 'save-error' };

/**
 * Yeni teklifin gövdesi. Teklif tarihi her zaman ekrandaki değerdir (boşsa istek gönderilmez).
 * Sorumlu seçilmemişse gönderilmez: varsayılan oluşturan kullanıcıdır.
 */
function toCreateRequest(
  values: Values,
  customerId: string,
  assigneeId: string,
): CreateQuoteRequest {
  const body: CreateQuoteRequest = {
    customerId,
    subject: values.subject,
    amount: values.amount,
    quoteDate: values.quoteDate,
  };
  if (values.validUntil !== '') body.validUntil = values.validUntil;
  if (assigneeId !== '') body.assigneeId = assigneeId;
  if (values.note.trim() !== '') body.note = values.note;
  return body;
}

function toUpdateRequest(values: Values, customerId: string, quote: Quote): UpdateQuoteRequest {
  const body: UpdateQuoteRequest = {
    customerId,
    subject: values.subject,
    amount: values.amount,
    quoteDate: values.quoteDate,
    assigneeId: values.assigneeId,
    version: quote.version,
  };
  if (values.validUntil !== '') body.validUntil = values.validUntil;
  if (values.note.trim() !== '') body.note = values.note;
  return body;
}

async function send(
  request: Promise<{ data?: Quote; error?: ProblemDetails; response: Response }>,
): Promise<SaveOutcome> {
  try {
    const { data, error, response } = await request;
    if (data !== undefined) return { kind: 'saved', quote: data };
    if (response.status === 400 && error?.errors !== undefined) {
      return { kind: 'invalid', ...readErrors(error.errors) };
    }
    if (response.status === 404) return { kind: 'not-found' };
    if (response.status === 409 && error?.code === 'quote.concurrency_conflict') {
      return { kind: 'conflict' };
    }
    // Teklif bu arada gönderildi ya da kapandı: TASLAK değil, düzenlenemez (spec 0007 Req 1).
    if (response.status === 409 && error?.code === 'quote.not_editable') {
      return { kind: 'state-conflict' };
    }
    return { kind: 'save-error' };
  } catch {
    // Ağ hatası, okunamayan yanıt.
    return { kind: 'save-error' };
  }
}

/** Esc paneli kapatır (`enabled` false iken — kaydedilmemiş değişiklik, kayıt sürüyor — kapatmaz). */
function useEscapeToClose(enabled: boolean, onClose: () => void) {
  useEffect(() => {
    if (!enabled) return;
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') onClose();
    };
    document.addEventListener('keydown', onKeyDown);
    return () => {
      document.removeEventListener('keydown', onKeyDown);
    };
  }, [enabled, onClose]);
}

/** Panel açılınca odak panel başlığına gelir (klavye kullanıcısı tablonun sonuna kadar gezmez). */
function useFocusOnMount<T extends HTMLElement>() {
  const ref = useRef<T>(null);
  // Commit içinde (layout effect): panel ekrana geldiği anda odak başlıkta; pasif efekt async
  // çizimden sonra ayrı bir görevde çalışır ve arada odak <body>'de kalır (Known traps).
  useLayoutEffect(() => {
    ref.current?.focus();
  }, []);
  return ref;
}

export type QuotePanelTarget = { kind: 'new' } | { kind: 'quote'; id: string };

interface QuotePanelProps {
  route: QuotePanelTarget;
  /** Kullanıcının rolü ve adı; kurum bilgisi yüklenirken yok. */
  role: Role | undefined;
  userName: string | undefined;
  /** Panelin açıldığı liste (süzgeç dahil): teklif bulunamazsa buraya dönülür. */
  listPath: string;
  onClose: () => void;
  /** Teklif kaydedildi (oluşturma ya da düzenleme). */
  onSaved: (quote: Quote, created: boolean) => void;
  /** Teklifin durumu değişti (gönderildi, kaybedildi, vazgeçildi): liste ve özet yenilenir. */
  onTransitioned?: (quote: Quote) => void;
}

export function QuotePanel({
  route,
  role,
  userName,
  listPath,
  onClose,
  onSaved,
  onTransitioned,
}: QuotePanelProps) {
  const label = route.kind === 'new' ? 'Yeni teklif' : 'Teklif';
  if (role === undefined) return <PanelLoading label={label} onClose={onClose} />;
  if (route.kind === 'new') {
    return canWriteQuotes(role) ? (
      <NewQuote userName={userName} onClose={onClose} onSaved={onSaved} />
    ) : (
      <NoPermission role={role} onClose={onClose} />
    );
  }
  return (
    <ExistingQuote
      id={route.id}
      role={role}
      listPath={listPath}
      onClose={onClose}
      onSaved={onSaved}
      onTransitioned={onTransitioned}
    />
  );
}

function NewQuote({
  userName,
  onClose,
  onSaved,
}: {
  userName: string | undefined;
  onClose: () => void;
  onSaved: (quote: Quote, created: boolean) => void;
}) {
  const customers = useCustomerCount();
  if (customers.status === 'loading') return <PanelLoading label="Yeni teklif" onClose={onClose} />;
  if (customers.status === 'ready' && customers.total === 0) {
    return <NoCustomers onClose={onClose} />;
  }
  // Sayım alınamadıysa form yine açılır: müşteri seçimi kendi aramasını yapar.
  return (
    <QuoteForm
      quote={undefined}
      userName={userName}
      onClose={onClose}
      onReload={onClose}
      onSaved={onSaved}
    />
  );
}

function ExistingQuote({
  id,
  role,
  listPath,
  onClose,
  onSaved,
  onTransitioned,
}: {
  id: string;
  role: Role;
  listPath: string;
  onClose: () => void;
  onSaved: (quote: Quote, created: boolean) => void;
  onTransitioned: ((quote: Quote) => void) | undefined;
}) {
  const { state, reload, replace } = useQuote(id);

  useEffect(() => {
    // Teklif yok ya da başka kurumun: varlığı söylenmez, liste açık kalır (Req 10).
    if (state.status === 'not-found') navigate(listPath, { replace: true });
  }, [state.status, listPath]);

  if (state.status === 'loading' || state.status === 'not-found') {
    return <PanelLoading label="Teklif" onClose={onClose} />;
  }
  if (state.status === 'error') return <PanelLoadError onClose={onClose} onRetry={reload} />;
  const { quote } = state;
  const handleTransitioned = (updated: Quote) => {
    // Panel güncel teklifi gösterir; liste ve özet kartlar sayfada yenilenir (Req 10).
    replace(updated);
    onTransitioned?.(updated);
  };
  if (!canWriteQuotes(role)) {
    // Finans ve Görüntüleyici: geçiş düğmesi yok (Req 12); TASLAK 0006 düzeninde.
    return quote.status === 'draft' ? (
      <ReadOnlyQuote quote={quote} onClose={onClose} />
    ) : (
      <QuoteDetails key={quote.status} quote={quote} role={role} readOnlyRole onClose={onClose} />
    );
  }
  if (quote.status === 'revised') {
    return (
      <RevisionPanel
        key={quote.status}
        quote={quote}
        canWin={canWinQuotes(role)}
        onClose={onClose}
        onReload={reload}
        onSaved={(saved) => {
          replace(saved);
          onSaved(saved, false);
        }}
        onTransitioned={handleTransitioned}
      />
    );
  }
  if (quote.status !== 'draft') {
    return (
      <QuoteDetails
        key={quote.status}
        quote={quote}
        role={role}
        readOnlyRole={false}
        canWin={canWinQuotes(role)}
        onClose={onClose}
        onTransitioned={handleTransitioned}
        onReload={reload}
      />
    );
  }
  return (
    <QuoteForm
      key={`${quote.id}:${String(quote.version)}`}
      quote={quote}
      userName={undefined}
      onClose={onClose}
      onReload={reload}
      onSaved={(saved) => {
        replace(saved);
        onSaved(saved, false);
      }}
      onTransitioned={handleTransitioned}
    />
  );
}

function QuoteMeta({ quote }: { quote: Quote | undefined }) {
  if (quote === undefined) return <div className="qt-meta">Numara kaydedince verilir · TASLAK</div>;
  return (
    <div className="qt-meta">
      {quote.number} · {quote.currentRevision} · <QuoteStatusBadge quote={quote} />
    </div>
  );
}

function PanelHead({
  title,
  meta,
  onClose,
  disabled = false,
  headingRef,
}: {
  title: string;
  meta?: ReactNode;
  onClose: () => void;
  disabled?: boolean;
  headingRef?: Ref<HTMLHeadingElement> | undefined;
}) {
  const heading = (
    <h3 ref={headingRef} tabIndex={-1}>
      {title}
    </h3>
  );
  return (
    <div className="cs-panel-head">
      {meta === undefined ? (
        heading
      ) : (
        <div className="qt-head-text">
          {heading}
          {meta}
        </div>
      )}
      <button
        className="cs-x"
        type="button"
        aria-label="Paneli kapat"
        disabled={disabled}
        onClick={onClose}
      >
        ×
      </button>
    </div>
  );
}

/** Teklif yükleniyor: başlık iskeleti + altı "etiket + alan" iskelet çifti (mockup #teklif-yukleniyor). */
function PanelLoading({ label, onClose }: { label: string; onClose: () => void }) {
  useEscapeToClose(true, onClose);
  return (
    <section className="cs-panel" aria-label={label} aria-busy="true">
      <div className="cs-panel-head">
        <div className="sk-skeleton" style={{ width: '60%', height: 18, margin: 0 }} />
        <button className="cs-x" type="button" aria-label="Paneli kapat" onClick={onClose}>
          ×
        </button>
      </div>
      {Array.from({ length: 6 }, (_, index) => (
        <div key={index}>
          <div className="sk-skeleton" style={{ width: '30%' }} />
          <div className="sk-skeleton" style={{ height: 28 }} />
        </div>
      ))}
    </section>
  );
}

function PanelLoadError({ onClose, onRetry }: { onClose: () => void; onRetry: () => void }) {
  useEscapeToClose(true, onClose);
  return (
    <section className="cs-panel" aria-label="Teklif">
      <PanelHead title="Teklif" onClose={onClose} />
      <div className="sk-state sk-state-error" role="alert">
        <h3>Teklif yüklenemedi</h3>
        <p>Sunucuya ulaşılamadı. Verileriniz güvende.</p>
        <button className="sk-btn" type="button" onClick={onRetry}>
          Yeniden dene
        </button>
      </div>
    </section>
  );
}

function NoPermission({ role, onClose }: { role: Role; onClose: () => void }) {
  useEscapeToClose(true, onClose);
  return (
    <section className="cs-panel" aria-label="Yeni teklif">
      <div className="sk-state">
        <h3>Teklif oluşturamazsınız</h3>
        <p>
          Rolünüz ({ROLE_LABELS[role]}) teklif oluşturmaya ya da değiştirmeye izin vermiyor. Sahip
          ya da Satış rolündeki bir kullanıcıdan isteyin.
        </p>
      </div>
    </section>
  );
}

function NoCustomers({ onClose }: { onClose: () => void }) {
  useEscapeToClose(true, onClose);
  return (
    <section className="cs-panel" aria-label="Yeni teklif">
      <PanelHead title="Yeni teklif" onClose={onClose} />
      <div className="sk-state">
        <h3>Teklif için önce müşteri kartı açın</h3>
        <p>Teklif bir müşteri kartına bağlanır. Kurumunuzda henüz müşteri kartı yok.</p>
        <a
          className="qt-link"
          href={CUSTOMERS_PATH}
          onClick={(event) => {
            event.preventDefault();
            navigate(CUSTOMERS_PATH);
          }}
        >
          Müşteriler sekmesine git
        </a>
      </div>
    </section>
  );
}

function ReadOnlyQuote({ quote, onClose }: { quote: Quote; onClose: () => void }) {
  useEscapeToClose(true, onClose);
  const headingRef = useFocusOnMount<HTMLHeadingElement>();
  const missing = <span className="cs-muted">—</span>;
  return (
    <section className="cs-panel" aria-label="Teklif">
      <PanelHead
        title={quote.subject}
        meta={<QuoteMeta quote={quote} />}
        onClose={onClose}
        headingRef={headingRef}
      />
      <dl className="cs-dl">
        <dt>Müşteri</dt>
        <dd>{quote.customerTitle}</dd>
        <dt>Tutar</dt>
        <dd>
          <span className="sk-amount">{formatAmountFull(quote.amount)}</span>
        </dd>
        <dt>Teklif tarihi</dt>
        <dd>{formatDate(quote.quoteDate)}</dd>
        <dt>Geçerlilik</dt>
        <dd>{quote.validUntil !== undefined ? formatDate(quote.validUntil) : missing}</dd>
        <dt>Sorumlu</dt>
        <dd>{quote.assigneeName}</dd>
        <dt>Not</dt>
        <dd>{quote.note !== undefined && quote.note !== '' ? quote.note : missing}</dd>
      </dl>
      <QuotePdfButton quote={quote} {...currentPdfRevision(quote)} />
      <p className="cs-note">Bu teklifi yalnız görüntüleyebilirsiniz.</p>
      <QuoteShareLinkSection quote={quote} canWrite={false} />
      <QuoteDecisionSection quote={quote} canAct={false} />
      <QuoteHistory quoteId={quote.id} version={quote.version} />
    </section>
  );
}

/** Geçerli tutar ve geçerli sürüm: "₺100.000,00 (R1)" (spec 0008 Req 7). */
function CurrentAmount({ quote }: { quote: Quote }) {
  return (
    <>
      <span className="sk-amount">{formatAmountFull(quote.amount)}</span> ({quote.currentRevision})
    </>
  );
}

/**
 * Revizyon zinciri var mı (R0'dan başka sürüm)? Zincirde gönderim tarihleri sürümlerden okunur
 * (mockup 0008 #teklif-gonderildi-revize, #teklif-kapali-gonderilmedi); tek sürümlü teklif 0007
 * düzeninde kalır.
 */
function revisionChain(quote: Quote, revisions: QuoteRevision[] | undefined) {
  const chain =
    quote.currentRevision !== 'R0' ||
    quote.status === 'revised' ||
    (revisions !== undefined && revisions.length > 1);
  const current = revisions?.find((revision) => revision.revision === quote.currentRevision);
  const first = revisions?.[0];
  return { chain, current, first };
}

/**
 * GÖNDERİLDİ, REVİZYONDA (salt okunur rol), kapalı (KAYBEDİLDİ, VAZGEÇİLDİ) ve kazanılmış teklif: salt okunur
 * ayrıntılar (mockup #teklif-gonderildi, #teklif-kapali, #teklif-salt-okunur-rol; 0008
 * #teklif-gonderildi-revize, #teklif-kapali-gonderilmedi). Sahip ve Satış GÖNDERİLDİ teklifte
 * "Kazanıldı", "Revize et", "Kaybedildi" ve "Vazgeçildi" düğmelerini görür; kapalı teklifte düğme
 * yok. Kazanılmış teklif (spec 0011 Req 13, mockup 0011 #teklif-kazanildi): geçerli tutar, son
 * gönderim, kazanma tarihi ve salt okunur İş bölümü; geçiş düğmesi yok, tüm roller aynı görür.
 */
function QuoteDetails({
  quote,
  role,
  readOnlyRole,
  canWin = false,
  onClose,
  onTransitioned,
  onReload,
}: {
  quote: Quote;
  /** İş bölümünün geçiş düğmeleri için (Sahip, Finans; spec 0031 Req 2). */
  role: Role;
  readOnlyRole: boolean;
  /** "Kazanıldı" düğmesi (Sahip, Satış; spec 0011 Req 15). */
  canWin?: boolean;
  onClose: () => void;
  onTransitioned?: (quote: Quote) => void;
  onReload?: () => void;
}) {
  const [dialogOpen, setDialogOpen] = useState(false);
  /** İş geçişinin durum mesajı (spec 0031 UX "Başarı"). */
  const [jobMessage, setJobMessage] = useState<string | null>(null);
  /** İş geçişinden sonra Geçmiş yeniden yüklenir (teklifin sürümü değişmez). */
  const [historyKey, setHistoryKey] = useState(0);
  useEscapeToClose(!dialogOpen, onClose);
  const headingRef = useFocusOnMount<HTMLHeadingElement>();
  const revisions = useQuoteRevisions(quote.id, quote.version);
  const versions = useVersionView();
  const missing = <span className="cs-muted">—</span>;
  const closed = quote.status === 'lost' || quote.status === 'abandoned';
  const { chain, current, first } = revisionChain(
    quote,
    revisions.state.status === 'ready' ? revisions.state.revisions : undefined,
  );
  const currentSent = current?.sentDate !== undefined ? formatDate(current.sentDate) : missing;
  return (
    <>
      {versions.viewing !== null && (
        <VersionView
          quote={quote}
          revision={versions.viewing}
          onBack={versions.back}
          onClose={onClose}
        />
      )}
      <section className="cs-panel" aria-label="Teklif" hidden={versions.viewing !== null}>
        {quote.status === 'won' && (
          // Canlı bölge kazanılmış teklifte her zaman DOM'da: geçişten sonra mesaj duyurulur
          // (mockup 0031 #is-tamamlandi, #is-iptal).
          <div
            className={jobMessage !== null ? 'cs-alert rv-ok' : 'cs-sr'}
            role="status"
            aria-live="polite"
          >
            {jobMessage ?? ''}
          </div>
        )}
        <PanelHead
          title={quote.subject}
          meta={<QuoteMeta quote={quote} />}
          onClose={onClose}
          headingRef={headingRef}
        />
        {quote.status === 'won' ? (
          <dl className="cs-dl">
            <dt>Müşteri</dt>
            <dd>{quote.customerTitle}</dd>
            <dt>Geçerli tutar</dt>
            <dd>
              <CurrentAmount quote={quote} />
            </dd>
            <dt>Son gönderim</dt>
            <dd>{quote.sentDate !== undefined ? formatDate(quote.sentDate) : missing}</dd>
            {/* Kazanma tarihi kapanış tarihinde saklanır (plan 0011 R3). */}
            <dt>Kazanma tarihi</dt>
            <dd>{quote.closedDate !== undefined ? formatDate(quote.closedDate) : missing}</dd>
            <dt>Sorumlu</dt>
            <dd>{quote.assigneeName}</dd>
          </dl>
        ) : quote.status === 'revised' ? (
          <dl className="cs-dl">
            <dt>Müşteri</dt>
            <dd>{quote.customerTitle}</dd>
            <dt>Teklif tarihi</dt>
            <dd>{formatDate(quote.quoteDate)}</dd>
            <dt>Sorumlu</dt>
            <dd>{quote.assigneeName}</dd>
            <dt>Geçerli tutar</dt>
            <dd>
              <CurrentAmount quote={quote} />
            </dd>
          </dl>
        ) : (
          <dl className="cs-dl">
            <dt>Müşteri</dt>
            <dd>{quote.customerTitle}</dd>
            {closed && chain ? (
              <>
                <dt>Geçerli tutar</dt>
                <dd>
                  <CurrentAmount quote={quote} />
                </dd>
              </>
            ) : (
              <>
                <dt>Tutar</dt>
                <dd>
                  <span className="sk-amount">{formatAmountFull(quote.amount)}</span>
                </dd>
              </>
            )}
            {!closed && (
              <>
                <dt>Teklif tarihi</dt>
                <dd>{formatDate(quote.quoteDate)}</dd>
              </>
            )}
            {quote.sentDate !== undefined && !chain && (
              <>
                <dt>Gönderim tarihi</dt>
                <dd>{formatDate(quote.sentDate)}</dd>
              </>
            )}
            {quote.sentDate !== undefined && chain && !closed && (
              <>
                <dt>Gönderim tarihi</dt>
                <dd>
                  {currentSent} ({quote.currentRevision})
                </dd>
              </>
            )}
            {quote.sentDate !== undefined && chain && closed && (
              <>
                <dt>Son gönderim</dt>
                <dd>{currentSent}</dd>
              </>
            )}
            {!closed && (
              <>
                <dt>Yaş</dt>
                <dd>
                  {quote.ageDays !== undefined ? `${quote.ageDays} gün` : missing}
                  {chain && first?.sentDate !== undefined && (
                    <> (ilk gönderim {formatDate(first.sentDate)})</>
                  )}
                </dd>
              </>
            )}
            {closed && (
              <>
                <dt>Kapanış tarihi</dt>
                <dd>{quote.closedDate !== undefined ? formatDate(quote.closedDate) : missing}</dd>
              </>
            )}
            {quote.lossReason !== undefined && (
              <>
                <dt>Kayıp nedeni</dt>
                <dd>{lossReasonLabel(quote.lossReason)}</dd>
              </>
            )}
            {closed && quote.closingNote !== undefined && quote.closingNote !== '' && (
              <>
                <dt>Açıklama</dt>
                <dd>{quote.closingNote}</dd>
              </>
            )}
            <dt>Sorumlu</dt>
            <dd>{quote.assigneeName}</dd>
          </dl>
        )}
        <QuotePdfButton quote={quote} {...currentPdfRevision(quote)} />
        {readOnlyRole && <p className="cs-note">Bu teklifi yalnız görüntüleyebilirsiniz.</p>}
        {!readOnlyRole &&
          quote.status === 'sent' &&
          onTransitioned !== undefined &&
          onReload !== undefined && (
            <div className="cs-actions">
              {canWin && (
                <WinAction
                  quote={quote}
                  primary
                  onOpenChange={setDialogOpen}
                  onWon={onTransitioned}
                  onReload={onReload}
                />
              )}
              <QuoteTransitions
                quote={quote}
                onOpenChange={setDialogOpen}
                onTransitioned={onTransitioned}
                onReload={onReload}
              />
            </div>
          )}
        {quote.status === 'won' && (
          <JobSection
            quoteId={quote.id}
            version={quote.version}
            customerTitle={quote.customerTitle}
            role={role}
            onDialogChange={setDialogOpen}
            onTransitioned={(_, transition) => {
              setJobMessage(
                transition === 'completed'
                  ? JOB_COMPLETED_MESSAGE
                  : transition === 'ended'
                    ? JOB_ENDED_MESSAGE
                    : JOB_CANCELLED_MESSAGE,
              );
              setHistoryKey((key) => key + 1);
              // Başarıda odak panel başlığına (spec 0031 Accessibility).
              headingRef.current?.focus();
            }}
            onReloaded={() => {
              // Çakışmadan sonra yeniden yüklemede de odak panel başlığına (review round 1 F-2).
              headingRef.current?.focus();
            }}
          />
        )}
        <QuoteShareLinkSection quote={quote} canWrite={!readOnlyRole} />
        <QuoteDecisionSection quote={quote} canAct={!readOnlyRole} />
        <QuoteVersions
          quote={quote}
          state={revisions.state}
          onRetry={revisions.retry}
          onOpen={versions.open}
        />
        <QuoteHistory quoteId={quote.id} version={quote.version} reloadKey={historyKey} />
      </section>
    </>
  );
}

type RevisionField = 'subject' | 'amount' | 'validUntil' | 'note';
type RevisionErrors = Partial<Record<RevisionField, string[]>>;
const REVISION_FIELDS: readonly RevisionField[] = ['subject', 'amount', 'validUntil', 'note'];

interface RevisionValues {
  subject: string;
  /** tr-TR biçiminde, kullanıcının yazdığı gibi ("120.000"). */
  amount: string;
  validUntil: string;
  note: string;
}

type RevisionAlert =
  | { kind: 'none' }
  | { kind: 'save-error' }
  | { kind: 'conflict' }
  | { kind: 'other'; messages: string[] };

/** Taslak sürümün değerleri; sürüm listesinde taslak yoksa teklifin değerleri (savunma). */
function toRevisionValues(quote: Quote, revisions: QuoteRevision[]): RevisionValues {
  const draft = revisions.find((revision) => revision.state === 'draft');
  return {
    subject: draft?.subject ?? quote.subject,
    amount: toAmountInput(draft?.amount ?? quote.draftRevision?.amount ?? quote.amount),
    validUntil: draft?.validUntil ?? '',
    note: draft?.note ?? '',
  };
}

/**
 * REVİZYONDA teklif (Sahip, Satış): taslak sürümün verileri yüklenir, sonra düzenleme formu açılır.
 * Sürümler kayıt ve geçişten sonra yeniden yüklenir; form yenilemede yerinde kalır.
 */
function RevisionPanel({
  quote,
  canWin,
  onClose,
  onReload,
  onSaved,
  onTransitioned,
}: {
  quote: Quote;
  canWin: boolean;
  onClose: () => void;
  onReload: () => void;
  onSaved: (quote: Quote) => void;
  onTransitioned: (quote: Quote) => void;
}) {
  const revisions = useQuoteRevisions(quote.id, quote.version);
  if (revisions.state.status === 'loading')
    return <PanelLoading label="Teklif" onClose={onClose} />;
  if (revisions.state.status === 'error') {
    return <PanelLoadError onClose={onClose} onRetry={revisions.retry} />;
  }
  return (
    <RevisionForm
      quote={quote}
      canWin={canWin}
      revisions={revisions.state.revisions}
      onClose={onClose}
      onReload={onReload}
      onSaved={onSaved}
      onTransitioned={onTransitioned}
    />
  );
}

/**
 * REVİZYONDA paneli (mockup 0008 #teklif-revizyonda, #teklif-revizyon-*): teklif alanları (müşteri,
 * teklif tarihi, sorumlu) salt okunur; konu, tutar, geçerlilik ve not taslak sürümde düzenlenir
 * (spec 0008 Req 2). Kaydedilmemiş değişiklik varken geçiş düğmeleri pasif (0007 M-1 deseni).
 */
function RevisionForm({
  quote,
  canWin,
  revisions,
  onClose,
  onReload,
  onSaved,
  onTransitioned,
}: {
  quote: Quote;
  canWin: boolean;
  revisions: QuoteRevision[];
  onClose: () => void;
  onReload: () => void;
  onSaved: (quote: Quote) => void;
  onTransitioned: (quote: Quote) => void;
}) {
  const [values, setValues] = useState<RevisionValues>(() => toRevisionValues(quote, revisions));
  const [dirty, setDirty] = useState(false);
  const [errors, setErrors] = useState<RevisionErrors>({});
  const [alert, setAlert] = useState<RevisionAlert>({ kind: 'none' });
  const [saving, setSaving] = useState(false);
  const [dialogOpen, setDialogOpen] = useState(false);
  const idPrefix = useId();
  const inputs = useRef<Partial<Record<RevisionField, HTMLElement | null>>>({});
  const pendingFocus = useRef<RevisionField | null>(null);
  const headingRef = useFocusOnMount<HTMLHeadingElement>();
  const versions = useVersionView();

  useEscapeToClose(!dirty && !saving && !dialogOpen, onClose);

  useEffect(() => {
    // Hata yanıtından sonra ilk hatalı alana odak (alanlar yeniden etkinleştikten sonra).
    if (saving || pendingFocus.current === null) return;
    inputs.current[pendingFocus.current]?.focus();
    pendingFocus.current = null;
  }, [saving, errors]);

  function update<K extends keyof RevisionValues>(field: K, value: RevisionValues[K]) {
    setValues((current) => ({ ...current, [field]: value }));
    setDirty(true);
  }

  async function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault();
    if (saving) return;
    setSaving(true);
    setAlert({ kind: 'none' });
    // Teklif düzeyindeki alanlar olduğu gibi geri gider; sunucu değişikliği reddeder (plan R6).
    const body: UpdateQuoteRequest = {
      customerId: quote.customerId,
      subject: values.subject,
      amount: values.amount,
      quoteDate: quote.quoteDate,
      assigneeId: quote.assigneeId,
      version: quote.version,
    };
    if (values.validUntil !== '') body.validUntil = values.validUntil;
    if (values.note.trim() !== '') body.note = values.note;
    const outcome = await send(
      api.PUT('/api/quotes/{id}', { params: { path: { id: quote.id } }, body }),
    );
    if (outcome.kind === 'saved') {
      setErrors({});
      setDirty(false);
      setSaving(false);
      onSaved(outcome.quote);
      return;
    }
    if (outcome.kind === 'invalid') {
      const fields: RevisionErrors = {};
      const other = [...outcome.other];
      for (const [field, messages] of Object.entries(outcome.fields)) {
        if ((REVISION_FIELDS as readonly string[]).includes(field)) {
          fields[field as RevisionField] = messages;
        } else {
          other.push(...messages);
        }
      }
      setErrors(fields);
      setAlert(other.length > 0 ? { kind: 'other', messages: other } : { kind: 'none' });
      pendingFocus.current = REVISION_FIELDS.find((field) => fields[field] !== undefined) ?? null;
    } else {
      setErrors({});
      // Teklif bu arada değişti, gönderildi, kapandı ya da yok: güncel hali yeniden açılarak görülür.
      setAlert(outcome.kind === 'save-error' ? { kind: 'save-error' } : { kind: 'conflict' });
    }
    setSaving(false);
  }

  function describe(field: RevisionField, hint?: string) {
    const id = `${idPrefix}-${field}`;
    const fieldErrors = errors[field];
    const invalid = fieldErrors !== undefined;
    const noteId = `${id}-${invalid ? 'err' : 'hint'}`;
    const note = invalid ? (
      <div className="cs-err" id={noteId}>
        {fieldErrors.join(' ')}
      </div>
    ) : hint !== undefined ? (
      <div className="cs-hint" id={noteId}>
        {hint}
      </div>
    ) : null;
    return {
      id,
      note,
      attrs: {
        id,
        disabled: saving,
        className: invalid ? 'is-invalid' : undefined,
        'aria-invalid': invalid ? true : undefined,
        'aria-describedby': invalid || hint !== undefined ? noteId : undefined,
      },
    };
  }

  const draftLabel =
    quote.draftRevision?.revision ??
    revisions.find((revision) => revision.state === 'draft')?.revision ??
    'Revizyon';
  const subject = describe('subject');
  const amount = describe('amount', AMOUNT_HINT);
  const validUntil = describe('validUntil');
  const note = describe('note');
  const required = <span className="cs-req"> (zorunlu)</span>;
  const unsavedHintId = `${idPrefix}-unsaved`;

  return (
    <>
      {versions.viewing !== null && (
        <VersionView
          quote={quote}
          revision={versions.viewing}
          onBack={versions.back}
          onClose={onClose}
        />
      )}
      <form
        className="cs-panel"
        aria-label="Teklif"
        aria-busy={saving}
        hidden={versions.viewing !== null}
        noValidate
        onSubmit={(event) => void handleSubmit(event)}
      >
        <PanelHead
          title={quote.subject}
          meta={
            <div className="qt-meta">
              {quote.number} · {draftLabel} taslak · <QuoteStatusBadge quote={quote} />
            </div>
          }
          onClose={onClose}
          disabled={saving}
          headingRef={headingRef}
        />
        {alert.kind === 'save-error' && (
          <div className="cs-alert cs-alert-danger" role="alert">
            <span>{REVISION_SAVE_ERROR_MESSAGE}</span>
          </div>
        )}
        {alert.kind === 'conflict' && (
          <div className="cs-alert cs-alert-warning" role="alert">
            <span>{TRANSITION_CONFLICT_MESSAGE}</span>
            <button className="sk-btn" type="button" onClick={onReload}>
              Teklifi yeniden aç
            </button>
          </div>
        )}
        {alert.kind === 'other' && (
          <div className="cs-alert cs-alert-danger" role="alert">
            {alert.messages.map((message) => (
              <span key={message}>{message}</span>
            ))}
          </div>
        )}
        <dl className="cs-dl">
          <dt>Müşteri</dt>
          <dd>{quote.customerTitle}</dd>
          <dt>Teklif tarihi</dt>
          <dd>{formatDate(quote.quoteDate)}</dd>
          <dt>Sorumlu</dt>
          <dd>{quote.assigneeName}</dd>
          <dt>Geçerli tutar</dt>
          <dd>
            <CurrentAmount quote={quote} />
          </dd>
        </dl>
        <div className="fld">
          <label htmlFor={subject.id}>Konu{required}</label>
          <input
            ref={(element) => {
              inputs.current.subject = element;
            }}
            type="text"
            {...subject.attrs}
            value={values.subject}
            onChange={(event) => {
              update('subject', event.target.value);
            }}
          />
          {subject.note}
        </div>
        <div className="fld">
          <label htmlFor={amount.id}>Tutar (₺, KDV hariç){required}</label>
          <input
            ref={(element) => {
              inputs.current.amount = element;
            }}
            type="text"
            inputMode="decimal"
            autoComplete="off"
            {...amount.attrs}
            value={values.amount}
            onChange={(event) => {
              update('amount', event.target.value);
            }}
          />
          {amount.note}
        </div>
        <div className="fld">
          <label htmlFor={validUntil.id}>Geçerlilik tarihi</label>
          <input
            ref={(element) => {
              inputs.current.validUntil = element;
            }}
            type="date"
            {...validUntil.attrs}
            value={values.validUntil}
            onChange={(event) => {
              update('validUntil', event.target.value);
            }}
          />
          {validUntil.note}
        </div>
        <div className="fld">
          <label htmlFor={note.id}>Not</label>
          <textarea
            ref={(element) => {
              inputs.current.note = element;
            }}
            {...note.attrs}
            value={values.note}
            onChange={(event) => {
              update('note', event.target.value);
            }}
          />
          {note.note}
        </div>
        <QuotePdfButton
          quote={quote}
          {...currentPdfRevision(quote)}
          unsaved={dirty}
          unsavedHintId={unsavedHintId}
        />
        <div className="cs-actions">
          <button className="sk-btn sk-btn-primary" type="submit" disabled={saving}>
            {saving ? 'Kaydediliyor…' : 'Kaydet'}
          </button>
          {/* Kaydedilmemiş taslak değişikliği kazanmayla sessizce atılmasın: önce kaydedilir. */}
          {canWin && (
            <WinAction
              quote={quote}
              disabled={saving || dirty}
              describedBy={dirty ? unsavedHintId : undefined}
              onOpenChange={setDialogOpen}
              onWon={onTransitioned}
              onReload={onReload}
            />
          )}
          <QuoteTransitions
            quote={quote}
            disabled={saving || dirty}
            describedBy={dirty ? unsavedHintId : undefined}
            onOpenChange={setDialogOpen}
            onTransitioned={onTransitioned}
            onReload={onReload}
          />
        </div>
        <QuoteShareLinkSection quote={quote} canWrite />
        <QuoteDecisionSection quote={quote} canAct />
        <QuoteVersions
          quote={quote}
          state={{ status: 'ready', revisions }}
          onOpen={versions.open}
        />
        <QuoteHistory quoteId={quote.id} version={quote.version} />
      </form>
    </>
  );
}

/** Sorumlu seçenekleri: kurumun Sahip/Satış kullanıcıları + kayıtlı sorumlu (artık Satış olmasa da). */
function assigneeOptions(
  assignees: Assignee[],
  quote: Quote | undefined,
  selected: string,
  userName: string | undefined,
): { value: string; label: string }[] {
  const options = assignees.map(({ id, name }) => ({ value: id, label: name }));
  if (quote !== undefined && !options.some((option) => option.value === quote.assigneeId)) {
    options.unshift({ value: quote.assigneeId, label: quote.assigneeName });
  }
  // Liste alınamadı ya da kullanıcı listede eşlenemedi: varsayılan (oluşturan) seçenek.
  if (selected === '') options.unshift({ value: '', label: userName ?? 'Ben' });
  return options;
}

interface QuoteFormProps {
  /** Düzenlenen teklif; yeni teklifte yok. */
  quote: Quote | undefined;
  /** Oturumdaki kullanıcının adı: yeni teklifte varsayılan sorumlu. */
  userName: string | undefined;
  onClose: () => void;
  onSaved: (quote: Quote, created: boolean) => void;
  /** "Teklifi yeniden aç": teklifi sunucudan yeniden yükler. */
  onReload: () => void;
  /** Kayıtlı TASLAK'ta "Gönder" / "Vazgeçildi" geçişi tamamlandı (spec 0007). */
  onTransitioned?: (quote: Quote) => void;
}

function QuoteForm({
  quote,
  userName,
  onClose,
  onSaved,
  onReload,
  onTransitioned,
}: QuoteFormProps) {
  const [today] = useState(() => todayInOrganization());
  const [values, setValues] = useState<Values>(() =>
    quote === undefined
      ? {
          customer: undefined,
          subject: '',
          amount: '',
          quoteDate: today,
          validUntil: '',
          assigneeId: '',
          note: '',
        }
      : toValues(quote),
  );
  const [dirty, setDirty] = useState(false);
  const [errors, setErrors] = useState<FieldErrors>({});
  const [alert, setAlert] = useState<Alert>({ kind: 'none' });
  const [saving, setSaving] = useState(false);
  const [dialogOpen, setDialogOpen] = useState(false);
  const assignees = useAssignees();
  const idPrefix = useId();
  const inputs = useRef<Partial<Record<Field, HTMLElement | null>>>({});
  const pendingFocus = useRef<Field | null>(null);
  // Açılışta odak: mevcut teklifte başlığa, yeni teklifte Müşteri'ye.
  const headingRef = useFocusOnMount<HTMLHeadingElement>();
  const customerRef = useRef<HTMLInputElement>(null);

  useEscapeToClose(!dirty && !saving && !dialogOpen, onClose);

  // Commit içinde (layout effect): panel ekrana geldiği anda odak Müşteri'de; pasif efekt
  // sonraki bir görevde çalışır ve arada odak <body>'de kalır.
  useLayoutEffect(() => {
    if (quote === undefined) customerRef.current?.focus();
  }, [quote]);

  useEffect(() => {
    // Hata yanıtından sonra ilk hatalı alana odak (alanlar yeniden etkinleştikten sonra).
    if (saving || pendingFocus.current === null) return;
    const field = pendingFocus.current;
    (field === 'customer' ? customerRef.current : inputs.current[field])?.focus();
    pendingFocus.current = null;
  }, [saving, errors]);

  const assigneeList = assignees.status === 'ready' ? assignees.items : [];
  // Yeni teklifte varsayılan sorumlu oturumdaki kullanıcıdır (adıyla, tek eşleşmeyse).
  const matches = assigneeList.filter((assignee) => assignee.name === userName);
  const defaultAssignee = quote === undefined && matches.length === 1 ? (matches[0]?.id ?? '') : '';
  const assigneeId = values.assigneeId !== '' ? values.assigneeId : defaultAssignee;
  const options = assigneeOptions(assigneeList, quote, assigneeId, userName);

  function update<K extends keyof Values>(field: K, value: Values[K]) {
    setValues((current) => ({ ...current, [field]: value }));
    setDirty(true);
  }

  async function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault();
    if (saving) return;
    if (values.quoteDate === '') {
      // Boş tarih gövdede tarih olarak yazılamaz (sunucu yalnız "Geçersiz değer." der): istek
      // gönderilmeden alan altında söylenir.
      setErrors({ quoteDate: [QUOTE_DATE_REQUIRED_MESSAGE] });
      setAlert({ kind: 'none' });
      pendingFocus.current = 'quoteDate';
      return;
    }
    // Müşteri seçilmemişse boş kimlik gider: sunucu "Müşteri seçin." ile birlikte tüm alan
    // hatalarını tek yanıtta döndürür (son söz sunucuda).
    const customerId = values.customer?.id ?? NO_CUSTOMER_ID;
    setSaving(true);
    setAlert({ kind: 'none' });
    const outcome = await send(
      quote === undefined
        ? api.POST('/api/quotes', {
            body: toCreateRequest(values, customerId, assigneeId),
          })
        : api.PUT('/api/quotes/{id}', {
            params: { path: { id: quote.id } },
            body: toUpdateRequest({ ...values, assigneeId }, customerId, quote),
          }),
    );
    if (outcome.kind === 'saved') {
      setErrors({});
      setDirty(false);
      setSaving(false);
      onSaved(outcome.quote, quote === undefined);
      return;
    }
    if (outcome.kind === 'invalid') {
      setErrors(outcome.fields);
      setAlert(
        outcome.other.length > 0 ? { kind: 'other', messages: outcome.other } : { kind: 'none' },
      );
      pendingFocus.current =
        FIELD_ORDER.find((field) => outcome.fields[field] !== undefined) ?? null;
    } else {
      setErrors({});
      setAlert(outcome);
    }
    setSaving(false);
  }

  /** Alanın kimliği, hata bağlantısı ve hata/ipucu metni (hata varken ipucunun yerini alır). */
  function describe(field: Field, hint?: string) {
    const id = `${idPrefix}-${field}`;
    const fieldErrors = errors[field];
    const invalid = fieldErrors !== undefined;
    const noteId = `${id}-${invalid ? 'err' : 'hint'}`;
    const describedBy = invalid || hint !== undefined ? noteId : undefined;
    const note = invalid ? (
      <div className="cs-err" id={noteId}>
        {fieldErrors.join(' ')}
      </div>
    ) : hint !== undefined ? (
      <div className="cs-hint" id={noteId}>
        {hint}
      </div>
    ) : null;
    return {
      id,
      invalid,
      note,
      attrs: {
        id,
        disabled: saving,
        className: invalid ? 'is-invalid' : undefined,
        'aria-invalid': invalid ? true : undefined,
        'aria-describedby': describedBy,
      },
    };
  }

  const heading = quote === undefined ? 'Yeni teklif' : quote.subject;
  const customerField = describe('customer', CUSTOMER_HINT);
  const subject = describe('subject');
  const amount = describe('amount', AMOUNT_HINT);
  const quoteDate = describe('quoteDate');
  const validUntil = describe('validUntil');
  const assignee = describe('assignee');
  const note = describe('note');
  const required = <span className="cs-req"> (zorunlu)</span>;
  // Kaydedilmemiş düzenleme geçişle sessizce atılmasın: önce kaydedilir.
  const unsavedHintId = `${idPrefix}-unsaved`;

  return (
    <form
      className="cs-panel"
      aria-label={heading}
      aria-busy={saving}
      noValidate
      onSubmit={(event) => void handleSubmit(event)}
    >
      <PanelHead
        title={heading}
        meta={<QuoteMeta quote={quote} />}
        onClose={onClose}
        disabled={saving}
        headingRef={quote !== undefined ? headingRef : undefined}
      />
      {alert.kind === 'save-error' && (
        <div className="cs-alert cs-alert-danger" role="alert">
          <span>{SAVE_ERROR_MESSAGE}</span>
        </div>
      )}
      {alert.kind === 'not-found' && (
        <div className="cs-alert cs-alert-danger" role="alert">
          <span>{NOT_FOUND_MESSAGE}</span>
        </div>
      )}
      {alert.kind === 'conflict' && (
        <div className="cs-alert cs-alert-warning" role="alert">
          <span>{CONFLICT_MESSAGE}</span>
          <button className="sk-btn" type="button" onClick={onReload}>
            Teklifi yeniden aç
          </button>
        </div>
      )}
      {alert.kind === 'state-conflict' && (
        <div className="cs-alert cs-alert-warning" role="alert">
          <span>{TRANSITION_CONFLICT_MESSAGE}</span>
          <button className="sk-btn" type="button" onClick={onReload}>
            Teklifi yeniden aç
          </button>
        </div>
      )}
      {alert.kind === 'other' && (
        <div className="cs-alert cs-alert-danger" role="alert">
          {alert.messages.map((message) => (
            <span key={message}>{message}</span>
          ))}
        </div>
      )}
      <div className="fld">
        <label htmlFor={customerField.id}>Müşteri{required}</label>
        <CustomerPicker
          id={customerField.id}
          inputRef={customerRef}
          value={values.customer}
          onChange={(customer) => {
            update('customer', customer);
          }}
          disabled={saving}
          invalid={customerField.invalid}
          describedBy={customerField.attrs['aria-describedby']}
        />
        {customerField.note}
      </div>
      <div className="fld">
        <label htmlFor={subject.id}>Konu{required}</label>
        <input
          ref={(element) => {
            inputs.current.subject = element;
          }}
          type="text"
          {...subject.attrs}
          value={values.subject}
          onChange={(event) => {
            update('subject', event.target.value);
          }}
        />
        {subject.note}
      </div>
      <div className="fld">
        <label htmlFor={amount.id}>Tutar (₺, KDV hariç){required}</label>
        <input
          ref={(element) => {
            inputs.current.amount = element;
          }}
          type="text"
          inputMode="decimal"
          autoComplete="off"
          {...amount.attrs}
          value={values.amount}
          onChange={(event) => {
            update('amount', event.target.value);
          }}
        />
        {amount.note}
      </div>
      <div className="qt-row2">
        <div className="fld">
          <label htmlFor={quoteDate.id}>Teklif tarihi{required}</label>
          <input
            ref={(element) => {
              inputs.current.quoteDate = element;
            }}
            type="date"
            {...quoteDate.attrs}
            value={values.quoteDate}
            onChange={(event) => {
              update('quoteDate', event.target.value);
            }}
          />
          {quoteDate.note}
        </div>
        <div className="fld">
          <label htmlFor={validUntil.id}>Geçerlilik tarihi</label>
          <input
            ref={(element) => {
              inputs.current.validUntil = element;
            }}
            type="date"
            {...validUntil.attrs}
            value={values.validUntil}
            onChange={(event) => {
              update('validUntil', event.target.value);
            }}
          />
          {validUntil.note}
        </div>
      </div>
      <div className="fld">
        <label htmlFor={assignee.id}>Sorumlu{required}</label>
        <select
          ref={(element) => {
            inputs.current.assignee = element;
          }}
          {...assignee.attrs}
          value={assigneeId}
          onChange={(event) => {
            update('assigneeId', event.target.value);
          }}
        >
          {options.map((option) => (
            <option key={option.value} value={option.value}>
              {option.label}
            </option>
          ))}
        </select>
        {assignee.note}
      </div>
      <div className="fld">
        <label htmlFor={note.id}>Not</label>
        <textarea
          ref={(element) => {
            inputs.current.note = element;
          }}
          {...note.attrs}
          value={values.note}
          onChange={(event) => {
            update('note', event.target.value);
          }}
        />
        {note.note}
      </div>
      {quote !== undefined && (
        <QuotePdfButton
          quote={quote}
          {...currentPdfRevision(quote)}
          unsaved={dirty}
          unsavedHintId={unsavedHintId}
        />
      )}
      <div className="cs-actions">
        <button className="sk-btn sk-btn-primary" type="submit" disabled={saving}>
          {saving ? 'Kaydediliyor…' : 'Kaydet'}
        </button>
        {quote !== undefined && onTransitioned !== undefined && (
          <QuoteTransitions
            quote={quote}
            disabled={saving || dirty}
            describedBy={dirty ? unsavedHintId : undefined}
            onOpenChange={setDialogOpen}
            onTransitioned={onTransitioned}
            onReload={onReload}
          />
        )}
        <button className="sk-btn" type="button" disabled={saving} onClick={onClose}>
          Vazgeç
        </button>
      </div>
      {quote !== undefined && <QuoteShareLinkSection quote={quote} canWrite />}
      {quote !== undefined && <QuoteDecisionSection quote={quote} canAct />}
      {quote !== undefined && <QuoteHistory quoteId={quote.id} version={quote.version} />}
    </form>
  );
}
