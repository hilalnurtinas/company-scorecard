// Ayarlar → E-posta özeti — spec 0038 Req 10, mockup 0038 #ayarlar-sahip · #ayarlar-finans-kapali ·
// #ayarlar-kaydediliyor · #ayarlar-hata. Dört rol; kullanıcı yalnız kendi tercihini görür ve değiştirir. Anahtar
// değişince hemen kaydedilir; sonuç `aria-live="polite"` bölgede duyurulur.
import type { Role } from '../api/client';
import { SettingsTabs } from './SettingsTabs';
import { useWeeklySummaryPreference } from './useWeeklySummaryPreference';

export const SWITCH_LABEL = 'Haftalık karne özetini e-postayla al';
export const SAVED_MESSAGE = 'Kaydedildi.';
export const SAVING_MESSAGE = 'Kaydediliyor…';
export const SAVE_FAILED_MESSAGE = 'Tercih kaydedilemedi. Tekrar deneyin.';
export const LOAD_FAILED_MESSAGE =
  'E-posta özeti tercihi yüklenemedi. Bağlantınızı kontrol edip tekrar deneyin.';

export function WeeklySummarySettings({ role }: { role: Role | undefined }) {
  const { state, retry, toggle } = useWeeklySummaryPreference();

  let body;
  if (state.status === 'loading') {
    body = <div className="sk-skeleton ez-skeleton" aria-busy="true" />;
  } else if (state.status === 'error') {
    body = (
      <div className="cs-alert cs-alert-danger" role="alert">
        {LOAD_FAILED_MESSAGE}{' '}
        <button className="sk-btn" type="button" onClick={retry}>
          Yeniden dene
        </button>
      </div>
    );
  } else {
    const saving = state.save === 'saving';
    body = (
      <>
        <div className="ez-switch">
          {/* Kayıt sürerken `aria-disabled`: `disabled` klavye odağını düşürürdü (AC-12). */}
          <button
            className="ez-track"
            type="button"
            role="switch"
            aria-checked={state.enabled}
            aria-disabled={saving ? true : undefined}
            aria-labelledby="ez-label"
            aria-describedby="ez-sub"
            onClick={() => {
              if (!saving) toggle();
            }}
          />
          <div>
            <div className="ez-label" id="ez-label">
              {SWITCH_LABEL}
            </div>
            <div className="ez-sub" id="ez-sub">
              Her pazartesi 08:00 · {state.email}
            </div>
            <div className="ez-sub">
              Dört kahraman sayı, geçen haftanın tahsilatları ve en eski geciken tahsilatlar.
            </div>
          </div>
        </div>
        <div className="ez-status" aria-live="polite">
          {saving && <span className="cs-hint">{SAVING_MESSAGE}</span>}
          {state.save === 'saved' && (
            <div className="cs-alert rv-ok" role="status">
              {SAVED_MESSAGE}
            </div>
          )}
          {state.save === 'failed' && (
            <div className="cs-alert cs-alert-danger" role="alert">
              {SAVE_FAILED_MESSAGE}
            </div>
          )}
        </div>
      </>
    );
  }

  return (
    <main className="ct">
      <div className="cs-head">
        <div>
          <div className="sk-kpi-eyebrow">Ayarlar</div>
          <h2>E-posta özeti</h2>
          <div className="sk-cell-id">Yalnız kendi tercihinizi değiştirirsiniz</div>
        </div>
      </div>
      <SettingsTabs active="weeklySummary" role={role} />
      {body}
    </main>
  );
}
