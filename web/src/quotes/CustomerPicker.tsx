// Teklif formunda müşteri seçimi — spec 0006 Req 7 (yazdıkça arar, en çok 50 sonuç, seçili müşteri
// her zaman görünür) ve Accessibility (klavyeyle aranır ve seçilir). WAI-ARIA combobox + listbox.
// Arama sunucuda (GET /api/customers?search, 0005'in Türkçe katlaması); sayfa boyu 50.
import { useEffect, useId, useState, type KeyboardEvent, type Ref } from 'react';
import { api } from '../api/client';

export const PICKER_DEBOUNCE_MS = 300;
/** Aramada sonuç yokken (teklif formu). */
export const PICKER_EMPTY_MESSAGE = 'Eşleşen müşteri yok.';
/** Sunucu sınırı: ListCustomersQueryValidator.SearchMaxLength. */
const SEARCH_MAX_LENGTH = 200;

export interface PickedCustomer {
  id: string;
  title: string;
}

type Results =
  | { status: 'idle' }
  | { status: 'loading' }
  | { status: 'error' }
  | { status: 'ready'; items: PickedCustomer[] };

interface CustomerPickerProps {
  id: string;
  value: PickedCustomer | undefined;
  onChange: (customer: PickedCustomer | undefined) => void;
  disabled: boolean;
  invalid: boolean;
  describedBy: string | undefined;
  inputRef?: Ref<HTMLInputElement>;
  /** Aramada sonuç yokken gösterilen metin (yeni iş sihirbazı: spec 0036 Req 3, G2). */
  emptyMessage?: string;
}

export function CustomerPicker({
  id,
  value,
  onChange,
  disabled,
  invalid,
  describedBy,
  inputRef,
  emptyMessage = PICKER_EMPTY_MESSAGE,
}: CustomerPickerProps) {
  const listId = useId();
  const [text, setText] = useState(value?.title ?? '');
  // Alanda seçili müşterinin unvanı duruyorsa (kullanıcı yazmadıysa) liste süzülmez.
  const term = value !== undefined && text === value.title ? '' : text.trim();
  const [open, setOpen] = useState(false);
  // Sunucuya giden arama metni; `undefined` = henüz arama yapılmadı.
  const [search, setSearch] = useState<string | undefined>(undefined);
  const [results, setResults] = useState<Results>({ status: 'idle' });
  const [active, setActive] = useState(0);
  // Aynı metinle yeniden arama (hatadan sonra) için sayaç.
  const [attempt, setAttempt] = useState(0);

  function requestSearch(next: string) {
    setSearch(next);
    setResults({ status: 'loading' });
    setAttempt((n) => n + 1);
  }

  // Yazarken her tuşta istek atılmaz: son tuştan PICKER_DEBOUNCE_MS sonra sunucuda aranır.
  useEffect(() => {
    if (!open) return;
    const next = term;
    if (next === search) return;
    const timer = setTimeout(() => {
      requestSearch(next);
    }, PICKER_DEBOUNCE_MS);
    return () => {
      clearTimeout(timer);
    };
  }, [open, term, search]);

  useEffect(() => {
    if (search === undefined) return;
    let current = true;
    const query = search === '' ? { page: 1 } : { search, page: 1 };
    api
      .GET('/api/customers', { params: { query } })
      .then(({ data }) => {
        if (!current) return;
        if (data === undefined) {
          setResults({ status: 'error' });
          return;
        }
        setResults({
          status: 'ready',
          items: data.items.slice(0, 50).map(({ id: customerId, title }) => ({
            id: customerId,
            title,
          })),
        });
        setActive(0);
      })
      .catch(() => {
        if (current) setResults({ status: 'error' });
      });
    return () => {
      current = false;
    };
  }, [search, attempt]);

  // Seçili müşteri listede her zaman görünür: aramada yoksa listenin başına eklenir.
  const found = results.status === 'ready' ? results.items : [];
  const options =
    value !== undefined && !found.some((item) => item.id === value.id) ? [value, ...found] : found;
  const expanded = open && options.length > 0;
  const activeOption = expanded ? options[Math.min(active, options.length - 1)] : undefined;
  const optionId = (customerId: string) => `${listId}-${customerId}`;

  function choose(customer: PickedCustomer) {
    onChange(customer);
    setText(customer.title);
    setOpen(false);
  }

  function close() {
    setOpen(false);
    // Yazılan metin seçim değildir: seçili müşterinin unvanına dönülür; boşaltılırsa seçim kalkar.
    if (text.trim() === '') {
      if (value !== undefined) onChange(undefined);
      setText('');
    } else {
      setText(value?.title ?? '');
    }
  }

  function handleKeyDown(event: KeyboardEvent<HTMLInputElement>) {
    if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      event.preventDefault();
      if (!open) {
        // Klavyeyle açılış: liste beklemeden yüklenir (yazılan metinle ya da tüm müşteriler).
        setOpen(true);
        if (term !== search || results.status === 'error') requestSearch(term);
        return;
      }
      if (options.length === 0) return;
      const step = event.key === 'ArrowDown' ? 1 : -1;
      setActive((index) => (index + step + options.length) % options.length);
      return;
    }
    if (event.key === 'Enter' && activeOption !== undefined) {
      // Seçim formu göndermez.
      event.preventDefault();
      choose(activeOption);
      return;
    }
    if (event.key === 'Escape' && open) {
      // Liste kapanır; panel kapanmaz.
      event.preventDefault();
      event.stopPropagation();
      close();
    }
  }

  let status: string | undefined;
  if (open && results.status === 'loading' && options.length === 0) status = 'Aranıyor…';
  else if (open && results.status === 'error') status = 'Müşteriler yüklenemedi.';
  else if (open && results.status === 'ready' && options.length === 0) {
    status = emptyMessage;
  }

  return (
    <div className="qt-combo">
      <input
        ref={inputRef}
        id={id}
        type="text"
        role="combobox"
        aria-expanded={expanded}
        aria-controls={listId}
        aria-autocomplete="list"
        aria-activedescendant={activeOption !== undefined ? optionId(activeOption.id) : undefined}
        aria-invalid={invalid ? true : undefined}
        aria-describedby={describedBy}
        className={invalid ? 'is-invalid' : undefined}
        autoComplete="off"
        placeholder="Müşteri ara ve seçin"
        maxLength={SEARCH_MAX_LENGTH}
        value={text}
        disabled={disabled}
        onChange={(event) => {
          setText(event.target.value);
          setOpen(true);
        }}
        onKeyDown={handleKeyDown}
        onBlur={close}
      />
      <ul
        className="qt-listbox"
        id={listId}
        role="listbox"
        aria-label="Müşteriler"
        hidden={!expanded}
      >
        {expanded &&
          options.map((customer) => (
            <li
              key={customer.id}
              id={optionId(customer.id)}
              role="option"
              aria-selected={customer.id === value?.id}
              className={customer.id === activeOption?.id ? 'is-active' : undefined}
              onMouseDown={(event) => {
                // Odak alanda kalır (blur seçimi iptal etmesin).
                event.preventDefault();
              }}
              onClick={() => {
                choose(customer);
              }}
            >
              {customer.title}
            </li>
          ))}
      </ul>
      {status !== undefined && (
        <div className="qt-combo-status" role="status">
          {status}
        </div>
      )}
    </div>
  );
}
