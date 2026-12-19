// Teklifi kazan sihirbazı — spec 0011 Req 1–6, 10–11, UX "Kazan" akışı (mockup 0011 #kazan-*).
// İki adım: kazanma tarihi, sonra dağıtım şablonu ve gelir planı önizlemesi. Önizleme satırları,
// toplam ve sözleşme tutarı sunucudan gelir; önyüz tutarla hesap yapmaz, yalnız biçimlendirir
// (docs/architecture.md, yasak 7). Doğrulamanın son sözü sunucuda: alan mesajları 400 yanıtının
// `errors` haritasından gelir (tarih, taksit sayısı, başlangıç dönemi).
import {
  useCallback,
  useEffect,
  useId,
  useLayoutEffect,
  useRef,
  useState,
  type Dispatch,
  type KeyboardEvent,
  type ReactNode,
  type Ref,
  type SetStateAction,
  type SubmitEvent,
} from 'react';
import { createPortal } from 'react-dom';
import type { AllocationPreview, Quote } from '../api/client';
import {
  formatAmountFull,
  formatDate,
  formatPeriod,
  toAmountInput,
  todayInOrganization,
} from './formatAmount';
import { genitive, TRANSITION_CONFLICT_MESSAGE, trapTab } from './QuoteTransitions';
import {
  previewWin,
  winErrors,
  winQuote,
  type WinField,
  type WinFieldErrors,
  type WinParams,
  type WinTemplate,
} from './useQuotes';

export const WIN_ERROR_MESSAGE = 'Teklif kazanılamadı. Bağlantınızı kontrol edip tekrar deneyin.';
export const WIN_CONFIRM_MESSAGE =
  'Kazanma geri alınamaz. Yeni bir iş açılır ve gelir planı yazılır.';
export const PREVIEW_INVALID_MESSAGE = 'Önizleme için hataları düzeltin.';
export const REMAINDER_NOTE = 'Bölünemeyen kuruş farkı son taksitte.';
/** Girdi değişikliğinden sonra önizleme bu kadar bekleyip istenir (plan 0011 R7). */
export const PREVIEW_DEBOUNCE_MS = 250;
const DATE_REQUIRED_MESSAGE = 'Kazanma tarihi zorunludur.';
export const PREVIEW_ERROR_MESSAGE = 'Önizleme alınamadı.';
/** Eşit taksite geçildiğinde önerilen taksit sayısı (mockup #kazan-esit-taksit). */
const DEFAULT_INSTALLMENTS = '3';
/** Aylık tekrarlının varsayılan ay sayısı (spec 0032 Req 3). */
const DEFAULT_MONTHS = '12';
/** Aylık tekrarlıda girdi hatalıyken önizlemenin yerinde (spec 0032 Req 7, mockup #kazan-aylik-tekrarli-hata). */
export const RECURRING_INVALID_MESSAGE = 'Hataları düzeltince önizleme görünür.';

/**
 * Şablon radyo grubunun seçimi: süresiz aylık tekrarlı ayrı bir seçenek değil, "Aylık tekrarlı"nın
 * Süre alt seçimidir (spec 0033 Req 1); isteğin şablonu seçim ve Süre'den türetilir (`template`).
 */
type TemplateChoice = Exclude<WinTemplate, 'recurring_open_ended'>;

const TEMPLATES: readonly { value: TemplateChoice; label: string }[] = [
  { value: 'one_time', label: 'Tek seferlik' },
  { value: 'equal_installments', label: 'Eşit aylık taksit' },
  { value: 'recurring', label: 'Aylık tekrarlı' },
  { value: 'manual', label: 'Elle' },
];

/** Adım 2'de alan altında gösterilen hatalar (tarih alanı adım 1'dedir). */
const STEP2_FIELDS: readonly WinField[] = ['template', 'installments', 'startPeriod'];
/** Şablona göre adım 2'nin alanları: yalnız seçili şablonun hataları kaydı durdurur. */
const TEMPLATE_FIELDS: Record<WinTemplate, readonly WinField[]> = {
  one_time: ['template', 'startPeriod'],
  equal_installments: STEP2_FIELDS,
  recurring: STEP2_FIELDS,
  // Süresizde ay sayısı yok (spec 0033 Req 1, 10): sunucu `installments`'ı dikkate almaz.
  recurring_open_ended: ['template', 'startPeriod'],
  manual: ['template', 'lines'],
};

/** Aylık tekrarlıda Süre alt seçimi (spec 0033 Req 1); Bitişli 0032'nin aylık tekrarlısıdır. */
const DURATIONS: readonly { openEnded: boolean; label: string }[] = [
  { openEnded: false, label: 'Bitişli' },
  { openEnded: true, label: 'Süresiz' },
];

/** Elle şablonda en çok satır (spec 0032 Req 4). */
export const MAX_MANUAL_LINES = 24;
/** Elle satır dönemi kazanma ayından en çok bu kadar ay ileri (Req 5). */
const MANUAL_HORIZON_MONTHS = 23;
export const MANUAL_LIMIT_MESSAGE = 'En fazla 24 satır eklenebilir.';
export const MANUAL_SORT_NOTE = 'Kaydedilince satırlar dönem sırasına dizilir.';

/** Elle şablonun bir satırı; `key` satırın kimliği (silmede ve hata eşlemesinde sıradan bağımsız). */
interface ManualRow {
  key: number;
  period: string;
  amount: string;
}
type LinePart = 'period' | 'amount';

/** Ay dönemine takvim ayı ekler (`YYYY-AA`); tutar değil, yalnız dönem işi. Geçersizse undefined. */
function addMonths(period: string, months: number): string | undefined {
  const match = /^(\d{4})-(\d{2})$/.exec(period);
  if (match === null) return undefined;
  const index = Number(match[1]) * 12 + Number(match[2]) - 1 + months;
  return `${String(Math.floor(index / 12)).padStart(4, '0')}-${String((index % 12) + 1).padStart(2, '0')}`;
}

/**
 * "Satır ekle"nin önerdiği dönem: önceki satırın sonraki ayı; önceki boşsa ya da sonraki ay kazanma
 * ayından 23 aydan fazla ileriyse boş (Req 4).
 */
function suggestedPeriod(previous: string, winMonth: string): string {
  const next = addMonths(previous, 1);
  if (next === undefined) return '';
  const limit = addMonths(winMonth, MANUAL_HORIZON_MONTHS);
  return limit !== undefined && next > limit ? '' : next;
}

const ZERO = /^-?0+(\.0+)?$/;

/**
 * "Satır ekle"nin önerdiği tutar: son sunucu önizlemesinin kalanı (sözleşme − toplam) pozitifse
 * form biçiminde ("500.000,20"), değilse boş. Önyüz çıkarma yapmaz (plan R1, yasak 7).
 */
function suggestedAmount(difference: string | undefined): string {
  if (typeof difference !== 'string' || difference.startsWith('-') || ZERO.test(difference)) {
    return '';
  }
  return toAmountInput(difference);
}

/**
 * Toplam özetinin son satırı: işaretli `difference` dizesinden (işaret dize olarak atılır). Satır hatası
 * varken fark 0 olsa da "· toplam eşit" onayı verilmez (mockup `#kazan-elle-hata`; review round 1 L-4).
 */
function differenceTerm(
  difference: string,
  linesValid: boolean,
): { term: string; value: string; equal: boolean } {
  if (ZERO.test(difference)) {
    return { term: 'Kalan', value: linesValid ? '₺0,00 · toplam eşit' : '₺0,00', equal: true };
  }
  if (difference.startsWith('-')) {
    return { term: 'Fazla', value: formatAmountFull(difference.slice(1)), equal: false };
  }
  return { term: 'Kalan', value: formatAmountFull(difference), equal: false };
}

/** `key`: önizlemenin istendiği girdiler (`paramsKey`); kayıt yalnız güncel önizlemeyle yapılır. */
export type PreviewState =
  | { status: 'none' }
  | { status: 'ready'; preview: AllocationPreview; key: string }
  | { status: 'error' };

export type Alert =
  | { kind: 'none' }
  | { kind: 'error' }
  | { kind: 'conflict' }
  | { kind: 'other'; messages: string[] };

type Busy = 'none' | 'continuing' | 'saving';

/**
 * Dağıtım sınırlarının çapası: kazanmada kazanma ayı, teklifsiz işte sözleşme ayı (spec 0036 Req 4–5).
 * Yalnız metin; sınırların son sözü sunucuda.
 */
export interface AllocationAnchor {
  /** Başlangıç dönemi ipucunun başı: "Kazanma ayı (Aralık 2026) ile …". */
  label: string;
  /** Elle şablon ipucunun içi: "Dönem kazanma ayı (…) ile …". */
  inline: string;
}
export const WIN_ANCHOR: AllocationAnchor = { label: 'Kazanma ayı', inline: 'kazanma ayı' };
export const CONTRACT_ANCHOR: AllocationAnchor = { label: 'Sözleşme ayı', inline: 'sözleşme ayı' };

/** Adım 2'nin dağıtım girdileri (tarih ve tutar gibi adım 1 girdileri `base`'dedir). */
export type AllocationFields = Omit<WinParams, 'date'>;

/** Önizleme ve kayıt yanıtı: alan anahtarları sihirbazın alanlarıdır (adım 1 alanları dahil). */
export type AllocationOutcome<T = AllocationPreview> =
  | { kind: 'ok'; data: T }
  | { kind: 'invalid'; fields: Partial<Record<string, string[]>>; other: string[] }
  | { kind: 'conflict' }
  | { kind: 'error' };

/** Adım 2'nin alanı mı (şablon, taksit, başlangıç dönemi, elle satırlar)? Diğerleri adım 1'in. */
function isStepTwoField(key: string): boolean {
  return (
    (STEP2_FIELDS as readonly string[]).includes(key) || key === 'lines' || key.startsWith('lines[')
  );
}

/** Alan haritasından adım 2'nin alanları; adım 1 alanlarının mesajları sırasıyla ayrı döner. */
function splitFields(fields: Partial<Record<string, string[]>>): {
  stepTwo: WinFieldErrors;
  stepOne: string[];
} {
  const stepTwo: Partial<Record<string, string[]>> = {};
  const stepOne: string[] = [];
  for (const [key, messages] of Object.entries(fields)) {
    if (messages === undefined) continue;
    if (isStepTwoField(key)) stepTwo[key] = messages;
    else stepOne.push(...messages);
  }
  return { stepTwo: stepTwo, stepOne };
}

/** Alan açıklaması: hata ya da ipucu metni ve alanın erişilebilirlik öznitelikleri. */
export function describeField(
  fieldId: string,
  fieldErrors: string[] | undefined,
  hint: string | undefined,
  saving: boolean,
): FieldDescription {
  const invalid = fieldErrors !== undefined;
  const noteId = `${fieldId}-${invalid ? 'err' : 'hint'}`;
  const text: ReactNode = invalid ? (
    <div className="cs-err" id={noteId}>
      {fieldErrors.join(' ')}
    </div>
  ) : hint !== undefined ? (
    <div className="cs-hint" id={noteId}>
      {hint}
    </div>
  ) : null;
  return {
    text,
    attrs: {
      id: fieldId,
      disabled: saving,
      className: invalid ? 'is-invalid' : undefined,
      'aria-invalid': invalid ? true : undefined,
      'aria-describedby': invalid || hint !== undefined ? noteId : undefined,
    },
  };
}

interface AllocationStepOptions<B extends { date: string }> {
  /** Sihirbazın `useId` kimliği: alan kimlikleri `${id}-installments` vb. */
  id: string;
  step: 1 | 2;
  saving: boolean;
  /** Adım 1 girdileri (tarih; teklifsiz işte tutar): önizleme ve kayıt isteğine eklenir. */
  base: B;
  /** Önizleme isteği (kazanma: teklif ucu; yeni iş: `previewDirectJob`) — spec 0036 plan R4. */
  request: (params: B & AllocationFields) => Promise<AllocationOutcome>;
  anchor: AllocationAnchor;
  /** Aylık tekrarlıda aylık bedel (biçimlenmiş); güncel önizleme varsa o verilir. */
  monthly: (current: AllocationPreview | undefined) => string;
  /** Bilgi kutusunda aylık bedelin kaynağı: "teklifin geçerli tutarı (R1)" / "girilen tutar". */
  monthlySource: string;
  onAlert: Dispatch<SetStateAction<Alert>>;
}

/**
 * Adım 2 — dağıtım şablonu, parametreler, elle satırlar ve sunucu önizlemesi: kazanma sihirbazı ve
 * yeni iş sihirbazının ortak durumu (spec 0036 plan R4). Önyüz tutarla hesap yapmaz; satırlar,
 * toplam ve sözleşme tutarı sunucudan (yasak 7).
 */
export function useAllocationStep<B extends { date: string }>({
  id,
  step,
  saving,
  base,
  request,
  anchor,
  monthly,
  monthlySource,
  onAlert,
}: AllocationStepOptions<B>) {
  type Params = B & AllocationFields;
  const { date } = base;
  const [choice, setChoice] = useState<TemplateChoice>('one_time');
  // Aylık tekrarlının Süre seçimi; varsayılan Bitişli, şablon değişse de korunur (spec 0033 Req 1).
  const [openEnded, setOpenEnded] = useState(false);
  const [installments, setInstallments] = useState(DEFAULT_INSTALLMENTS);
  // Aylık tekrarlının ay sayısı eşit taksitten ayrı tutulur: şablon değişince girdiler korunur (Req 8).
  const [months, setMonths] = useState(DEFAULT_MONTHS);
  // null: başlangıç dönemi kazanma tarihinin ayını izler; kullanıcı seçince seçimi korunur (Req 5).
  const [chosenPeriod, setChosenPeriod] = useState<string | null>(null);
  // Elle şablonun satırları: şablon ilk seçilince bir satırla açılır (Req 4); şablon değişse de korunur.
  const [rows, setRows] = useState<readonly ManualRow[] | null>(null);
  // Satır alanı hatası, kullanıcı alanı değiştirince ya da kayıt denenince görünür.
  const [touched, setTouched] = useState<ReadonlySet<string>>(() => new Set());
  const [saveAttempted, setSaveAttempted] = useState(false);
  /** Adım 2 alanlarının hataları (adım 1 alanları sihirbazın kendisindedir). */
  const [errors, setErrors] = useState<WinFieldErrors>({});
  /** `errors` içindeki `lines[i]` anahtarlarının satırları: i. öğe, istekteki i. satırın `key`'i. */
  const [errorRows, setErrorRows] = useState<readonly number[]>([]);
  const [preview, setPreview] = useState<PreviewState>({ status: 'none' });
  const [pending, setPending] = useState(false);
  const installmentsRef = useRef<HTMLInputElement>(null);
  const periodRef = useRef<HTMLInputElement>(null);
  const nextRowKey = useRef(1);
  /** Satır ekleyip silince odaklanacak satır (dönem alanı; Accessibility). */
  const focusRow = useRef<number | null>(null);
  /** Son önizleme isteğinin sırası: eski yanıtlar atılır (plan 0011 R7). */
  const sequence = useRef(0);
  /** Son istenen önizlemenin girdileri; aynı girdiler yeniden istenmez. */
  const requestedKey = useRef<string | null>(null);

  // İsteğin şablonu: "Aylık tekrarlı" + Süre: Süresiz → süresiz aylık tekrarlı (spec 0033 Req 1).
  const template: WinTemplate =
    choice === 'recurring' && openEnded ? 'recurring_open_ended' : choice;
  // Dönem, tarihin ilk yedi karakteri (YYYY-AA); tutar hesabı değil, yalnız varsayılan seçim.
  const startPeriod = chosenPeriod ?? date.slice(0, 7);
  const manual = template === 'manual';
  const manualRows = rows ?? [];
  const params: Params = {
    ...base,
    template,
    // Elle şablonda başlangıç dönemi yok; satırlar yazıldığı gibi gider (sunucu ayrıştırır).
    ...(manual
      ? { lines: manualRows.map(({ period, amount }) => ({ period, amount })) }
      : { startPeriod }),
    ...(template === 'equal_installments' && installments.trim() !== ''
      ? { installments: Number(installments) }
      : {}),
    // Aylık tekrarlıda `installments` ay sayısıdır (spec 0032 plan R5); süresizde gönderilmez.
    ...(template === 'recurring' && months.trim() !== '' ? { installments: Number(months) } : {}),
  };
  const paramsKey = JSON.stringify(params);
  const rowKeys = manual ? manualRows.map((row) => row.key).join(',') : '';

  function lineErrors(key: number, part: LinePart): string[] | undefined {
    const index = errorRows.indexOf(key);
    return index < 0 ? undefined : errors[`lines[${index}].${part}`];
  }
  const lineFieldId = (key: number, part: LinePart) => `${id}-line-${key}-${part}`;
  /** İlk hatalı satır alanının kimliği (satır sırasıyla, önce dönem). */
  function firstInvalidLine(): string | undefined {
    for (const row of manualRows) {
      for (const part of ['period', 'amount'] as const) {
        if (lineErrors(row.key, part) !== undefined) return lineFieldId(row.key, part);
      }
    }
    return undefined;
  }
  const invalid =
    TEMPLATE_FIELDS[template].some((field) => errors[field] !== undefined) ||
    (manual && firstInvalidLine() !== undefined);
  // Kullanıcının onayladığı plan ekrandaki plandır (Req 6): önizleme bu girdilerle gelmiş olmalı,
  // yolda yeni bir istek olmamalı (review round 1 F-1).
  const previewCurrent = preview.status === 'ready' && preview.key === paramsKey && !pending;

  useLayoutEffect(() => {
    // Satır eklenince yeni satırın, silinince bir öncekinin dönem alanına (commit içinde).
    if (focusRow.current === null) return;
    const key = focusRow.current;
    focusRow.current = null;
    document.getElementById(`${id}-line-${key}-period`)?.focus();
  }, [rows, id]);

  const loadPreview = useCallback(
    async (next: Params): Promise<AllocationOutcome | undefined> => {
      sequence.current += 1;
      const mine = sequence.current;
      requestedKey.current = JSON.stringify(next);
      const outcome = await request(next);
      // Bu arada yeni bir istek başladıysa (ya da girdiler değiştiyse) yanıt atılır.
      if (mine !== sequence.current) return undefined;
      return outcome;
    },
    [request],
  );

  /**
   * Adım 2'deki önizleme yanıtı: tablo, alan hataları, çakışma ya da bağlantı hatası. `rowKeys`:
   * isteğin elle satırlarının kimlikleri (virgüllü), satır hatalarını satırlara bağlar. Adım 1
   * alanlarının (tarih, tutar) mesajları alanların üstünde söylenir.
   */
  const applyPreview = useCallback(
    (outcome: AllocationOutcome, key: string, rowKeys: string) => {
      setPending(false);
      const keys = rowKeys === '' ? [] : rowKeys.split(',').map(Number);
      if (outcome.kind === 'ok') {
        // Elle şablonda satır hataları 200 yanıtında gelir (plan R3); diğerlerinde yoktur.
        const { fields, other } = winErrors(outcome.data.errors ?? {});
        const { stepTwo, stepOne } = splitFields(fields);
        const messages = [...stepOne, ...other];
        setErrors(stepTwo);
        setErrorRows(keys);
        setPreview({ status: 'ready', preview: outcome.data, key });
        onAlert((current) =>
          messages.length > 0
            ? { kind: 'other', messages }
            : current.kind === 'other'
              ? { kind: 'none' }
              : current,
        );
        return;
      }
      if (outcome.kind === 'invalid') {
        const { stepTwo, stepOne } = splitFields(outcome.fields);
        const other = [...stepOne, ...outcome.other];
        setErrors(stepTwo);
        setErrorRows(keys);
        setPreview({ status: 'none' });
        onAlert(other.length > 0 ? { kind: 'other', messages: other } : { kind: 'none' });
        return;
      }
      if (outcome.kind === 'conflict') {
        onAlert({ kind: 'conflict' });
        return;
      }
      setPreview({ status: 'error' });
    },
    [onAlert],
  );

  useEffect(() => {
    // Adım 2'de girdiler değişince önizleme PREVIEW_DEBOUNCE_MS sonra yeniden istenir; arada
    // dönen eski yanıtlar atılır (son istek kazanır).
    if (step !== 2 || saving || paramsKey === requestedKey.current) return;
    sequence.current += 1;
    requestedKey.current = null;
    const next = JSON.parse(paramsKey) as Params;
    const timer = setTimeout(() => {
      setPending(true);
      void loadPreview(next).then((outcome) => {
        if (outcome !== undefined) applyPreview(outcome, paramsKey, rowKeys);
      });
    }, PREVIEW_DEBOUNCE_MS);
    return () => {
      clearTimeout(timer);
    };
  }, [step, saving, paramsKey, rowKeys, loadPreview, applyPreview]);

  function retryPreview() {
    setPending(true);
    const key = paramsKey;
    const keys = rowKeys;
    void loadPreview(params).then((outcome) => {
      if (outcome !== undefined) applyPreview(outcome, key, keys);
    });
  }

  /** Adım 1 alanı reddedildi ("Devam"): adım 2 alanlarının hataları tutulur, önizleme yok. */
  function rejectStepOne(fields: Partial<Record<string, string[]>>) {
    setErrors(splitFields(fields).stepTwo);
    setErrorRows([]);
    setPreview({ status: 'none' });
  }

  /**
   * Kayıt denenebilir mi? Elle şablonda deneme tüm satır hatalarını ve toplam uyarısını açar; hata
   * varken istek gitmez, odak ilk hatalı alana (Req 6). Önizleme ekrandaki girdilerle gelmiş olmalı.
   */
  function readyToSave(): boolean {
    if (manual) {
      setSaveAttempted(true);
      const invalidLine = firstInvalidLine();
      if (invalidLine !== undefined) {
        document.getElementById(invalidLine)?.focus();
        return false;
      }
    }
    return !invalid && previewCurrent;
  }

  /**
   * Kayıt 400 ile reddedildi: adım 2 hataları alanların altında. `stepOne`: adım 1 alanı da hatalı,
   * sihirbaz oraya döner. Dönüş: odaklanacak adım 2 alanı (yoksa null).
   */
  function rejectSave(fields: Partial<Record<string, string[]>>, stepOne: boolean): string | null {
    setErrors(splitFields(fields).stepTwo);
    setErrorRows(manualRows.map((row) => row.key));
    if (stepOne) return null;
    if (manual) {
      // Elle şablonda satır tablosu ve toplam özeti yerinde kalır; ilk hatalı satır alanına odak.
      const index = manualRows.findIndex(
        (_row, i) =>
          fields[`lines[${i}].period`] !== undefined || fields[`lines[${i}].amount`] !== undefined,
      );
      const row = manualRows[index];
      return row === undefined
        ? null
        : lineFieldId(
            row.key,
            fields[`lines[${index}].period`] !== undefined ? 'period' : 'amount',
          );
    }
    setPreview({ status: 'none' });
    return STEP2_FIELDS.find((field) => fields[field] !== undefined) ?? null;
  }

  /** Adım 1'de boş tarih: önceki adım 2 hataları silinir (istek gitmez). */
  function clearErrors() {
    setErrors({});
  }

  /** Hatadan sonra odaklanacak adım 2 alanı (taksit, başlangıç dönemi ya da elle satır alanı). */
  const fieldElement = useCallback((field: string): HTMLElement | null => {
    if (field === 'installments') return installmentsRef.current;
    if (field === 'startPeriod') return periodRef.current;
    return document.getElementById(field);
  }, []);

  function addRow() {
    const last = manualRows.at(-1);
    if (last === undefined || manualRows.length >= MAX_MANUAL_LINES) return;
    const key = nextRowKey.current;
    nextRowKey.current += 1;
    focusRow.current = key;
    setRows([
      ...manualRows,
      {
        key,
        period: suggestedPeriod(last.period, date.slice(0, 7)),
        // Öneri yalnız güncel önizlemenin kalanıdır; girdi değişip önizleme gelmediyse boş (review round 1 L-3).
        amount: previewCurrent ? suggestedAmount(preview.preview.difference) : '',
      },
    ]);
  }

  function deleteRow(key: number) {
    if (manualRows.length <= 1) return;
    const index = manualRows.findIndex((row) => row.key === key);
    const remaining = manualRows.filter((row) => row.key !== key);
    focusRow.current = (remaining[Math.max(0, index - 1)] ?? remaining[0])?.key ?? null;
    setRows(remaining);
  }

  function editRow(key: number, part: LinePart, value: string) {
    setRows((current) =>
      current === null
        ? current
        : current.map((row) => (row.key === key ? { ...row, [part]: value } : row)),
    );
    setTouched((current) => new Set(current).add(`${key}.${part}`));
  }

  /** Satır alanı: etiket kimliği, hata metni ve erişilebilirlik öznitelikleri. */
  function lineField(key: number, part: LinePart) {
    const fieldId = lineFieldId(key, part);
    const messages = lineErrors(key, part);
    const shown = messages !== undefined && (saveAttempted || touched.has(`${key}.${part}`));
    const errorId = `${fieldId}-err`;
    return {
      text: shown ? (
        <span className="cs-err" id={errorId}>
          {messages.join(' ')}
        </span>
      ) : null,
      invalid: shown,
      attrs: {
        id: fieldId,
        disabled: saving,
        'aria-invalid': shown ? true : undefined,
        'aria-describedby': shown ? errorId : undefined,
      },
    };
  }

  const anchorMonth = date.slice(0, 7);
  const linesFull = manualRows.length >= MAX_MANUAL_LINES;
  const limitId = `${id}-lines-limit`;
  const summary =
    preview.status === 'ready' && typeof preview.preview.difference === 'string'
      ? differenceTerm(preview.preview.difference, firstInvalidLine() === undefined)
      : undefined;
  const manualContent = manual ? (
    <>
      <div className="cs-hint">
        Her satıra bir dönem ve kuruşlu tutar girin. Dönem {anchor.inline} (
        {formatPeriod(anchorMonth)}) ile en fazla 23 ay ilerisi; her dönem bir kez. En fazla 24
        satır.
      </div>
      <div className="qt-prev-wrap">
        <table className="qt-man">
          <caption>Gelir planı satırları</caption>
          <thead>
            <tr>
              <th scope="col" className="qt-man-period">
                Dönem
              </th>
              <th scope="col">Tutar</th>
              <th scope="col">
                <span className="cs-sr">İşlem</span>
              </th>
            </tr>
          </thead>
          <tbody>
            {manualRows.map((row, index) => {
              const n = index + 1;
              const period = lineField(row.key, 'period');
              const amount = lineField(row.key, 'amount');
              return (
                <tr key={row.key}>
                  <td>
                    <label className="cs-sr" htmlFor={period.attrs.id}>
                      {n}. satır dönemi
                    </label>
                    <input
                      type="month"
                      {...period.attrs}
                      className={period.invalid ? 'is-invalid' : undefined}
                      value={row.period}
                      onChange={(event) => {
                        editRow(row.key, 'period', event.target.value);
                      }}
                    />
                    {period.text}
                  </td>
                  <td>
                    <label className="cs-sr" htmlFor={amount.attrs.id}>
                      {n}. satır tutarı
                    </label>
                    <input
                      type="text"
                      inputMode="decimal"
                      autoComplete="off"
                      {...amount.attrs}
                      className={amount.invalid ? 'num is-invalid' : 'num'}
                      value={row.amount}
                      onChange={(event) => {
                        editRow(row.key, 'amount', event.target.value);
                      }}
                    />
                    {amount.text}
                  </td>
                  <td>
                    <button
                      className="sk-btn"
                      type="button"
                      aria-label={`${n}. satırı sil`}
                      disabled={saving || manualRows.length <= 1}
                      onClick={() => {
                        deleteRow(row.key);
                      }}
                    >
                      Sil
                    </button>
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
      <div className="qt-man-add">
        <button
          className="sk-btn"
          type="button"
          disabled={saving || linesFull}
          aria-describedby={linesFull ? limitId : undefined}
          onClick={addRow}
        >
          Satır ekle
        </button>
        {linesFull && (
          <span className="cs-hint" id={limitId}>
            {MANUAL_LIMIT_MESSAGE}
          </span>
        )}
      </div>
      {/* Toplam özeti sunucunun önizlemesinden (toplam, sözleşme, fark); önyüz toplamaz (yasak 7). */}
      <dl className="qt-sum" aria-live="polite" aria-busy={pending}>
        {preview.status === 'ready' && summary !== undefined && (
          <>
            <dt>Satır toplamı</dt>
            <dd>{formatAmountFull(preview.preview.total)}</dd>
            <dt>Sözleşme tutarı</dt>
            <dd>{formatAmountFull(preview.preview.contractAmount)}</dd>
            <dt>{summary.term}</dt>
            <dd className={summary.equal ? 'is-ok' : 'is-off'}>{summary.value}</dd>
          </>
        )}
      </dl>
      {saveAttempted && errors.lines !== undefined && (
        <div className="cs-alert cs-alert-danger" role="alert">
          {errors.lines.map((message) => (
            <span key={message}>{message}</span>
          ))}
        </div>
      )}
      {preview.status === 'error' && (
        <PreviewError pending={pending} saving={saving} onRetry={retryPreview} />
      )}
      <p className="cs-note">{MANUAL_SORT_NOTE}</p>
    </>
  ) : null;

  const describe = (field: WinField, hint?: string) =>
    describeField(`${id}-${field}`, errors[field], hint, saving);

  const content = (
    <StepTwo
      name={`${id}-template`}
      durationName={`${id}-duration`}
      template={choice}
      openEnded={openEnded}
      installments={choice === 'recurring' ? months : installments}
      monthly={monthly(
        preview.status === 'ready' && preview.key === paramsKey ? preview.preview : undefined,
      )}
      monthlySource={monthlySource}
      startPeriod={startPeriod}
      installmentsRef={installmentsRef}
      periodRef={periodRef}
      installmentsField={describe('installments')}
      periodField={describe(
        'startPeriod',
        `${anchor.label} (${formatPeriod(date.slice(0, 7))}) ile en fazla 12 ay ilerisi.`,
      )}
      templateErrors={errors.template}
      saving={saving}
      invalid={invalid}
      preview={preview}
      pending={pending}
      manualContent={manualContent}
      onTemplate={(next) => {
        setChoice(next);
        if (next === 'equal_installments' && installments.trim() === '') {
          setInstallments(DEFAULT_INSTALLMENTS);
        }
        // Elle şablon ilk seçilince bir satırla açılır: dönemi çapa ayı, tutarı boş (Req 4).
        if (next === 'manual' && rows === null) {
          setRows([{ key: 0, period: date.slice(0, 7), amount: '' }]);
        }
      }}
      onOpenEnded={setOpenEnded}
      onInstallments={choice === 'recurring' ? setMonths : setInstallments}
      onPeriod={setChosenPeriod}
      onRetry={retryPreview}
    />
  );

  return {
    params,
    paramsKey,
    rowKeys,
    errors,
    content,
    loadPreview,
    applyPreview,
    rejectStepOne,
    readyToSave,
    rejectSave,
    clearErrors,
    fieldElement,
    /** Kayıt düğmesinin `aria-disabled`'ı: hata ya da güncel olmayan önizleme. */
    blocked: invalid || !previewCurrent,
  };
}

interface WinWizardProps {
  quote: Quote;
  /** İptal, kapatma ya da Esc: hiçbir şey yazılmaz (Req 10). */
  onCancel: () => void;
  onDone: (quote: Quote) => void;
  /** "Teklifi yeniden aç": sihirbaz kapanır, teklif sunucudan yeniden yüklenir. */
  onReload: () => void;
}

export function WinWizard({ quote, onCancel, onDone, onReload }: WinWizardProps) {
  const [step, setStep] = useState<1 | 2>(1);
  const [date, setDate] = useState(() => todayInOrganization());
  const [dateErrors, setDateErrors] = useState<string[] | undefined>(undefined);
  const [alert, setAlert] = useState<Alert>({ kind: 'none' });
  const [busy, setBusy] = useState<Busy>('none');
  const id = useId();
  const dialogRef = useRef<HTMLDivElement>(null);
  const headingRef = useRef<HTMLHeadingElement>(null);
  const alertRef = useRef<HTMLDivElement>(null);
  const dateRef = useRef<HTMLInputElement>(null);
  /** Hatadan sonra odaklanacak alan: sihirbaz alanı ya da (elle satırında) alanın kimliği. */
  const pendingFocus = useRef<string | null>(null);
  const saving = busy === 'saving';
  const conflict = alert.kind === 'conflict';
  const quoteId = quote.id;
  const request = useCallback((params: WinParams) => previewWin(quoteId, params), [quoteId]);
  const plan = useAllocationStep({
    id,
    step,
    saving,
    base: { date },
    request,
    anchor: WIN_ANCHOR,
    monthly: () => formatAmountFull(quote.amount),
    monthlySource: `teklifin geçerli tutarı (${quote.currentRevision})`,
    onAlert: setAlert,
  });
  const { fieldElement } = plan;

  // Açılışta ve adım değişince odak adım başlığına (commit içinde; Known traps, React 19).
  useLayoutEffect(() => {
    headingRef.current?.focus();
  }, [step]);

  useEffect(() => {
    // Hata yanıtından sonra ilk hatalı alana odak (alanlar yeniden etkinleştikten sonra).
    if (busy !== 'none' || pendingFocus.current === null) return;
    const field = pendingFocus.current;
    pendingFocus.current = null;
    const input = field === 'date' ? dateRef.current : fieldElement(field);
    input?.focus();
  }, [busy, dateErrors, plan.errors, step, fieldElement]);

  useEffect(() => {
    // Hata ya da çakışmada odak uyarıya: pasifleşen düğmeden body'ye düşmez, Esc/Tab çalışır.
    if (busy === 'none' && (alert.kind === 'error' || alert.kind === 'conflict')) {
      alertRef.current?.focus();
    }
  }, [busy, alert]);

  async function handleContinue() {
    if (busy !== 'none') return;
    if (date === '') {
      // Boş tarih sorguya yazılamaz: istek gönderilmeden alan altında söylenir.
      setDateErrors([DATE_REQUIRED_MESSAGE]);
      plan.clearErrors();
      setAlert({ kind: 'none' });
      pendingFocus.current = 'date';
      return;
    }
    setBusy('continuing');
    setAlert({ kind: 'none' });
    // "Devam" önizlemeyi girdilerle (ilk geçişte varsayılanlarla) ister: tarih kuralları sunucuda.
    const outcome = await plan.loadPreview(plan.params);
    setBusy('none');
    if (outcome === undefined) return;
    if (outcome.kind === 'invalid' && outcome.fields.date !== undefined) {
      setDateErrors(outcome.fields.date);
      plan.rejectStepOne(outcome.fields);
      setAlert(
        outcome.other.length > 0 ? { kind: 'other', messages: outcome.other } : { kind: 'none' },
      );
      pendingFocus.current = 'date';
      return;
    }
    if (outcome.kind === 'conflict') {
      setAlert({ kind: 'conflict' });
      return;
    }
    setDateErrors(undefined);
    plan.applyPreview(outcome, plan.paramsKey, plan.rowKeys);
    setStep(2);
  }

  async function handleWin() {
    if (busy !== 'none' || conflict) return;
    if (!plan.readyToSave()) return;
    // Odaklı düğme pasifleşince odak body'ye düşer; önce diyalog kabına taşınır.
    dialogRef.current?.focus();
    // Yolda önizleme isteği olamaz: `previewCurrent` `!pending` ister (review round 2 F-2).
    setBusy('saving');
    setAlert({ kind: 'none' });
    const outcome = await winQuote(quote.id, { ...plan.params, version: quote.version });
    if (outcome.kind === 'ok') {
      onDone(outcome.data);
      return;
    }
    setBusy('none');
    if (outcome.kind === 'invalid') {
      setDateErrors(outcome.fields.date);
      setAlert(
        outcome.other.length > 0 ? { kind: 'other', messages: outcome.other } : { kind: 'none' },
      );
      const stepOne = outcome.fields.date !== undefined;
      pendingFocus.current = plan.rejectSave(outcome.fields, stepOne);
      if (stepOne) {
        // Tarih adım 1'de: oraya dönülür, hata alanın altında (girdiler korunur).
        pendingFocus.current = 'date';
        setStep(1);
      }
      return;
    }
    setAlert({ kind: outcome.kind });
  }

  function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault();
    // Diyalog portalda ama React ağacında panel formunun içinde: gönderim panel formuna kabarmasın.
    event.stopPropagation();
    if (step === 1) void handleContinue();
    else void handleWin();
  }

  function onKeyDown(event: KeyboardEvent<HTMLDivElement>) {
    if (event.key === 'Escape') {
      // Panelin Esc'i çalışmaz: yalnız sihirbaz kapanır (hiçbir şey yazılmaz).
      event.stopPropagation();
      event.nativeEvent.stopImmediatePropagation();
      if (!saving) onCancel();
      return;
    }
    if (event.key !== 'Tab' || dialogRef.current === null) return;
    if (saving) {
      // Kaydedilirken alanlar pasif: odak diyalog kabında kalır, sayfaya çıkmaz.
      event.preventDefault();
      return;
    }
    trapTab(event, dialogRef.current);
  }

  const titleId = `${id}-title`;
  const stepId = `${id}-step`;
  const required = <span className="cs-req">(zorunlu)</span>;
  const alerts = (
    <>
      {alert.kind === 'error' && (
        <div ref={alertRef} className="cs-alert cs-alert-danger" role="alert" tabIndex={-1}>
          <span>{WIN_ERROR_MESSAGE}</span>
        </div>
      )}
      {alert.kind === 'conflict' && (
        <div ref={alertRef} className="cs-alert cs-alert-warning" role="alert" tabIndex={-1}>
          <span>{TRANSITION_CONFLICT_MESSAGE}</span>
          <button className="sk-btn" type="button" onClick={onReload}>
            Teklifi yeniden aç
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
    </>
  );

  return createPortal(
    <div className="qt-dialog-back">
      <div
        ref={dialogRef}
        className="qt-dialog qt-dialog-wide"
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        aria-busy={saving}
        tabIndex={-1}
        onKeyDown={onKeyDown}
      >
        <form noValidate onSubmit={handleSubmit}>
          <div className="qt-step" id={stepId}>
            Adım {step}/2
          </div>
          <h3 ref={headingRef} id={titleId} tabIndex={-1} aria-describedby={stepId}>
            Teklifi kazan · {quote.number}
          </h3>
          {step === 1 ? (
            <StepOne
              quote={quote}
              date={date}
              dateRef={dateRef}
              dateField={describeField(
                `${id}-date`,
                dateErrors,
                quote.sentDate !== undefined
                  ? `Bugün ya da ${formatDate(quote.sentDate)} ile bugün arası.`
                  : undefined,
                saving,
              )}
              required={required}
              onDate={setDate}
            />
          ) : (
            plan.content
          )}
          {alerts}
          {step === 2 && <p className="cs-note">{WIN_CONFIRM_MESSAGE}</p>}
          <div className="cs-actions">
            {step === 1 ? (
              <>
                <button
                  className="sk-btn sk-btn-primary"
                  type="submit"
                  disabled={busy !== 'none' || conflict}
                >
                  Devam
                </button>
                <button
                  className="sk-btn"
                  type="button"
                  disabled={busy !== 'none' || conflict}
                  onClick={onCancel}
                >
                  İptal
                </button>
              </>
            ) : (
              <>
                <button
                  className="sk-btn sk-btn-primary"
                  type="submit"
                  disabled={saving || conflict}
                  aria-disabled={plan.blocked ? true : undefined}
                >
                  {saving ? 'Kaydediliyor…' : 'Kazan ve iş aç'}
                </button>
                <button
                  className="sk-btn"
                  type="button"
                  disabled={saving || conflict}
                  onClick={() => {
                    // Adım 1'e dönülür; girdiler korunur.
                    setAlert((current) => (current.kind === 'other' ? { kind: 'none' } : current));
                    setStep(1);
                  }}
                >
                  Geri
                </button>
                <button
                  className="sk-btn"
                  type="button"
                  disabled={saving || conflict}
                  onClick={onCancel}
                >
                  İptal
                </button>
              </>
            )}
          </div>
        </form>
      </div>
    </div>,
    document.body,
  );
}

export interface FieldDescription {
  text: ReactNode;
  attrs: {
    id: string;
    disabled: boolean;
    className: string | undefined;
    'aria-invalid': boolean | undefined;
    'aria-describedby': string | undefined;
  };
}

/**
 * Adım 1 — Kazanma: müşteri, teklif tutarı (salt okunur; sözleşme tutarı 2. adımda şablona göre —
 * spec 0032 Req 1), REVİZYONDA uyarısı, kazanma tarihi.
 */
function StepOne({
  quote,
  date,
  dateRef,
  dateField,
  required,
  onDate,
}: {
  quote: Quote;
  date: string;
  dateRef: Ref<HTMLInputElement>;
  dateField: FieldDescription;
  required: ReactNode;
  onDate: (date: string) => void;
}) {
  const draft = quote.status === 'revised' ? quote.draftRevision?.revision : undefined;
  const current = quote.currentRevision;
  return (
    <>
      <dl className="cs-dl">
        <dt>Müşteri</dt>
        <dd>{quote.customerTitle}</dd>
        <dt>Teklif tutarı</dt>
        <dd>
          {/* Geçerli (son gönderilmiş) sürümün tutarı; değiştirilemez (0011 Req 3). Aylık tekrarlıda
              aylık bedeldir, sözleşme tutarını 2. adımda sunucu verir (spec 0032 Req 1–2). */}
          <span className="sk-amount">{formatAmountFull(quote.amount)}</span>
          <div className="qt-sub">
            Geçerli tutar ({current}
            {quote.sentDate !== undefined && `, gönderim ${formatDate(quote.sentDate)}`}). Sözleşme
            tutarı 2. adımda şablona göre gösterilir; aylık tekrarlıda bu tutar aylık bedeldir.
          </div>
        </dd>
      </dl>
      {draft !== undefined && (
        <div className="cs-alert cs-alert-warning" role="note">
          {`${draft} gönderilmedi; sözleşme tutarı ${genitive(current)} tutarıdır. Kazanınca ${draft} "gönderilmedi" olarak kalır.`}
        </div>
      )}
      <div className="fld">
        <label htmlFor={dateField.attrs.id}>Kazanma tarihi {required}</label>
        <input
          ref={dateRef}
          type="date"
          {...dateField.attrs}
          value={date}
          onChange={(event) => {
            onDate(event.target.value);
          }}
        />
        {dateField.text}
      </div>
    </>
  );
}

/**
 * Adım 2 — Gelir planı: şablon, taksit sayısı, başlangıç dönemi ve sunucunun önizlemesi. Kazanma ve
 * yeni iş sihirbazı paylaşır (`useAllocationStep`; spec 0036 plan R4).
 */
export function StepTwo({
  name,
  durationName,
  template,
  openEnded,
  installments,
  monthly,
  monthlySource,
  startPeriod,
  installmentsRef,
  periodRef,
  installmentsField,
  periodField,
  templateErrors,
  saving,
  invalid,
  preview,
  pending,
  onTemplate,
  onOpenEnded,
  onInstallments,
  onPeriod,
  onRetry,
  manualContent,
}: {
  name: string;
  /** Süre radyo grubunun adı (spec 0033 Req 1). */
  durationName: string;
  /** Radyo grubunun seçimi (süresiz, "Aylık tekrarlı" + `openEnded`). */
  template: TemplateChoice;
  /** Aylık tekrarlıda Süre: Süresiz. */
  openEnded: boolean;
  /** Eşit taksitte taksit, aylık tekrarlıda ay sayısı (girdi metni). */
  installments: string;
  /** Aylık tekrarlıda aylık bedel, biçimlenmiş (Req 2): teklifin geçerli tutarı ya da girilen tutar. */
  monthly: string;
  /** Bilgi kutusunda aylık bedelin kaynağı: "teklifin geçerli tutarı (R1)" / "girilen tutar". */
  monthlySource: string;
  startPeriod: string;
  installmentsRef: Ref<HTMLInputElement>;
  periodRef: Ref<HTMLInputElement>;
  installmentsField: FieldDescription;
  periodField: FieldDescription;
  templateErrors: string[] | undefined;
  saving: boolean;
  invalid: boolean;
  preview: PreviewState;
  pending: boolean;
  onTemplate: (template: TemplateChoice) => void;
  onOpenEnded: (openEnded: boolean) => void;
  onInstallments: (value: string) => void;
  onPeriod: (period: string) => void;
  onRetry: () => void;
  /** Elle şablonda satır tablosu ve toplam özeti: önizlemenin yerini tutar (Req 7). */
  manualContent: ReactNode;
}) {
  const equal = template === 'equal_installments';
  const recurring = template === 'recurring';
  // Süresiz: ay sayısı alanı DOM'dan (ve odak sırasından) kalkar (spec 0033 Req 1, Accessibility).
  const unbounded = recurring && openEnded;
  // Özet satırı gösterilen önizlemeyle tutarlı kalır: güncel aylık bedel yokken (yenileniyor) gösterilen
  // önizlemenin sunucu tutarı — kullanıcı metni yansıtılmaz (review 0036 round 3 L-1); kazanma hep dolu geçer.
  const firstLine = preview.status === 'ready' ? preview.preview.lines[0] : undefined;
  const shownMonthly =
    monthly !== '' || firstLine === undefined ? monthly : formatAmountFull(firstLine.amount);
  const period = (
    <div className="fld">
      <label htmlFor={periodField.attrs.id}>Başlangıç dönemi</label>
      <input
        ref={periodRef}
        type="month"
        {...periodField.attrs}
        value={startPeriod}
        onChange={(event) => {
          onPeriod(event.target.value);
        }}
      />
      {periodField.text}
    </div>
  );
  return (
    <>
      <fieldset className={templateErrors !== undefined ? 'qt-radio is-invalid' : 'qt-radio'}>
        <legend>Dağıtım şablonu</legend>
        {TEMPLATES.map((option) => (
          <label key={option.value}>
            <input
              type="radio"
              name={name}
              value={option.value}
              checked={template === option.value}
              disabled={saving}
              onChange={() => {
                onTemplate(option.value);
              }}
            />{' '}
            {option.label}
          </label>
        ))}
      </fieldset>
      {templateErrors !== undefined && <div className="cs-err">{templateErrors.join(' ')}</div>}
      {recurring && (
        <fieldset className="qt-radio-sub">
          <legend>Süre</legend>
          {DURATIONS.map((option) => (
            <label key={option.label}>
              <input
                type="radio"
                name={durationName}
                value={option.openEnded ? 'open_ended' : 'fixed'}
                checked={openEnded === option.openEnded}
                disabled={saving}
                onChange={() => {
                  onOpenEnded(option.openEnded);
                }}
              />{' '}
              {option.label}
            </label>
          ))}
        </fieldset>
      )}
      {template === 'manual' ? (
        manualContent
      ) : (
        <>
          {recurring && (
            <div className="qt-info">
              {/* Güncel önizleme yokken boş: tutar cümlesi yer tutucusuz (VERIFY 0036 V-4); kazanma hep dolu geçer. */}
              {monthly === '' ? (
                'Aylık bedel önizleme güncellenince gösterilir.'
              ) : (
                <>
                  Aylık bedel <b>{monthly}</b> — {monthlySource}.
                </>
              )}{' '}
              {unbounded
                ? 'Süresiz: her ay plana bir ay eklenir; sözleşme tutarı planlanan tutardır.'
                : 'Sözleşme tutarı = aylık bedel × ay sayısı.'}
            </div>
          )}
          {equal || (recurring && !unbounded) ? (
            <div className="qt-row2">
              <div className="fld">
                <label htmlFor={installmentsField.attrs.id}>
                  {recurring ? 'Ay sayısı' : 'Taksit sayısı'}{' '}
                  <span className="cs-req">{recurring ? '(2–24)' : '(2–12)'}</span>
                </label>
                <input
                  ref={installmentsRef}
                  type="number"
                  min={2}
                  max={recurring ? 24 : 12}
                  step={1}
                  inputMode="numeric"
                  {...installmentsField.attrs}
                  value={installments}
                  onChange={(event) => {
                    onInstallments(event.target.value);
                  }}
                />
                {installmentsField.text}
              </div>
              {period}
            </div>
          ) : (
            period
          )}
          {/* Toplamın canlı bölgesi her durumda DOM'da: hata/geçersizden dönüşte de duyurulur (F-6). */}
          <p className="cs-sr" aria-live="polite">
            {!invalid && preview.status === 'ready'
              ? `Toplam ${formatAmountFull(preview.preview.total)}`
              : ''}
          </p>
          {invalid && recurring ? (
            <div className="qt-prev-wrap">
              <table className="qt-prev">
                <caption>Gelir planı önizlemesi</caption>
                <thead>
                  <tr>
                    <th scope="col">Dönem</th>
                    <th scope="col" className="num">
                      Tutar
                    </th>
                  </tr>
                </thead>
                <tbody>
                  <tr>
                    <td colSpan={2} className="cs-muted">
                      {RECURRING_INVALID_MESSAGE}
                    </td>
                  </tr>
                </tbody>
              </table>
            </div>
          ) : invalid ? (
            <p className="cs-note">{PREVIEW_INVALID_MESSAGE}</p>
          ) : preview.status === 'ready' ? (
            <>
              <div className="qt-prev-wrap" aria-busy={pending}>
                <table className="qt-prev">
                  <caption>Gelir planı önizlemesi</caption>
                  <thead>
                    <tr>
                      <th scope="col">Dönem</th>
                      <th scope="col" className="num">
                        Tutar
                      </th>
                    </tr>
                  </thead>
                  <tbody>
                    {preview.preview.lines.map((line) => (
                      <tr key={line.period}>
                        <td>
                          {formatPeriod(line.period)} <span className="qt-sub">{line.period}</span>
                        </td>
                        <td className="num">{formatAmountFull(line.amount)}</td>
                      </tr>
                    ))}
                  </tbody>
                  <tfoot>
                    {unbounded ? (
                      <tr>
                        {/* Ay sayısı sunucunun satırlarından; planlanan tutar sunucudan (yasak 7). */}
                        <th scope="row">{`Toplam · ilk ${preview.preview.lines.length} ay (planlanan)`}</th>
                        <td className="num">{formatAmountFull(preview.preview.contractAmount)}</td>
                      </tr>
                    ) : recurring ? (
                      <tr>
                        <th scope="row">Toplam · sözleşme tutarı</th>
                        <td className="num">{formatAmountFull(preview.preview.contractAmount)}</td>
                      </tr>
                    ) : (
                      <tr>
                        <th scope="row">Toplam</th>
                        <td className="num">{formatAmountFull(preview.preview.total)}</td>
                      </tr>
                    )}
                  </tfoot>
                </table>
              </div>
              {unbounded ? (
                <div className="qt-sub">
                  {/* Ay sayısı sunucunun satır sayısı, aylık bedel teklif tutarı, planlanan tutar
                  sunucudan: önyüz çarpmaz, toplamaz (yasak 7). */}
                  {`${preview.preview.lines.length} ay × ${shownMonthly} = ${formatAmountFull(preview.preview.contractAmount)} · sonra her ay +${shownMonthly}`}
                </div>
              ) : recurring ? (
                <div className="qt-sub">
                  {/* Ay sayısı önizlemenin istendiği girdiden, aylık bedel teklif tutarından, sözleşme
                  tutarı sunucudan: önyüz çarpmaz (yasak 7). */}
                  {`${previewMonths(preview.key)} ay × ${shownMonthly} = ${formatAmountFull(preview.preview.contractAmount)}`}
                </div>
              ) : (
                <div className="qt-sub">
                  Sözleşme tutarı {formatAmountFull(preview.preview.contractAmount)}
                  {/* Eşitlik sunucunun iki değerinin aynı olmasıdır; önyüz toplama yapmaz. */}
                  {preview.preview.total === preview.preview.contractAmount && ' · toplam eşit'}
                </div>
              )}
              {equal && <p className="cs-note">{REMAINDER_NOTE}</p>}
            </>
          ) : preview.status === 'error' ? (
            <PreviewError pending={pending} saving={saving} onRetry={onRetry} />
          ) : null}
        </>
      )}
    </>
  );
}

function PreviewError({
  pending,
  saving,
  onRetry,
}: {
  pending: boolean;
  saving: boolean;
  onRetry: () => void;
}) {
  return (
    <div className="qt-hist-error" aria-busy={pending}>
      <span>{PREVIEW_ERROR_MESSAGE}</span>
      <button
        className="sk-btn"
        type="button"
        aria-label="Önizlemeyi yeniden dene"
        disabled={saving}
        onClick={onRetry}
      >
        Yeniden dene
      </button>
    </div>
  );
}

/** Önizlemenin istendiği girdilerdeki ay sayısı (`PreviewState.key` = istek girdilerinin JSON'u). */
function previewMonths(key: string): string {
  const params = JSON.parse(key) as WinParams;
  return params.installments === undefined ? '' : String(params.installments);
}

interface WinActionProps {
  quote: Quote;
  /** Birincil düğme olarak çiz (GÖNDERİLDİ paneli; plan 0011 A-3). */
  primary?: boolean;
  /** Panel kaydederken ya da kaydedilmemiş değişiklik varken düğme pasif. */
  disabled?: boolean;
  describedBy?: string | undefined;
  /** Sihirbaz açılıp kapandı (açıkken panelin Esc'i çalışmaz). */
  onOpenChange?: (open: boolean) => void;
  onWon: (quote: Quote) => void;
  onReload: () => void;
}

/**
 * "Kazanıldı" düğmesi ve sihirbaz (GÖNDERİLDİ ve REVİZYONDA; yalnız Sahip ve Satış için çizilir —
 * yetkinin son sözü sunucuda). Sihirbaz kapanınca odak düğmeye döner.
 */
export function WinAction({
  quote,
  primary = false,
  disabled = false,
  describedBy,
  onOpenChange,
  onWon,
  onReload,
}: WinActionProps) {
  const [open, setOpen] = useState(false);
  const trigger = useRef<HTMLButtonElement>(null);
  const restoreFocus = useRef(false);

  useEffect(() => {
    onOpenChange?.(open);
  }, [open, onOpenChange]);

  useEffect(() => {
    if (open || !restoreFocus.current) return;
    restoreFocus.current = false;
    if (trigger.current?.isConnected === true) trigger.current.focus();
  }, [open]);

  if (quote.status !== 'sent' && quote.status !== 'revised') return null;
  return (
    <>
      <button
        ref={trigger}
        className={primary ? 'sk-btn sk-btn-primary' : 'sk-btn'}
        type="button"
        disabled={disabled}
        aria-describedby={describedBy}
        onClick={() => {
          setOpen(true);
        }}
      >
        Kazanıldı
      </button>
      {open && (
        <WinWizard
          quote={quote}
          onCancel={() => {
            restoreFocus.current = true;
            setOpen(false);
          }}
          onDone={(won) => {
            setOpen(false);
            onWon(won);
          }}
          onReload={() => {
            setOpen(false);
            onReload();
          }}
        />
      )}
    </>
  );
}
