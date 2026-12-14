// Panelin "Müşteri kararı" bölümü — spec 0030 Req 6, 8; mockup 0030 #panel-karar-bekleniyor · #panel-onaylandi ·
// #panel-reddedildi · #panel-reddedildi-gerekcesiz · #panel-goruntuleyici. Dört rol görür; yol gösterici metin yalnız
// teklifi kapatabilen rollere (Sahip, Satış) ve yalnız teklif GÖNDERİLDİ iken. Kararı kimse içeride düzenleyemez.
import { useEffect, useState } from 'react';
import { api, type Quote } from '../api/client';
import type { components } from '../api/schema';
import { formatTimestamp } from './QuoteHistory';

type Decisions = components['schemas']['QuoteCustomerDecisions'];
type Decision = components['schemas']['CustomerDecision'];

export const DECISION_HINT_APPROVED = 'Teklifi kapatmak için "Kazanıldı"yı kullanın.';
export const DECISION_HINT_REJECTED =
  'Pazarlık için "Revize et", kapatmak için "Kaybedildi"yi kullanın.';

type State = { status: 'loading' } | { status: 'error' } | { status: 'ready'; data: Decisions };

interface QuoteDecisionSectionProps {
  quote: Pick<Quote, 'id' | 'status' | 'currentRevision' | 'version'>;
  /** Sahip ve Satış: yol gösterici metni görür (Req 6). */
  canAct: boolean;
}

export function QuoteDecisionSection({ quote, canAct }: QuoteDecisionSectionProps) {
  const [state, setState] = useState<State>({ status: 'loading' });

  useEffect(() => {
    let active = true;
    api
      .GET('/api/quotes/{id}/customer-decisions', { params: { path: { id: quote.id } } })
      .then(({ data }) => {
        if (!active) return;
        // Beklenen biçimde olmayan yanıt da hata sayılır (Geçmiş ile aynı savunma).
        setState(Array.isArray(data?.decisions) ? { status: 'ready', data } : { status: 'error' });
      })
      .catch(() => {
        if (active) setState({ status: 'error' });
      });
    return () => {
      active = false;
    };
  }, [quote.id, quote.version]);

  // Yükleme sürerken ya da başarısızsa bölüm görünmez: spec 0030 bu bölüm için yükleniyor/hata durumu tanımlamaz
  // (mockup 0030 #panel-*); karar Geçmiş'te ve listede de görünür.
  if (state.status !== 'ready') return null;
  const { decisions, waitingRevision } = state.data;
  // Bağlantısı hiç oluşturulmamış ve kararı olmayan teklifte bölüm görünmez (Req 6).
  if (decisions.length === 0 && waitingRevision === undefined) return null;
  return (
    <div className="qt-hist-block" aria-label="Müşteri kararı">
      <h4 className="sk-kpi-eyebrow qt-hist-title">Müşteri kararı</h4>
      {waitingRevision !== undefined && (
        <dl className="cs-dl">
          <dt>Durum</dt>
          <dd>Bekleniyor · {waitingRevision}</dd>
        </dl>
      )}
      {decisions.map((decision) => (
        <DecisionDetails
          key={decision.revision}
          decision={decision}
          hint={canAct && quote.status === 'sent' && decision.revision === quote.currentRevision}
        />
      ))}
    </div>
  );
}

function DecisionDetails({ decision, hint }: { decision: Decision; hint: boolean }) {
  const approved = decision.kind === 'approved';
  return (
    <>
      <dl className="cs-dl">
        <dt>Karar</dt>
        <dd>
          <b>{approved ? 'Onayladı' : 'Reddetti'}</b> · {decision.revision}
        </dd>
        <dt>Tarih</dt>
        <dd>{formatTimestamp(decision.decidedAt)}</dd>
        <dt>{approved ? 'Onaylayan' : 'Reddeden'}</dt>
        <dd>{decision.name}</dd>
        {!approved && (
          <>
            <dt>Gerekçe</dt>
            <dd>
              {decision.reason !== undefined ? (
                <p className="qt-dec-note">{decision.reason}</p>
              ) : (
                '—'
              )}
            </dd>
          </>
        )}
      </dl>
      {hint && (
        <p className="qt-meta">{approved ? DECISION_HINT_APPROVED : DECISION_HINT_REJECTED}</p>
      )}
    </>
  );
}
