import { useEffect } from 'react';
import { session } from '../session/session';
import { BrandMark } from '../shell/AppShell';

export const OPENING_MESSAGE = 'Oturum açılıyor…';

/**
 * Açılışta bellekte oturum yokken sessiz yenileme (spec 0039 Req 4a; mockup 0039 #acilis-oturum-aciliyor): yenileme
 * sürerken yalnız bu gösterge görünür — giriş ekranı da korunan ekran da yanıp sönmez.
 */
export function SessionBootstrap() {
  useEffect(() => {
    void session.bootstrap();
  }, []);

  return (
    <div className="ob-wrap">
      <div className="ob">
        <div className="lg-brand">
          <BrandMark />
          <span>
            ŞİRKET <b>KARNESİ</b>
          </span>
        </div>
        <span className="ob-spin" aria-hidden="true" />
        <p role="status" aria-live="polite">
          {OPENING_MESSAGE}
        </p>
      </div>
    </div>
  );
}
