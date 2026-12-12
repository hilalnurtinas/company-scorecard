import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { json, mockFetch } from '../test/fetch';
import { signIn } from '../test/render';
import { QuoteImportPanel, SERVER_MESSAGE } from './QuoteImportPanel';

// Spec 0022 — teklif aktarım paneli (mockup 0022 #aktar-*): özet ve toplam, olası tekrar uyarısı ve onayı, sorgu
// bayrağı, hata listesi, aktarıldı. Ortak durumlar CustomerImportPanel testlerinde.

const PREVIEW = {
  valid: true,
  quoteCount: 148,
  totalWhole: '18420500',
  ignoredColumns: ['Bölge'],
  sample: [
    {
      customerTitle: 'Dorukkaya İnşaat A.Ş.',
      subject: 'Şantiye aydınlatma',
      amountWhole: '1250001',
      quoteDate: '2026-11-12',
      sentDate: '2026-11-14',
      assigneeName: 'Gizem Yalın',
    },
  ],
  errors: [],
  moreErrorCount: 0,
  duplicates: [],
  moreDuplicateCount: 0,
};

const DUPLICATE = {
  cell: 'A12',
  message: 'Kurumda aynı müşteri, konu, tutar ve teklif tarihiyle bir teklif var (TKF-2026-014).',
};

function xlsx(): File {
  return new File([new Uint8Array([0x50, 0x4b, 3, 4])], 'acik-teklifler.xlsx', {
    type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
  });
}

function url(request: Request): URL {
  return new URL(request.url);
}

async function choose() {
  await userEvent.upload(screen.getByLabelText('Dosya seç'), xlsx());
}

describe('QuoteImportPanel', () => {
  beforeEach(() => {
    signIn();
  });

  it('geçerli dosyada iken sayıyı, toplamı ve teklif sütunlarını gösterir', async () => {
    mockFetch(() => json(200, PREVIEW));
    render(<QuoteImportPanel onClose={vi.fn()} onImported={vi.fn()} />);

    expect(screen.getByRole('region', { name: "Excel'den teklif aktar" })).toHaveTextContent(
      'Zorunlu: Müşteri, Konu, Tutar (KDV hariç), Teklif tarihi.',
    );
    await choose();

    expect(
      await screen.findByText('148 teklif aktarılmaya hazır · toplam ₺18.420.500'),
    ).toBeInTheDocument();
    const table = screen.getByRole('table', { name: 'Önizleme: ilk 10 satır' });
    expect(
      within(table)
        .getAllByRole('columnheader')
        .map((th) => th.textContent),
    ).toEqual(['Müşteri', 'Konu', 'Tutar', 'Teklif tarihi', 'Gönderim tarihi', 'Sorumlu']);
    expect(within(table).getByText('₺1.250.001')).toBeInTheDocument();
    expect(within(table).getByText('14.11.2026')).toBeInTheDocument();
    expect(screen.queryByRole('checkbox')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Aktar' })).toBeEnabled();
  });

  it('olası tekrar varken iken uyarıları gösterir; onay kutusu işaretlenmeden Aktar pasif, işaretlenince bayrakla gönderir', async () => {
    const spy = mockFetch((request) =>
      url(request).pathname === '/api/quote-imports/preview'
        ? json(200, { ...PREVIEW, duplicates: [DUPLICATE], moreDuplicateCount: 2 })
        : json(200, {
            imported: true,
            importedCount: 148,
            errors: [],
            moreErrorCount: 0,
            duplicates: [],
            moreDuplicateCount: 0,
          }),
    );
    const onImported = vi.fn();
    render(<QuoteImportPanel onClose={vi.fn()} onImported={onImported} />);
    await choose();

    expect(
      await screen.findByText(
        '3 satır olası tekrar: kurumda aynı müşteri, konu, tutar ve teklif tarihiyle bir teklif var.',
      ),
    ).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Olası tekrarlar' })).toBeInTheDocument();
    expect(screen.getByText(`${DUPLICATE.cell}: ${DUPLICATE.message}`)).toBeInTheDocument();
    expect(screen.getByText('ve 2 olası tekrar daha')).toBeInTheDocument();
    const importButton = screen.getByRole('button', { name: 'Aktar' });
    expect(importButton).toBeDisabled();

    await userEvent.click(screen.getByRole('checkbox', { name: 'Tekrarları da aktar' }));
    expect(importButton).toBeEnabled();
    await userEvent.click(importButton);

    expect(await screen.findByText('148 teklif aktarıldı.')).toBeInTheDocument();
    const sent = spy.mock.calls
      .map(([request]) => url(request))
      .find((u) => u.pathname === '/api/quote-imports');
    expect(sent?.searchParams.get('confirmDuplicates')).toBe('true');
    expect(onImported).toHaveBeenCalledOnce();
  });

  it('onaysız aktarım 422 olası tekrarla döndüğünde iken önizlemeye döner ve onay ister', async () => {
    const spy = mockFetch((request) =>
      url(request).pathname === '/api/quote-imports/preview'
        ? json(200, PREVIEW)
        : new Response(
            JSON.stringify({
              imported: false,
              importedCount: 0,
              errors: [],
              moreErrorCount: 0,
              duplicates: [DUPLICATE],
              moreDuplicateCount: 0,
            }),
            { status: 422, headers: { 'Content-Type': 'application/json' } },
          ),
    );
    render(<QuoteImportPanel onClose={vi.fn()} onImported={vi.fn()} />);
    await choose();
    await userEvent.click(await screen.findByRole('button', { name: 'Aktar' }));

    expect(await screen.findByRole('checkbox', { name: 'Tekrarları da aktar' })).not.toBeChecked();
    expect(screen.getByRole('button', { name: 'Aktar' })).toBeDisabled();
    const sent = spy.mock.calls
      .map(([request]) => url(request))
      .find((u) => u.pathname === '/api/quote-imports');
    expect(sent?.searchParams.has('confirmDuplicates')).toBe(false);
  });

  it('hatalı dosyada iken hücre adresli listeyi teklif iletisiyle gösterir', async () => {
    mockFetch(() =>
      json(200, {
        ...PREVIEW,
        valid: false,
        quoteCount: 0,
        sample: [],
        errors: [
          { cell: 'A7', message: 'Bu unvanla müşteri yok. Önce müşteriyi açın ya da aktarın.' },
        ],
      }),
    );
    render(<QuoteImportPanel onClose={vi.fn()} onImported={vi.fn()} />);
    await choose();

    expect(
      await screen.findByText(
        '1 hata bulundu. Dosyayı düzeltip yeniden yükleyin; hiçbir teklif aktarılmadı.',
      ),
    ).toBeInTheDocument();
    expect(screen.getByRole('listitem')).toHaveTextContent(
      'A7: Bu unvanla müşteri yok. Önce müşteriyi açın ya da aktarın.',
    );
  });

  it('sunucu 500 döndüğünde iken teklif iletisiyle "Aktarım tamamlanamadı" gösterir', async () => {
    mockFetch(() => json(500, { code: 'server.error', title: 'Hata', status: 500 }));
    render(<QuoteImportPanel onClose={vi.fn()} onImported={vi.fn()} />);
    await choose();

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Aktarım tamamlanamadı');
    expect(alert).toHaveTextContent(SERVER_MESSAGE);
  });
});
