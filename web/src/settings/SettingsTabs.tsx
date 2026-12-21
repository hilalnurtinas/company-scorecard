// Ayarlar sekmeleri — spec 0038 Req 10 (mockup 0038 #ayarlar-*). "Kullanıcılar" yalnız Sahip'e görünür (adresi ve
// uçları sunucuda yine reddedilir; görünmemesi yetki değildir), "E-posta özeti" dört role. Sekmeler bağlantıdır; ok
// tuşları odağı taşır, Enter ya da tıklama sekmeyi açar (WAI-ARIA tabs, elle etkinleştirme; PipelineTabs ile aynı).
import { useRef, type KeyboardEvent } from 'react';
import type { Role } from '../api/client';
import { navigate, USERS_PATH, WEEKLY_SUMMARY_PATH } from '../router';

export type SettingsTab = 'users' | 'weeklySummary';

const TABS: readonly { tab: SettingsTab; label: string; href: string; ownerOnly: boolean }[] = [
  { tab: 'users', label: 'Kullanıcılar', href: USERS_PATH, ownerOnly: true },
  { tab: 'weeklySummary', label: 'E-posta özeti', href: WEEKLY_SUMMARY_PATH, ownerOnly: false },
];

export function SettingsTabs({ active, role }: { active: SettingsTab; role: Role | undefined }) {
  const links = useRef<(HTMLAnchorElement | null)[]>([]);
  // Rol bilinmeden sekme gösterilmez (Sahip'te sekme sayısı sonradan değişmesin).
  if (role === undefined) return null;
  const tabs = TABS.filter((tab) => !tab.ownerOnly || role === 'owner');
  // Seçili sekme görünmüyorsa (Sahip olmayan rol Kullanıcılar adresinde) ilk sekme odak alır.
  const focusable = Math.max(
    0,
    tabs.findIndex((tab) => tab.tab === active),
  );

  function handleKeyDown(event: KeyboardEvent<HTMLAnchorElement>, index: number) {
    const last = tabs.length - 1;
    let next: number | undefined;
    if (event.key === 'ArrowRight') next = index === last ? 0 : index + 1;
    else if (event.key === 'ArrowLeft') next = index === 0 ? last : index - 1;
    else if (event.key === 'Home') next = 0;
    else if (event.key === 'End') next = last;
    if (next === undefined) return;
    event.preventDefault();
    links.current[next]?.focus();
  }

  return (
    <div className="pl-tabs st-tabs" role="tablist" aria-label="Ayarlar">
      {tabs.map(({ tab, label, href }, index) => (
        <a
          key={tab}
          ref={(element) => {
            links.current[index] = element;
          }}
          href={href}
          role="tab"
          aria-selected={tab === active}
          tabIndex={index === focusable ? 0 : -1}
          onKeyDown={(event) => {
            handleKeyDown(event, index);
          }}
          onClick={(event) => {
            // Tam sayfa yüklemesi bellekteki oturumu düşürür; yönlendirici içinde kal.
            event.preventDefault();
            navigate(href);
          }}
        >
          {label}
        </a>
      ))}
    </div>
  );
}
