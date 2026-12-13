// Davet sayfası — spec 0024 Req 4, mockup 0024 #davet-sayfa*. Oturumsuz; bağlantı adresin fragment'ındadır
// (`/davet#<token>`: sunucuya gitmez). Bağlantı gövdeyle gönderilir. Kabulde kişi giriş yapmış olarak Karne'ye gelir.
import { useEffect, useState, type SubmitEvent } from 'react';
import { api, type InvitationInfo, type ProblemDetails } from '../api/client';
import { navigate } from '../router';
import { session } from '../session/session';

export const INVALID_LINK_MESSAGE =
  'Bu davet bağlantısı geçerli değil. Davet edenden yeni bağlantı isteyin.';
export const UNAVAILABLE_MESSAGE =
  'Şu an davet açılamıyor. Bağlantınızı kontrol edip tekrar deneyin.';
export const PASSWORD_HINT = 'En az 12 karakter.';

type State =
  | { kind: 'loading' }
  | { kind: 'invalid' }
  | { kind: 'unavailable' }
  | { kind: 'form'; info: InvitationInfo };

// Bağlantı base64url'dir: çözmeye gerek yok. Bozuk bir yüzde kodlaması (ör. `#%E0`) çözülmeye çalışılırsa sayfa
// düşerdi (review 0024 L-3); çözülemeyen bağlantı boş sayılır ve "geçersiz bağlantı" durumu görünür.
function readToken(): string {
  const raw = window.location.hash.replace(/^#/, '');
  try {
    return decodeURIComponent(raw);
  } catch {
    return '';
  }
}

export function InvitationPage() {
  const [token] = useState(readToken);
  const [state, setState] = useState<State>(() =>
    token === '' ? { kind: 'invalid' } : { kind: 'loading' },
  );
  const [password, setPassword] = useState('');
  const [confirmation, setConfirmation] = useState('');
  const [submitting, setSubmitting] = useState(false);
  const [fields, setFields] = useState<Record<string, string[]>>({});
  const [alert, setAlert] = useState<string | undefined>(undefined);

  useEffect(() => {
    if (token === '') return;
    api
      .POST('/api/invitations/lookup', { body: { token } })
      .then(({ data, response }) => {
        if (data !== undefined) setState({ kind: 'form', info: data });
        else setState({ kind: response.status === 400 ? 'invalid' : 'unavailable' });
      })
      .catch(() => {
        setState({ kind: 'unavailable' });
      });
  }, [token]);

  async function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault();
    if (submitting) return;
    setSubmitting(true);
    setAlert(undefined);
    // VERIFY 0024 F-4: önceki gönderimin alan hataları yeni gönderimde kalmaz.
    setFields({});
    try {
      const { data, error, response } = await api.POST('/api/invitations/accept', {
        body: { token, password, passwordConfirmation: confirmation },
      });
      if (data !== undefined) {
        const expiresAt = Date.parse(data.expiresAt);
        session.set({ accessToken: data.accessToken, expiresAt });
        // Bağlantı adreste kalmaz.
        window.history.replaceState(null, '', '/davet');
        navigate('/', { replace: true });
        return;
      }
      const problem = error as ProblemDetails | undefined;
      if (response.status === 400 && problem?.errors !== undefined) {
        const next: Record<string, string[]> = {};
        for (const [key, messages] of Object.entries(problem.errors)) {
          next[key.charAt(0).toLowerCase() + key.slice(1)] = messages;
        }
        setFields(next);
      } else if (response.status === 400) {
        setState({ kind: 'invalid' });
      } else {
        setAlert(UNAVAILABLE_MESSAGE);
      }
    } catch {
      setAlert(UNAVAILABLE_MESSAGE);
    }
    setSubmitting(false);
  }

  const error = (name: string) => fields[name]?.join(' ');

  return (
    <main className="lg">
      <div className="lg-card" aria-busy={state.kind === 'loading' || submitting}>
        <div className="lg-brand">
          ŞİRKET <b>KARNESİ</b>
        </div>
        {state.kind === 'loading' && <div className="sk-skeleton us-skeleton" />}
        {state.kind === 'invalid' && (
          <>
            <div className="alert" role="alert">
              <h1>Davet bağlantısı geçerli değil</h1>
              <p>{INVALID_LINK_MESSAGE}</p>
            </div>
            <a
              className="kc-link"
              href="/login"
              onClick={(event) => {
                event.preventDefault();
                navigate('/login');
              }}
            >
              Giriş ekranına dön
            </a>
          </>
        )}
        {state.kind === 'unavailable' && (
          <div className="alert" role="alert">
            {UNAVAILABLE_MESSAGE}
          </div>
        )}
        {state.kind === 'form' && (
          <form
            className="us-form"
            aria-labelledby="invitation-title"
            onSubmit={(event) => void handleSubmit(event)}
          >
            <div>
              <p className="us-note">{state.info.organizationName}</p>
              <h1 id="invitation-title">
                {state.info.fullName}, Şirket Karnesi'ne davet edildiniz
              </h1>
            </div>
            {alert !== undefined && (
              <div className="alert" role="alert">
                {alert}
              </div>
            )}
            <div className="fld">
              <label htmlFor="invitation-email">E-posta</label>
              <input id="invitation-email" type="email" value={state.info.email} readOnly />
            </div>
            <div className="fld">
              <label htmlFor="invitation-password">Parola</label>
              <input
                id="invitation-password"
                type="password"
                autoComplete="new-password"
                required
                disabled={submitting}
                value={password}
                aria-invalid={error('password') !== undefined}
                aria-describedby="invitation-password-hint"
                onChange={(event) => {
                  setPassword(event.target.value);
                }}
              />
              <span
                id="invitation-password-hint"
                className={error('password') !== undefined ? 'us-err' : 'us-note'}
              >
                {error('password') ?? PASSWORD_HINT}
              </span>
            </div>
            <div className="fld">
              <label htmlFor="invitation-confirmation">Parola (tekrar)</label>
              <input
                id="invitation-confirmation"
                type="password"
                autoComplete="new-password"
                required
                disabled={submitting}
                value={confirmation}
                aria-invalid={error('passwordConfirmation') !== undefined}
                onChange={(event) => {
                  setConfirmation(event.target.value);
                }}
              />
              {error('passwordConfirmation') !== undefined && (
                <span className="us-err" role="alert">
                  {error('passwordConfirmation')}
                </span>
              )}
            </div>
            <button className="sk-btn sk-btn-primary" type="submit" disabled={submitting}>
              {submitting ? 'Hesap oluşturuluyor…' : 'Hesabı oluştur'}
            </button>
          </form>
        )}
      </div>
    </main>
  );
}
