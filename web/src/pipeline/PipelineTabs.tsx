// Teklif Hattı sekmeleri — spec 0006 Req 6 (mockup 0006, `.mk-tabs`).
// Sekmeler bağlantıdır (her biri kendi adresini açar); ok tuşları sekmeler arasında odağı taşır,
// Enter ya da tıklama sekmeyi açar (WAI-ARIA tabs, elle etkinleştirme).
import { useRef, type KeyboardEvent } from 'react';
import { CUSTOMERS_PATH, navigate, QUOTES_PATH } from '../router';

export type PipelineTab = 'quotes' | 'customers';

const TABS: readonly { tab: PipelineTab; label: string; href: string }[] = [
  { tab: 'quotes', label: 'Teklifler', href: QUOTES_PATH },
  { tab: 'customers', label: 'Müşteriler', href: CUSTOMERS_PATH },
];

export function PipelineTabs({ active }: { active: PipelineTab }) {
  const links = useRef<(HTMLAnchorElement | null)[]>([]);

  function handleKeyDown(event: KeyboardEvent<HTMLAnchorElement>, index: number) {
    const last = TABS.length - 1;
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
    <div className="pl-tabs" role="tablist" aria-label="Teklif Hattı">
      {TABS.map(({ tab, label, href }, index) => {
        const selected = tab === active;
        return (
          <a
            key={tab}
            ref={(element) => {
              links.current[index] = element;
            }}
            href={href}
            role="tab"
            aria-selected={selected}
            tabIndex={selected ? 0 : -1}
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
        );
      })}
    </div>
  );
}
