import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { json, mockFetch } from '../test/fetch';
import { signIn } from '../test/render';
import { ExpenseImportPanel, SERVER_MESSAGE } from './ExpenseImportPanel';

// Spec 0023 — gider aktarım paneli (mockup 0023 #aktar-*): özet ve toplam, geçmiş ay notu, olası tekrar uyarısı ve
// onayı, hata listesi, sunucu hatası. Ortak durumlar CustomerImportPanel testlerinde.

const PREVIEW = {
  valid: true,
  expenseCount: 612,
  totalWhole: '4186240',
  pastCount: 214,
  ignoredColumns: ['Fiş no'],
  sample: [
    {
      date: '2026-01-02',
      categoryName: 'Personel',
      amountWhole: '298400',
      description: 'Ocak maaşları',
    },
    { date: '2026-01-12', categoryName: 'Pazarlama', amountWhole: '18750', description: null },
  ],
  errors: [],
  moreErrorCount: 0,
  duplicates: [],
  moreDuplicateCount: 0,
};

const DUPLICATE = {
  cell: 'A12',
  message: 'Kurumda aynı tarih, kategori, tutar ve açıklamayla bir gider var.',
};

function url(request: Request): URL {
  return new URL(request.url);
}

async function choose() {
  await userEvent.upload(
    screen.getByLabelText('Dosya seç'),
    new File([new Uint8Array([0x50, 0x4b, 3, 4])], 'gider-dokumu-2026.xlsx', {
      type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
    }),
  );
}

describe('ExpenseImportPanel', () => {
  beforeEach(() => {
    signIn();
  });

  it('geçerli dosyada iken sayıyı, toplamı, geçmiş ay notunu ve gider sütunlarını gösterir', async () => {
    mockFetch(() => json(200, PREVIEW));
    render(<ExpenseImportPanel onClose={vi.fn()} onImported={vi.fn()} />);

    expect(screen.getByRole('region', { name: "Excel'den gider aktar" })).toHaveTextContent(
      'Zorunlu: Tarih, Kategori, Tutar (KDV hariç).',
    );
    await choose();

    expect(
      await screen.findByText('612 gider aktarılmaya hazır · toplam ₺4.186.240'),
    ).toBeInTheDocument();
    expect(
      screen.getByText('214 gider geçmiş aylara yazılacak; olay kaydında işaretlenir.'),
    ).toBeInTheDocument();
    expect(screen.getByText('Okunmayan sütunlar: Fiş no')).toBeInTheDocument();
    const table = screen.getByRole('table', { name: 'Önizleme: ilk 10 satır' });
    expect(
      within(table)
        .getAllByRole('columnheader')
        .map((th) => th.textContent),
    ).toEqual(['Tarih', 'Kategori', 'Tutar', 'Açıklama']);
    expect(within(table).getByText('02.01.2026')).toBeInTheDocument();
    expect(within(table).getByText('₺298.400')).toBeInTheDocument();
    expect(within(table).getByText('—')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Aktar' })).toBeEnabled();
  });

  it('geçmiş aya düşen gider yokken iken geçmiş ay notu gösterilmez', async () => {
    mockFetch(() => json(200, { ...PREVIEW, pastCount: 0 }));
    render(<ExpenseImportPanel onClose={vi.fn()} onImported={vi.fn()} />);
    await choose();

    await screen.findByText('612 gider aktarılmaya hazır · toplam ₺4.186.240');
    expect(screen.queryByText(/geçmiş aylara yazılacak/)).not.toBeInTheDocument();
  });

  it('olası tekrar varken iken gider iletisiyle uyarır; onayla bayrakla gönderir', async () => {
    const spy = mockFetch((request) =>
      url(request).pathname === '/api/expense-imports/preview'
        ? json(200, { ...PREVIEW, duplicates: [DUPLICATE], moreDuplicateCount: 0 })
        : json(200, {
            imported: true,
            importedCount: 612,
            errors: [],
            moreErrorCount: 0,
            duplicates: [],
            moreDuplicateCount: 0,
          }),
    );
    const onImported = vi.fn();
    render(<ExpenseImportPanel onClose={vi.fn()} onImported={onImported} />);
    await choose();

    expect(
      await screen.findByText(
        '1 satır olası tekrar: kurumda aynı tarih, kategori, tutar ve açıklamayla bir gider var.',
      ),
    ).toBeInTheDocument();
    const importButton = screen.getByRole('button', { name: 'Aktar' });
    expect(importButton).toBeDisabled();
    await userEvent.click(screen.getByRole('checkbox', { name: 'Tekrarları da aktar' }));
    await userEvent.click(importButton);

    expect(await screen.findByText('612 gider aktarıldı.')).toBeInTheDocument();
    const sent = spy.mock.calls
      .map(([request]) => url(request))
      .find((u) => u.pathname === '/api/expense-imports');
    expect(sent?.searchParams.get('confirmDuplicates')).toBe('true');
    expect(onImported).toHaveBeenCalledOnce();
  });

  it('hatalı dosyada iken hücre adresli listeyi gider iletisiyle gösterir', async () => {
    mockFetch(() =>
      json(200, {
        ...PREVIEW,
        valid: false,
        expenseCount: 0,
        pastCount: 0,
        sample: [],
        errors: [
          { cell: 'B7', message: 'Bu adla gider kategorisi yok. Önce Giderler ekranında açın.' },
        ],
      }),
    );
    render(<ExpenseImportPanel onClose={vi.fn()} onImported={vi.fn()} />);
    await choose();

    expect(
      await screen.findByText(
        '1 hata bulundu. Dosyayı düzeltip yeniden yükleyin; hiçbir gider aktarılmadı.',
      ),
    ).toBeInTheDocument();
    expect(screen.getByRole('listitem')).toHaveTextContent(
      'B7: Bu adla gider kategorisi yok. Önce Giderler ekranında açın.',
    );
  });

  it('sunucu 500 döndüğünde iken gider iletisiyle "Aktarım tamamlanamadı" gösterir', async () => {
    mockFetch(() => json(500, { code: 'server.error', title: 'Hata', status: 500 }));
    render(<ExpenseImportPanel onClose={vi.fn()} onImported={vi.fn()} />);
    await choose();

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Aktarım tamamlanamadı');
    expect(alert).toHaveTextContent(SERVER_MESSAGE);
  });
});
