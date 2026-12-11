// Hedefler ekranı — spec 0015 Req 1–6, UX "Ekran" durumları (mockup 0015 #hedefler-*). Yıl seçici
// yalnız sunucunun verdiği yılları (`selectableYears`) sunar; tablo, toplamlar ve farklar
// sunucudan gelir (docs/architecture.md, yasak 7). Panel açılıp kapanınca tablo yeniden kurulmaz:
// Esc ile kapanınca odak seçili satıra döner.
import { useCallback, useEffect, useRef, useState } from 'react';
import type { Role } from '../api/client';
import { todayInOrganization } from '../quotes/formatAmount';
import {
  navigate,
  TARGETS_PATH,
  targetMonthPath,
  targetQuarterPath,
  targetsYearPath,
  type TargetPanelRoute,
} from '../router';
import { canSetTargets } from './permissions';
import { TargetPanel } from './TargetPanel';
import { TargetTable } from './TargetTable';
import { useTargetYear } from './useTargets';

export const LOAD_ERROR_MESSAGE = 'Hedefler yüklenemedi.';
const SKELETON_ROWS = 6;

interface TargetsPageProps {
  /** Oturumdaki kullanıcının rolü; kurum bilgisi yüklenirken yok. */
  role: Role | undefined;
  /** Adresteki yıl (`/hedefler/<yıl>`); yoksa sunucunun "bu yıl"ı. */
  year: number | undefined;
  /** Paneli açık dönem (`/ay/<n>`, `/ceyrek/<n>`). */
  panel: TargetPanelRoute;
}

/**
 * Tablo gelmeden önce yıl seçicinin seçenekleri: kurumun bugününe göre geçen, bu ve gelecek yıl
 * (yalnız ön dolgu — tablo gelince sunucunun `selectableYears`'ı geçerlidir; son söz sunucuda).
 */
function fallbackYears(): number[] {
  const current = Number(todayInOrganization().slice(0, 4));
  return [current - 1, current, current + 1];
}

export function TargetsPage({ role, year, panel }: TargetsPageProps) {
  const [reloadKey, setReloadKey] = useState(0);
  const { state, retry } = useTargetYear(year, reloadKey);
  const listRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    // Seçilebilir aralık dışındaki yıl (Req 1): sunucu reddeder, ekran bu yıla döner.
    if (state.status === 'not-found') navigate(TARGETS_PATH, { replace: true });
  }, [state.status]);

  // Tablo yalnız istenen yılınsa gösterilir; yıl değişirken eski yılın tablosu yerine iskelet.
  const data =
    state.status === 'ready' && (state.requested === year || state.data.year === year)
      ? state.data
      : undefined;
  const shownYear = year ?? data?.year;

  const closePanel = useCallback(() => {
    // Odak seçili satıra döner (satır panel kapanınca yeniden kurulmaz).
    listRef.current?.querySelector<HTMLElement>('tbody tr[aria-current="true"]')?.focus();
    if (shownYear !== undefined) navigate(targetsYearPath(shownYear));
    else navigate(TARGETS_PATH);
  }, [shownYear]);

  const handleChanged = useCallback(() => {
    // Kaydet ya da kaldır sonrası tablo ve toplamlar yenilenir (UX "Flow").
    setReloadKey((n) => n + 1);
  }, []);

  const years = state.status === 'ready' ? state.data.selectableYears : fallbackYears();
  // Sunucu yanıtı gelene kadar istenen yıl ya da kurumun bu yılı seçili görünür (VERIFY F-3); yanıt gelince
  // sunucunun yılı ve `selectableYears` geçerlidir.
  const selectValue =
    year ??
    (state.status === 'ready' ? state.data.year : Number(todayInOrganization().slice(0, 4)));

  let body;
  if (state.status === 'error') {
    body = (
      <div className="cs-alert cs-alert-danger" role="alert">
        <span>{LOAD_ERROR_MESSAGE}</span>
        <button className="sk-btn" type="button" onClick={retry}>
          Yeniden dene
        </button>
      </div>
    );
  } else if (data === undefined) {
    body = (
      <div aria-busy="true" aria-label="Hedefler yükleniyor">
        {Array.from({ length: SKELETON_ROWS }, (_, index) => (
          <div key={index} className="sk-skeleton" data-testid="targets-skeleton-row" />
        ))}
      </div>
    );
  } else {
    body = (
      <>
        {!data.hasAnyTarget && (
          <p className="cs-note" role="status">
            {data.year} için henüz hedef yok.
            {canSetTargets(role) && ' Bir ay seçip hedef koyabilirsiniz.'}
          </p>
        )}
        <TargetTable
          data={data}
          selected={panel}
          onSelect={(scope, index) => {
            navigate(
              scope === 'month'
                ? targetMonthPath(data.year, index)
                : targetQuarterPath(data.year, index),
            );
          }}
        />
      </>
    );
  }

  const panelOpen = panel.kind !== 'none' && year !== undefined;
  return (
    <main className="ct">
      <div className={panelOpen ? 'cs-split' : 'tg-single'}>
        <div className="cs-left" ref={listRef}>
          <div className="cs-head">
            <div>
              <div className="sk-kpi-eyebrow">Hedefler</div>
              <h2>Aylık hedefler</h2>
              <div className="sk-cell-id">Tahsil edilen gelir · Tüm tutarlar KDV hariç</div>
            </div>
            <div className="tg-year">
              <label htmlFor="targets-year">Yıl</label>
              <select
                id="targets-year"
                value={String(selectValue)}
                onChange={(event) => {
                  navigate(targetsYearPath(Number(event.target.value)));
                }}
              >
                {years.map((option) => (
                  <option key={option} value={String(option)}>
                    {option}
                  </option>
                ))}
              </select>
            </div>
          </div>
          {body}
        </div>
        {panelOpen && (
          <TargetPanel
            key={`${panel.kind}:${String(panel.index)}:${String(year)}`}
            period={{ year, scope: panel.kind, index: panel.index }}
            role={role}
            onClose={closePanel}
            onChanged={handleChanged}
          />
        )}
      </div>
    </main>
  );
}
