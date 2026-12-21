// Haftalık özeti kapatma sayfası — spec 0038 Req 11, mockup 0038 #kapatma-onay · #kapatma-tamam · #kapatma-gecersiz.
// Oturumsuz, uygulama menüsü yok. Sayfayı açmak tercihi değiştirmez (e-posta tarayıcılarının önceden açması özeti
// kapatmamalı); yalnız "Özeti kapat" kapatır. Odak her durumda başlıkta açılır; sayfa klavyeyle tamamlanır.
import { useLayoutEffect, useRef, type ReactNode } from 'react';
import { navigate } from '../router';
import { useWeeklySummaryUnsubscribe } from './useWeeklySummaryUnsubscribe';

export const CONFIRM_LABEL = 'Özeti kapat';
export const DONE_TITLE = 'Haftalık özet kapatıldı.';
export const DONE_TEXT = 'Yeniden açmak için Ayarlar › E-posta özeti.';
export const INVALID_TITLE = 'Bu bağlantı geçersiz ya da süresi dolmuş.';
export const INVALID_TEXT = "Özeti Ayarlar › E-posta özeti'nden kapatabilirsiniz.";
export const ERROR_TITLE = 'Şu an işlem yapılamıyor.';
export const ERROR_TEXT = 'Bağlantınızı kontrol edip tekrar deneyin.';

function AppLink() {
  return (
    <a
      className="qt-link"
      href="/"
      onClick={(event) => {
        event.preventDefault();
        navigate('/');
      }}
    >
      Şirket Karnesi'ne git
    </a>
  );
}

export function UnsubscribePage() {
  const { state, confirm, retry } = useWeeklySummaryUnsubscribe();
  const heading = useRef<HTMLHeadingElement>(null);

  // Odak commit içinde verilir (docs/conventions.md, Known traps: React 19 odak efekti).
  useLayoutEffect(() => {
    heading.current?.focus();
  }, [state.kind]);

  let content: ReactNode;
  if (state.kind === 'loading') {
    content = (
      <div aria-busy="true" aria-label="Yükleniyor">
        <div className="sk-skeleton" style={{ width: '70%', height: 24 }} />
        <div className="sk-skeleton" />
      </div>
    );
  } else if (state.kind === 'preview') {
    content = (
      <>
        <h1 ref={heading} tabIndex={-1}>
          {state.organizationName} haftalık karne özeti
        </h1>
        <p>{state.maskedEmail} adresine gelen haftalık özeti kapatmak üzeresiniz.</p>
        {/* Gönderim sürerken `aria-disabled`: `disabled` klavye odağını düşürürdü (AC-12). */}
        <button
          className="sk-btn sk-btn-primary"
          type="button"
          aria-disabled={state.submitting ? true : undefined}
          onClick={() => {
            if (!state.submitting) confirm();
          }}
        >
          {CONFIRM_LABEL}
        </button>
      </>
    );
  } else if (state.kind === 'done') {
    content = (
      <>
        <h1 ref={heading} tabIndex={-1}>
          {DONE_TITLE}
        </h1>
        <p role="status">{DONE_TEXT}</p>
        <AppLink />
      </>
    );
  } else if (state.kind === 'invalid') {
    content = (
      <>
        <h1 ref={heading} tabIndex={-1}>
          {INVALID_TITLE}
        </h1>
        <p>{INVALID_TEXT}</p>
        <AppLink />
      </>
    );
  } else {
    content = (
      <>
        <h1 ref={heading} tabIndex={-1}>
          {ERROR_TITLE}
        </h1>
        <p role="alert">{ERROR_TEXT}</p>
        <button className="sk-btn" type="button" onClick={retry}>
          Tekrar dene
        </button>
      </>
    );
  }

  return (
    <main className="pub">
      <div className="pub-card">
        <div className="pub-brand">
          ŞİRKET <b>KARNESİ</b>
        </div>
        {content}
      </div>
    </main>
  );
}
