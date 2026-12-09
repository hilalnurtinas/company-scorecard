// Müşteri kartı paneli — spec 0005 Req 1–5, 7; UX "Kart paneli" durumları (mockup #kart-*).
// Doğrulamanın son sözü sunucuda: alan mesajları 400 yanıtının `errors` haritasından gelir.
import {
  Fragment,
  useEffect,
  useId,
  useLayoutEffect,
  useRef,
  useState,
  type Ref,
  type SubmitEvent,
} from 'react';
import {
  api,
  type CreateCustomerRequest,
  type Customer,
  type ProblemDetails,
  type Role,
  type UpdateCustomerRequest,
} from '../api/client';
import { customerPath, customerQuotesPath, CUSTOMERS_PATH, navigate } from '../router';
import { ROLE_LABELS } from '../shell/AppShell';
import { canWriteCustomers } from './permissions';
import { useCustomer } from './useCustomers';

export const SAVE_ERROR_MESSAGE =
  'Müşteri kaydedilemedi. Bağlantınızı kontrol edip tekrar deneyin. Girdiğiniz bilgiler korunuyor.';
export const CONFLICT_MESSAGE =
  'Bu kart siz düzenlerken başka biri tarafından değiştirildi; kaydınız uygulanmadı. Girdiğiniz değerler aşağıda duruyor — gerekirse kopyalayın ve kartı yeniden açın.';
const DUPLICATE_FIELD_MESSAGE = 'Bu unvanla bir müşteri zaten var.';
const TAGS_HINT = 'Virgülle ayırın; en çok 10 etiket.';

type Field = 'title' | 'contactName' | 'email' | 'phone' | 'tags';
type Values = Record<Field, string>;
type FieldErrors = Partial<Record<Field, string[]>>;

const FIELDS: readonly { name: Field; label: string; type: 'text' | 'email' | 'tel' }[] = [
  { name: 'title', label: 'Unvan', type: 'text' },
  { name: 'contactName', label: 'Yetkili kişi', type: 'text' },
  { name: 'email', label: 'E-posta', type: 'email' },
  { name: 'phone', label: 'Telefon', type: 'tel' },
  { name: 'tags', label: 'Etiketler', type: 'text' },
];

const EMPTY: Values = { title: '', contactName: '', email: '', phone: '', tags: '' };

function toValues(customer: Customer): Values {
  return {
    title: customer.title,
    contactName: customer.contactName ?? '',
    email: customer.email ?? '',
    phone: customer.phone ?? '',
    tags: customer.tags.join(', '),
  };
}

/** Form değerlerinden istek gövdesi. Boş isteğe bağlı alan gönderilmez (Req 2: "girilmemiş"). */
function toRequest(values: Values): CreateCustomerRequest {
  const body: CreateCustomerRequest = {
    title: values.title,
    tags: values.tags
      .split(',')
      .map((tag) => tag.trim())
      .filter((tag) => tag !== ''),
  };
  if (values.contactName.trim() !== '') body.contactName = values.contactName;
  if (values.email.trim() !== '') body.email = values.email;
  if (values.phone.trim() !== '') body.phone = values.phone;
  return body;
}

/** Sunucunun alan anahtarı ("Title", "tags[10]", "$.email") → form alanı. */
function fieldOf(key: string): Field | undefined {
  const base = key.replace(/^\$\./, '').replace(/\[\d+\]$/, '');
  const name = base.charAt(0).toLowerCase() + base.slice(1);
  return FIELDS.find((field) => field.name === name)?.name;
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
  | { kind: 'duplicate'; existingTitle: string; existingCustomerId: string | undefined }
  | { kind: 'save-error' }
  | { kind: 'conflict' }
  | { kind: 'other'; messages: string[] };

type SaveOutcome =
  | { kind: 'saved'; customer: Customer }
  | { kind: 'invalid'; fields: FieldErrors; other: string[] }
  | { kind: 'duplicate'; existingTitle: string; existingCustomerId: string | undefined }
  | { kind: 'conflict' }
  | { kind: 'save-error' };

async function saveCustomer(values: Values, existing: Customer | undefined): Promise<SaveOutcome> {
  const body = toRequest(values);
  try {
    const { data, error, response } =
      existing === undefined
        ? await api.POST('/api/customers', { body })
        : await api.PUT('/api/customers/{id}', {
            params: { path: { id: existing.id } },
            body: { ...body, version: existing.version } satisfies UpdateCustomerRequest,
          });
    if (data !== undefined) return { kind: 'saved', customer: data };
    const problem: ProblemDetails = error;
    if (response.status === 400 && problem.errors !== undefined) {
      return { kind: 'invalid', ...readErrors(problem.errors) };
    }
    if (response.status === 409 && problem.code === 'customer.duplicate_title') {
      return {
        kind: 'duplicate',
        existingTitle: problem.existingTitle ?? values.title.trim(),
        existingCustomerId: problem.existingCustomerId,
      };
    }
    if (response.status === 409 && problem.code === 'customer.concurrency_conflict') {
      return { kind: 'conflict' };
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

export type PanelRoute = { kind: 'new' } | { kind: 'card'; id: string };

interface CustomerPanelProps {
  route: PanelRoute;
  /** Kullanıcının rolü; kurum bilgisi yüklenirken yok. */
  role: Role | undefined;
  onClose: () => void;
  /** Kart kaydedildi (oluşturma ya da düzenleme). */
  onSaved: (customer: Customer, created: boolean) => void;
}

export function CustomerPanel({ route, role, onClose, onSaved }: CustomerPanelProps) {
  if (role === undefined) return <PanelLoading onClose={onClose} />;
  if (route.kind === 'new') {
    return canWriteCustomers(role) ? (
      <CustomerForm customer={undefined} onClose={onClose} onSaved={onSaved} onReload={onClose} />
    ) : (
      <NoPermission role={role} onClose={onClose} />
    );
  }
  return <ExistingCustomer id={route.id} role={role} onClose={onClose} onSaved={onSaved} />;
}

function ExistingCustomer({
  id,
  role,
  onClose,
  onSaved,
}: {
  id: string;
  role: Role;
  onClose: () => void;
  onSaved: (customer: Customer, created: boolean) => void;
}) {
  const { state, reload, replace } = useCustomer(id);

  useEffect(() => {
    // Kart yok ya da başka kurumun: varlığı söylenmez, liste açık kalır (Req 10).
    if (state.status === 'not-found') navigate(CUSTOMERS_PATH, { replace: true });
  }, [state.status]);

  if (state.status === 'loading' || state.status === 'not-found') {
    return <PanelLoading onClose={onClose} />;
  }
  if (state.status === 'error') return <PanelLoadError onClose={onClose} onRetry={reload} />;
  const { customer } = state;
  if (!canWriteCustomers(role)) return <ReadOnlyCard customer={customer} onClose={onClose} />;
  return (
    <CustomerForm
      key={`${customer.id}:${customer.version}`}
      customer={customer}
      onClose={onClose}
      onReload={reload}
      onSaved={(saved) => {
        replace(saved);
        onSaved(saved, false);
      }}
    />
  );
}

function PanelHead({
  title,
  onClose,
  disabled = false,
  headingRef,
}: {
  title: string;
  onClose: () => void;
  disabled?: boolean;
  headingRef?: Ref<HTMLHeadingElement> | undefined;
}) {
  return (
    <div className="cs-panel-head">
      <h3 ref={headingRef} tabIndex={-1}>
        {title}
      </h3>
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

/** "Bu müşterinin teklifleri →": Teklifler sekmesi bu müşteriye süzülmüş açılır (spec 0006 Req 8). */
function CustomerQuotesLink({ customerId }: { customerId: string }) {
  const href = customerQuotesPath(customerId);
  return (
    <a
      className="qt-link"
      href={href}
      onClick={(event) => {
        event.preventDefault();
        navigate(href);
      }}
    >
      Bu müşterinin teklifleri →
    </a>
  );
}

function PanelLoading({ onClose }: { onClose: () => void }) {
  useEscapeToClose(true, onClose);
  return (
    <section className="cs-panel" aria-label="Müşteri kartı" aria-busy="true">
      <div className="cs-panel-head">
        <div className="sk-skeleton" style={{ width: '60%', height: 18, margin: 0 }} />
        <button className="cs-x" type="button" aria-label="Paneli kapat" onClick={onClose}>
          ×
        </button>
      </div>
      {FIELDS.map(({ name }) => (
        <div key={name}>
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
    <section className="cs-panel" aria-label="Müşteri kartı">
      <PanelHead title="Müşteri kartı" onClose={onClose} />
      <div className="sk-state sk-state-error" role="alert">
        <h3>Müşteri kartı yüklenemedi</h3>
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
    <section className="cs-panel" aria-label="Yeni müşteri">
      <div className="sk-state">
        <h3>Müşteri ekleyemezsiniz</h3>
        <p>
          Rolünüz ({ROLE_LABELS[role]}) müşteri kartı oluşturmaya ya da değiştirmeye izin vermiyor.
          Sahip ya da Satış rolündeki bir kullanıcıdan isteyin.
        </p>
      </div>
    </section>
  );
}

function ReadOnlyCard({ customer, onClose }: { customer: Customer; onClose: () => void }) {
  useEscapeToClose(true, onClose);
  const headingRef = useFocusOnMount<HTMLHeadingElement>();
  const rows: [string, string | undefined][] = [
    ['Yetkili kişi', customer.contactName],
    ['E-posta', customer.email],
    ['Telefon', customer.phone],
    ['Etiketler', customer.tags.length > 0 ? customer.tags.join(', ') : undefined],
  ];
  return (
    <section className="cs-panel" aria-label="Müşteri kartı">
      <PanelHead title={customer.title} onClose={onClose} headingRef={headingRef} />
      <CustomerQuotesLink customerId={customer.id} />
      <dl className="cs-dl">
        {rows.map(([label, value]) => (
          <Fragment key={label}>
            <dt>{label}</dt>
            <dd>
              {value === undefined || value === '' ? <span className="cs-muted">—</span> : value}
            </dd>
          </Fragment>
        ))}
      </dl>
      <p className="cs-note">Bu kartı yalnız görüntüleyebilirsiniz.</p>
    </section>
  );
}

interface CustomerFormProps {
  /** Düzenlenen kart; yeni kartta yok. */
  customer: Customer | undefined;
  onClose: () => void;
  onSaved: (customer: Customer, created: boolean) => void;
  /** "Kartı yeniden aç": kartı sunucudan yeniden yükler. */
  onReload: () => void;
}

function CustomerForm({ customer, onClose, onSaved, onReload }: CustomerFormProps) {
  const baseline = customer === undefined ? EMPTY : toValues(customer);
  const [values, setValues] = useState<Values>(baseline);
  const [errors, setErrors] = useState<FieldErrors>({});
  const [alert, setAlert] = useState<Alert>({ kind: 'none' });
  const [saving, setSaving] = useState(false);
  const idPrefix = useId();
  const inputs = useRef<Partial<Record<Field, HTMLInputElement | null>>>({});
  const pendingFocus = useRef<Field | null>(null);
  // Açılışta odak: mevcut kartta başlığa, yeni kartta Unvan'a (autoFocus).
  const headingRef = useFocusOnMount<HTMLHeadingElement>();

  const dirty = FIELDS.some(({ name }) => values[name] !== baseline[name]);
  useEscapeToClose(!dirty && !saving, onClose);

  useEffect(() => {
    // Hata yanıtından sonra ilk hatalı alana odak (alanlar yeniden etkinleştikten sonra).
    if (saving || pendingFocus.current === null) return;
    inputs.current[pendingFocus.current]?.focus();
    pendingFocus.current = null;
  }, [saving, errors]);

  async function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault();
    if (saving) return;
    setSaving(true);
    setAlert({ kind: 'none' });
    const outcome = await saveCustomer(values, customer);
    if (outcome.kind === 'saved') {
      setErrors({});
      setSaving(false);
      onSaved(outcome.customer, customer === undefined);
      return;
    }
    if (outcome.kind === 'invalid') {
      setErrors(outcome.fields);
      setAlert(
        outcome.other.length > 0 ? { kind: 'other', messages: outcome.other } : { kind: 'none' },
      );
      pendingFocus.current =
        FIELDS.find(({ name }) => outcome.fields[name] !== undefined)?.name ?? null;
    } else if (outcome.kind === 'duplicate') {
      setErrors({ title: [DUPLICATE_FIELD_MESSAGE] });
      setAlert(outcome);
      pendingFocus.current = 'title';
    } else {
      setErrors({});
      setAlert(outcome);
    }
    setSaving(false);
  }

  const heading = customer === undefined ? 'Yeni müşteri' : customer.title;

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
        onClose={onClose}
        disabled={saving}
        headingRef={customer !== undefined ? headingRef : undefined}
      />
      {customer !== undefined && <CustomerQuotesLink customerId={customer.id} />}
      {alert.kind === 'duplicate' && (
        <div className="cs-alert cs-alert-danger" role="alert">
          <span>
            Bu unvanla bir müşteri zaten var: <b>{alert.existingTitle}</b>
          </span>
          {alert.existingCustomerId !== undefined && (
            <button
              className="sk-btn"
              type="button"
              onClick={() => {
                if (alert.existingCustomerId !== undefined) {
                  navigate(customerPath(alert.existingCustomerId));
                }
              }}
            >
              Kartı aç
            </button>
          )}
        </div>
      )}
      {alert.kind === 'save-error' && (
        <div className="cs-alert cs-alert-danger" role="alert">
          <span>{SAVE_ERROR_MESSAGE}</span>
        </div>
      )}
      {alert.kind === 'conflict' && (
        <div className="cs-alert cs-alert-warning" role="alert">
          <span>{CONFLICT_MESSAGE}</span>
          <button className="sk-btn" type="button" onClick={onReload}>
            Kartı yeniden aç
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
      {FIELDS.map(({ name, label, type }) => {
        const id = `${idPrefix}-${name}`;
        const fieldErrors = errors[name];
        const errorId = fieldErrors !== undefined ? `${id}-err` : undefined;
        const hintId = name === 'tags' ? `${id}-hint` : undefined;
        const describedBy = [errorId, hintId].filter((part) => part !== undefined).join(' ');
        return (
          <div key={name} className="fld">
            <label htmlFor={id}>
              {label}
              {name === 'title' && <span className="cs-req"> (zorunlu)</span>}
            </label>
            <input
              ref={(element) => {
                inputs.current[name] = element;
              }}
              id={id}
              name={name}
              autoFocus={customer === undefined && name === 'title'}
              type={type}
              value={values[name]}
              disabled={saving}
              className={fieldErrors !== undefined ? 'is-invalid' : undefined}
              aria-invalid={fieldErrors !== undefined ? true : undefined}
              aria-describedby={describedBy !== '' ? describedBy : undefined}
              onChange={(event) => {
                const next = event.target.value;
                setValues((current) => ({ ...current, [name]: next }));
              }}
            />
            {fieldErrors !== undefined && (
              <div className="cs-err" id={errorId}>
                {fieldErrors.join(' ')}
              </div>
            )}
            {hintId !== undefined && (
              <div className="cs-hint" id={hintId}>
                {TAGS_HINT}
              </div>
            )}
          </div>
        );
      })}
      <div className="cs-actions">
        <button className="sk-btn sk-btn-primary" type="submit" disabled={saving}>
          {saving ? 'Kaydediliyor…' : 'Kaydet'}
        </button>
        <button className="sk-btn" type="button" disabled={saving} onClick={onClose}>
          Vazgeç
        </button>
      </div>
    </form>
  );
}
