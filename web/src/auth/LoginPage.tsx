import { useEffect, useState, type SubmitEvent } from 'react';
import { api } from '../api/client';
import { navigate, takeReturnPath } from '../router';
import { isActive, session } from '../session/session';
import { BrandMark } from '../shell/AppShell';

type Status = 'idle' | 'submitting' | 'invalid' | 'unavailable';

// Spec 0004 — Req 2, UX "Giriş" durumları (mockup #giris-hata, #giris-sunucu-hatasi).
export const INVALID_CREDENTIALS_MESSAGE = 'E-posta ya da parola hatalı. Tekrar deneyin.';
/** Spec 0024 Req 8, mockup 0024 #oturum-bitti. */
export const SESSION_EXPIRED_MESSAGE = 'Oturumunuz sona erdi. Yeniden giriş yapın.';
/** Spec 0039 Req 7, mockup 0039 #giris-cikis-yapildi — bilgi iletisi, hata değil. */
export const LOGGED_OUT_MESSAGE = 'Çıkış yapıldı.';
export const UNAVAILABLE_MESSAGE =
  'Şu an giriş yapılamıyor. Bağlantınızı kontrol edip tekrar deneyin.';

type Outcome = 'success' | 'invalid' | 'unavailable';

async function login(email: string, password: string): Promise<Outcome> {
  try {
    const { data, response } = await api.POST('/api/auth/login', { body: { email, password } });
    if (data !== undefined) {
      const expiresAt = Date.parse(data.expiresAt);
      if (Number.isNaN(expiresAt)) return 'unavailable';
      session.set({ accessToken: data.accessToken, expiresAt });
      return 'success';
    }
    // 400/401: hangi alanın yanlış olduğu söylenmez. Diğer her yanıt (5xx …) sunucu hatasıdır.
    return response.status === 400 || response.status === 401 ? 'invalid' : 'unavailable';
  } catch {
    // Ağ hatası, okunamayan yanıt.
    return 'unavailable';
  }
}

export function LoginPage() {
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [status, setStatus] = useState<Status>('idle');
  // Oturumun neden bittiği bir kez gösterilir; okuma saf, sıfırlama efektte (StrictMode çift çağrısı).
  const [ended] = useState(() => session.endReason());
  const submitting = status === 'submitting';

  useEffect(() => {
    session.clearEndReason();
    if (isActive(session.get())) navigate(takeReturnPath(), { replace: true });
  }, []);

  async function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault();
    if (submitting) return;
    setStatus('submitting');
    const outcome = await login(email, password);
    if (outcome === 'success') {
      // Spec 0039 Req 8: oturumsuz açılan korunan adrese döner (yalnız uygulama içi yol; yoksa karne).
      navigate(takeReturnPath());
      return;
    }
    if (outcome === 'invalid') setPassword('');
    setStatus(outcome);
  }

  const message =
    status === 'invalid'
      ? INVALID_CREDENTIALS_MESSAGE
      : status === 'unavailable'
        ? UNAVAILABLE_MESSAGE
        : null;

  return (
    <main className="lg">
      <form
        className="lg-card"
        aria-busy={submitting}
        aria-labelledby="login-title"
        onSubmit={(event) => void handleSubmit(event)}
      >
        <div className="lg-brand">
          <BrandMark />
          <span>
            ŞİRKET <b>KARNESİ</b>
          </span>
        </div>
        <div>
          <h1 id="login-title">Giriş yap</h1>
          <p>Kurumunuzun karnesine e-posta adresinizle girin.</p>
        </div>
        {message === null && ended === 'expired' && (
          <div className="alert" role="status">
            {SESSION_EXPIRED_MESSAGE}
          </div>
        )}
        {message === null && ended === 'loggedOut' && (
          <div className="alert alert-info" role="status">
            {LOGGED_OUT_MESSAGE}
          </div>
        )}
        {message !== null && (
          <div className="alert" role="alert">
            {message}
          </div>
        )}
        <div className="fld">
          <label htmlFor="login-email">E-posta</label>
          <input
            id="login-email"
            type="email"
            // AC-11: odak giriş ekranında e-posta alanında (commit içinde; Known traps, React 19 odak).
            autoFocus
            autoComplete="username"
            required
            disabled={submitting}
            value={email}
            onChange={(event) => {
              setEmail(event.target.value);
            }}
          />
        </div>
        <div className="fld">
          <label htmlFor="login-password">Parola</label>
          <input
            id="login-password"
            type="password"
            autoComplete="current-password"
            required
            disabled={submitting}
            value={password}
            onChange={(event) => {
              setPassword(event.target.value);
            }}
          />
        </div>
        <button className="sk-btn sk-btn-primary" type="submit" disabled={submitting}>
          {submitting ? 'Giriş yapılıyor…' : 'Giriş yap'}
        </button>
      </form>
    </main>
  );
}
