// Spec 0027 — AC-3 (taslak notu), AC-9 (hazırlanıyor + tek istek, hata + tekrar dene, kaydedilmemişte pasif +
// ipucu, klavye, duyurular). Mockup 0027 #teklif-panel-gonderildi, -taslak, -kaydedilmemis, -hazirlaniyor, -hata.
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { deferred, mockFetch, problem } from '../test/fetch';
import { QUOTE_040_REVISED, QUOTE_041, QUOTE_041_SENT } from '../test/quotes';
import { signIn } from '../test/render';
import { currentPdfRevision, QuotePdfButton } from './QuotePdfButton';
import { UNSAVED_CHANGES_HINT } from './messages';

const QUOTE = { id: QUOTE_041.id, number: QUOTE_041.number };
const PDF_PATH = `/api/quotes/${QUOTE_041.id}/revisions/1/pdf`;

function pdfResponse(fileName = 'TKF-2026-041-R1.pdf'): Response {
  return new Response(new Blob(['%PDF-1.7'], { type: 'application/pdf' }), {
    status: 200,
    headers: {
      'Content-Type': 'application/pdf',
      'Content-Disposition': `attachment; filename=${fileName}; filename*=UTF-8''${fileName}`,
    },
  });
}

/** İndirme bağlantısının tıklanmasını yakalar: indirilen dosya adları. */
function captureDownloads() {
  const names: string[] = [];
  // Kopya sınıf: gerçek URL değişmez; afterEach'te unstubAllGlobals geri alır (review 1 I-3).
  vi.stubGlobal(
    'URL',
    class extends URL {
      static override createObjectURL = () => 'blob:pdf';
      static override revokeObjectURL = () => undefined;
    },
  );
  vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (
    this: HTMLAnchorElement,
  ) {
    names.push(this.download);
  });
  return names;
}

describe('QuotePdfButton', () => {
  beforeEach(() => {
    signIn();
  });
  afterEach(() => {
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
  });

  it('tıklandığında iken sürümün belgesini ister ve sunucunun dosya adıyla indirir; taslak notu yoktur', async () => {
    const fetchSpy = mockFetch(() => pdfResponse());
    const downloads = captureDownloads();
    render(<QuotePdfButton quote={QUOTE} revision="R1" draft={false} />);
    const button = screen.getByRole('button', { name: "Teklif PDF'ini indir (TKF-2026-041 R1)" });
    expect(button).toHaveTextContent('PDF indir');
    expect(screen.queryByText('Taslak filigranlı iner.')).not.toBeInTheDocument();

    await userEvent.setup().click(button);

    await waitFor(() => {
      expect(downloads).toEqual(['TKF-2026-041-R1.pdf']);
    });
    const request = fetchSpy.mock.calls[0]?.[0];
    expect(request?.method).toBe('GET');
    expect(new URL(request?.url ?? '').pathname).toBe(PDF_PATH);
    expect(button).toHaveTextContent('PDF indir');
    expect(button).not.toHaveAttribute('aria-disabled');
  });

  it('taslak sürümde iken "Taslak filigranlı iner." notunu gösterir', () => {
    mockFetch(() => pdfResponse());
    render(<QuotePdfButton quote={QUOTE} revision="R1" draft />);
    expect(screen.getByText('Taslak filigranlı iner.')).toBeVisible();
  });

  it('hazırlanırken iken düğme pasif ve "PDF hazırlanıyor…", duyurulur; ikinci tıklama ikinci istek açmaz, odak düğmede kalır', async () => {
    const pending = deferred();
    const fetchSpy = mockFetch(() => pending.promise);
    const downloads = captureDownloads();
    const user = userEvent.setup();
    render(<QuotePdfButton quote={QUOTE} revision="R1" draft={false} />);
    const button = screen.getByRole('button', { name: "Teklif PDF'ini indir (TKF-2026-041 R1)" });

    button.focus();
    await user.keyboard('{Enter}');

    expect(button).toHaveTextContent('PDF hazırlanıyor…');
    expect(button).toHaveAttribute('aria-disabled', 'true');
    expect(screen.getByRole('status')).toHaveTextContent('PDF hazırlanıyor…');
    expect(button).toHaveFocus();
    await user.click(button);
    await user.keyboard(' ');
    expect(fetchSpy).toHaveBeenCalledTimes(1);

    pending.resolve(pdfResponse());
    await waitFor(() => {
      expect(button).toHaveTextContent('PDF indir');
    });
    expect(downloads).toHaveLength(1);
    expect(button).toHaveFocus();
    expect(screen.getByRole('status')).toBeEmptyDOMElement();
  });

  it('üretim başarısız olduğunda iken "PDF oluşturulamadı. Tekrar deneyin." ve "Tekrar dene" gösterir, teknik ayrıntı göstermez; tekrar dene yeniden ister', async () => {
    let calls = 0;
    const fetchSpy = mockFetch(() => {
      calls += 1;
      return calls === 1 ? problem(500, 'NullReferenceException at QuotePdf') : pdfResponse();
    });
    const downloads = captureDownloads();
    const user = userEvent.setup();
    render(<QuotePdfButton quote={QUOTE} revision="R1" draft={false} />);

    await user.click(
      screen.getByRole('button', { name: "Teklif PDF'ini indir (TKF-2026-041 R1)" }),
    );

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('PDF oluşturulamadı. Tekrar deneyin.');
    expect(alert).not.toHaveTextContent('NullReference');
    expect(downloads).toHaveLength(0);

    const retry = screen.getByRole('button', { name: 'Tekrar dene' });
    retry.focus();
    await user.keyboard('{Enter}');
    const main = screen.getByRole('button', { name: "Teklif PDF'ini indir (TKF-2026-041 R1)" });
    expect(main).toHaveFocus();

    await waitFor(() => {
      expect(downloads).toEqual(['TKF-2026-041-R1.pdf']);
    });
    expect(fetchSpy).toHaveBeenCalledTimes(2);
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(main).toHaveFocus();
  });

  it('ağ hatasında iken aynı hata iletisini gösterir', async () => {
    mockFetch(() => Promise.reject(new TypeError('Failed to fetch')));
    render(<QuotePdfButton quote={QUOTE} revision="R1" draft={false} />);

    await userEvent
      .setup()
      .click(screen.getByRole('button', { name: "Teklif PDF'ini indir (TKF-2026-041 R1)" }));

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'PDF oluşturulamadı. Tekrar deneyin.',
    );
  });

  it('kaydedilmemiş değişiklik varken iken düğme pasif, ipucu bağlı ve istek atılmaz; taslak notu yerine ipucu görünür', async () => {
    const fetchSpy = mockFetch(() => pdfResponse());
    render(<QuotePdfButton quote={QUOTE} revision="R0" draft unsaved />);
    const button = screen.getByRole('button', { name: "Teklif PDF'ini indir (TKF-2026-041 R0)" });

    expect(button).toBeDisabled();
    expect(button).toHaveAccessibleDescription(UNSAVED_CHANGES_HINT);
    expect(screen.queryByText('Taslak filigranlı iner.')).not.toBeInTheDocument();
    await userEvent.setup().click(button);
    expect(fetchSpy).not.toHaveBeenCalled();
  });

  it('panelin ipucu kimliği verildiğinde iken ipucunu o kimlikle düğmenin yanında bir kez yazar ve düğme ona bağlanır (B-35)', () => {
    mockFetch(() => pdfResponse());
    render(<QuotePdfButton quote={QUOTE} revision="R0" draft unsaved unsavedHintId="panel-hint" />);
    const button = screen.getByRole('button', { name: "Teklif PDF'ini indir (TKF-2026-041 R0)" });
    const hints = screen.getAllByText(UNSAVED_CHANGES_HINT);
    expect(hints).toHaveLength(1);
    expect(hints[0]).toHaveAttribute('id', 'panel-hint');
    expect(button.parentElement).toContainElement(hints[0] ?? null);
    expect(button).toHaveAccessibleDescription(UNSAVED_CHANGES_HINT);
  });

  it('panelin sürümü: TASLAK R0 taslak, GÖNDERİLDİ geçerli sürüm taslak değil, REVİZYONDA açık revizyon taslak', () => {
    expect(currentPdfRevision(QUOTE_041 as never)).toEqual({ revision: 'R0', draft: true });
    expect(currentPdfRevision(QUOTE_041_SENT as never)).toEqual({ revision: 'R0', draft: false });
    expect(currentPdfRevision(QUOTE_040_REVISED as never)).toEqual({ revision: 'R2', draft: true });
  });
});
