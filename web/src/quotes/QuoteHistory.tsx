// Teklif paneli "Geçmiş" — spec 0007 Req 7–8 (mockup #teklif-gonderildi, #teklif-kapali). Olay
// kaydının görünen özeti: olay, kim, ne zaman. Kayıp/vazgeçme açıklaması burada hiç gösterilmez.
import type { QuoteEvent } from '../api/client';
import { formatDate, formatPeriod } from './formatAmount';
import { lossReasonLabel } from './QuoteTransitions';
import { useQuoteHistory } from './useQuotes';

const TIMESTAMP = new Intl.DateTimeFormat('tr-TR', {
  timeZone: 'Europe/Istanbul',
  year: 'numeric',
  month: '2-digit',
  day: '2-digit',
  hour: '2-digit',
  minute: '2-digit',
  hourCycle: 'h23',
});

/** UTC zaman damgası → kurumun saat diliminde "06.12.2026 16:02". */
export function formatTimestamp(iso: string): string {
  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) return iso;
  const part = (type: Intl.DateTimeFormatPartTypes) =>
    TIMESTAMP.formatToParts(date).find((p) => p.type === type)?.value ?? '';
  return `${part('day')}.${part('month')}.${part('year')} ${part('hour')}:${part('minute')}`;
}

/** "Oluşturuldu", "Gönderildi · 05.12.2026", "Kaybedildi · Fiyat", "Vazgeçildi · 02.12.2026", "R2 açıldı", "R2 gönderildi · 10.12.2026", "Kazanıldı · İŞ-001" (spec 0011 Req 12), "Müşteri onayladı · R1" (spec 0030). */
export function eventLabel(event: QuoteEvent): string {
  switch (event.type) {
    case 'created':
      return 'Oluşturuldu';
    case 'sent':
      return event.date === undefined ? 'Gönderildi' : `Gönderildi · ${formatDate(event.date)}`;
    case 'lost':
      return event.lossReason === undefined
        ? 'Kaybedildi'
        : `Kaybedildi · ${lossReasonLabel(event.lossReason)}`;
    case 'abandoned':
      return event.date === undefined ? 'Vazgeçildi' : `Vazgeçildi · ${formatDate(event.date)}`;
    case 'revision_opened':
      return `${event.revision ?? 'Revizyon'} açıldı`;
    case 'revision_sent':
      return event.date === undefined
        ? `${event.revision ?? 'Revizyon'} gönderildi`
        : `${event.revision ?? 'Revizyon'} gönderildi · ${formatDate(event.date)}`;
    case 'won':
      return event.jobNumber === undefined ? 'Kazanıldı' : `Kazanıldı · ${event.jobNumber}`;
    // Spec 0030: müşterinin bağlantıdan kararı; aktör "Müşteri bağlantısı" (sunucudan), ad yok.
    case 'customer_approved':
      return event.revision === undefined
        ? 'Müşteri onayladı'
        : `Müşteri onayladı · ${event.revision}`;
    case 'customer_rejected':
      return event.revision === undefined
        ? 'Müşteri reddetti'
        : `Müşteri reddetti · ${event.revision}`;
    // Spec 0031 Req 11: iş geçişi (gerekçe olayda yok).
    case 'job_completed':
      return event.jobNumber === undefined ? 'İş tamamlandı' : `İş tamamlandı · ${event.jobNumber}`;
    case 'job_cancelled':
      return event.jobNumber === undefined
        ? 'İş iptal edildi'
        : `İş iptal edildi · ${event.jobNumber}`;
    // Spec 0034 Req 7: süresiz işin sonlandırılması (son ay sunucudan).
    case 'job_ended':
      return event.endPeriod === undefined
        ? 'Sonlandırıldı'
        : `Sonlandırıldı · son ay ${formatPeriod(event.endPeriod)}`;
  }
}

interface QuoteHistoryProps {
  quoteId: string;
  /** Teklifin sürümü: geçişten sonra değişir, Geçmiş yeniden yüklenir. */
  version: number;
  /** İş geçişinden sonra artar: Geçmiş yeniden yüklenir (spec 0031 Req 11). */
  reloadKey?: number;
}

export function QuoteHistory({ quoteId, version, reloadKey = 0 }: QuoteHistoryProps) {
  const { state, retry } = useQuoteHistory(quoteId, version, reloadKey);
  return (
    <div className="qt-hist-block">
      <h4 className="sk-kpi-eyebrow qt-hist-title">Geçmiş</h4>
      {state.status === 'loading' && (
        <div aria-busy="true" aria-label="Geçmiş yükleniyor">
          <div className="sk-skeleton" data-testid="history-skeleton" />
        </div>
      )}
      {state.status === 'error' && (
        <div className="qt-hist-error">
          <span>Geçmiş yüklenemedi.</span>
          <button className="sk-btn" type="button" onClick={retry}>
            Yeniden dene
          </button>
        </div>
      )}
      {state.status === 'ready' && (
        <ul className="qt-hist" aria-label="Geçmiş">
          {state.events.map((event, index) => (
            <li key={`${event.occurredAt}-${String(index)}`}>
              {eventLabel(event)}
              <small>
                {event.userName} · {formatTimestamp(event.occurredAt)}
              </small>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
