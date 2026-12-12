import { fireEvent, render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { deferred, json, mockFetch } from '../test/fetch';
import { signIn } from '../test/render';
import { CustomerImportPanel, NETWORK_MESSAGE, SERVER_MESSAGE } from './CustomerImportPanel';

// Spec 0021 — panel durumları (mockup 0021 #aktar-*): boş, denetleniyor, geçerli önizleme, hata listesi,
// dosya reddedildi, aktarılıyor, aktarıldı, aktarım başarısız, ağ hatası.

const PREVIEW = {
  valid: true,
  customerCount: 312,
  ignoredColumns: ['Not', 'Bölge'],
  sample: [
    {
      title: 'Altınoluk Otel',
      contactName: 'Nur Altın',
      email: 'nur@altinoluk.example',
      phone: '0266 555 11 11',
      tags: ['turizm'],
    },
    { title: 'Bereket Un San.', contactName: null, email: null, phone: '0332 555 12 12', tags: [] },
  ],
  errors: [],
  moreErrorCount: 0,
};

const ERRORS = {
  valid: false,
  customerCount: 0,
  ignoredColumns: [],
  sample: [],
  errors: [
    { cell: 'A7', message: 'Unvan zorunludur.' },
    { cell: 'C14', message: 'Geçerli bir e-posta girin (ad@alan.uzantı).' },
  ],
  moreErrorCount: 3,
};

function xlsx(name = 'musteriler-2026.xlsx'): File {
  return new File([new Uint8Array([0x50, 0x4b, 3, 4])], name, {
    type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
  });
}

function path(request: Request): string {
  return new URL(request.url).pathname;
}

async function choose(file = xlsx()) {
  await userEvent.upload(screen.getByLabelText('Dosya seç'), file);
}

function renderPanel() {
  const onClose = vi.fn();
  const onImported = vi.fn();
  render(<CustomerImportPanel onClose={onClose} onImported={onImported} />);
  return { onClose, onImported };
}

describe('CustomerImportPanel', () => {
  beforeEach(() => {
    signIn();
  });

  it('açıldığında iken şablon bağlantısı, kurallar ve dosya seçici görünür; Aktar yoktur', () => {
    renderPanel();

    const panel = screen.getByRole('region', { name: "Excel'den müşteri aktar" });
    expect(within(panel).getByRole('button', { name: 'Şablonu indir' })).toBeInTheDocument();
    expect(panel).toHaveTextContent('Yalnız Unvan zorunlu; etiketleri virgülle ayırın.');
    expect(screen.getByLabelText('Dosya seç')).toHaveAttribute('type', 'file');
    expect(screen.queryByRole('button', { name: 'Aktar' })).not.toBeInTheDocument();
  });

  it('geçerli dosya seçildiğinde iken denetler, özeti, okunmayan sütunları ve önizlemeyi gösterir; çok parçalı gönderir', async () => {
    const response = deferred();
    const spy = mockFetch(() => response.promise);
    renderPanel();

    await choose();
    expect(screen.getByRole('status')).toHaveTextContent('Dosya denetleniyor…');
    expect(screen.getByRole('region', { name: "Excel'den müşteri aktar" })).toHaveAttribute(
      'aria-busy',
      'true',
    );
    const request = spy.mock.calls[0]?.[0];
    expect(request && path(request)).toBe('/api/customer-imports/preview');
    expect(request?.headers.get('Content-Type')).toMatch(/^multipart\/form-data; boundary=/);

    response.resolve(json(200, PREVIEW));
    expect(await screen.findByText('312 müşteri aktarılmaya hazır.')).toBeInTheDocument();
    expect(screen.getByText('Okunmayan sütunlar: Not, Bölge')).toBeInTheDocument();
    expect(screen.getByText('Seçilen dosya: musteriler-2026.xlsx')).toBeInTheDocument();
    const table = screen.getByRole('table', { name: 'Önizleme: ilk 10 satır' });
    expect(within(table).getAllByRole('row')).toHaveLength(3);
    expect(within(table).getByText('Bereket Un San.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Aktar' })).toBeEnabled();
  });

  it('hatalı dosyada iken hata sayısını, hücre adresli listeyi ve kalan hataları gösterir; Aktar yoktur', async () => {
    mockFetch(() => json(200, ERRORS));
    renderPanel();

    await choose();

    expect(
      await screen.findByText(
        '5 hata bulundu. Dosyayı düzeltip yeniden yükleyin; hiçbir müşteri aktarılmadı.',
      ),
    ).toBeInTheDocument();
    const items = screen.getAllByRole('listitem').map((li) => li.textContent);
    expect(items).toEqual([
      'A7: Unvan zorunludur.',
      'C14: Geçerli bir e-posta girin (ad@alan.uzantı).',
    ]);
    expect(screen.getByText('ve 3 hata daha')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Aktar' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Başka dosya seç' })).toBeInTheDocument();
  });

  it.each([
    [
      400,
      {
        code: 'import.file_rejected',
        title: 'Dosya okunamadı. Yalnız .xlsx biçiminde, makrosuz Excel dosyası yükleyin.',
        status: 400,
      },
      'Dosya okunamadı. Yalnız .xlsx biçiminde, makrosuz Excel dosyası yükleyin.',
    ],
    [413, { title: 'Payload Too Large', status: 413 }, "Dosya 5 MB'tan büyük."],
  ])(
    'dosya reddedildiğinde (%i) iken sunucunun iletisini gösterir',
    async (status, body, message) => {
      mockFetch(() => json(status, body));
      renderPanel();

      await choose();

      expect(await screen.findByRole('alert')).toHaveTextContent(message);
      expect(screen.getByRole('button', { name: 'Şablonu indir' })).toBeInTheDocument();
    },
  );

  it('Aktar seçildiğinde iken aynı dosyayı gönderir, aktarılıyor durumunu ve sonucu gösterir; liste yenilenir', async () => {
    const imported = deferred();
    const spy = mockFetch((request) =>
      path(request) === '/api/customer-imports/preview' ? json(200, PREVIEW) : imported.promise,
    );
    const { onImported } = renderPanel();
    await choose();
    await userEvent.click(await screen.findByRole('button', { name: 'Aktar' }));

    expect(screen.getByRole('status')).toHaveTextContent('Aktarılıyor…');
    expect(screen.getByRole('button', { name: 'Aktar' })).toBeDisabled();
    expect(spy.mock.calls[1]?.[0] && path(spy.mock.calls[1][0])).toBe('/api/customer-imports');

    imported.resolve(
      json(200, { imported: true, importedCount: 312, errors: [], moreErrorCount: 0 }),
    );
    expect(await screen.findByText('312 müşteri aktarıldı.')).toBeInTheDocument();
    expect(onImported).toHaveBeenCalledOnce();
  });

  it('aktarım 422 döndüğünde iken çakışan satırları gösterir ve liste yenilenmez', async () => {
    mockFetch((request) =>
      path(request) === '/api/customer-imports/preview'
        ? json(200, PREVIEW)
        : new Response(
            JSON.stringify({
              imported: false,
              importedCount: 0,
              errors: [{ cell: 'A41', message: 'Bu unvanla bir müşteri zaten var.' }],
              moreErrorCount: 0,
            }),
            { status: 422, headers: { 'Content-Type': 'application/json' } },
          ),
    );
    const { onImported } = renderPanel();
    await choose();
    await userEvent.click(await screen.findByRole('button', { name: 'Aktar' }));

    expect(
      await screen.findByText(
        '1 hata bulundu. Dosyayı düzeltip yeniden yükleyin; hiçbir müşteri aktarılmadı.',
      ),
    ).toBeInTheDocument();
    expect(screen.getByRole('listitem')).toHaveTextContent(
      'A41: Bu unvanla bir müşteri zaten var.',
    );
    expect(onImported).not.toHaveBeenCalled();
  });

  it('ağ hatasında iken "Dosya gönderilemedi" ve "Yeniden dene" gösterir; yeniden dene önizlemeyi tekrarlar', async () => {
    let calls = 0;
    mockFetch(() => {
      calls += 1;
      return calls === 1 ? Promise.reject(new TypeError('ağ')) : json(200, PREVIEW);
    });
    renderPanel();
    await choose();

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Dosya gönderilemedi');
    expect(alert).toHaveTextContent(NETWORK_MESSAGE);
    await userEvent.click(within(alert).getByRole('button', { name: 'Yeniden dene' }));
    expect(await screen.findByText('312 müşteri aktarılmaya hazır.')).toBeInTheDocument();
  });

  it('Vazgeç ve kapat düğmesi paneli kapatır', async () => {
    mockFetch(() => json(200, PREVIEW));
    const { onClose } = renderPanel();
    await userEvent.click(screen.getByRole('button', { name: 'Paneli kapat' }));
    await choose();
    await userEvent.click(await screen.findByRole('button', { name: 'Vazgeç' }));
    expect(onClose).toHaveBeenCalledTimes(2);
  });

  // Review 1 M-2: 5 MB'tan büyük dosya gönderilmeden reddedilir.
  it("5 MB'tan büyük dosya seçildiğinde iken istek göndermeden boyut iletisini gösterir", async () => {
    const spy = mockFetch(() => json(200, PREVIEW));
    renderPanel();
    const big = xlsx();
    Object.defineProperty(big, 'size', { value: 5 * 1024 * 1024 + 1 });

    await choose(big);

    expect(await screen.findByRole('alert')).toHaveTextContent("Dosya 5 MB'tan büyük.");
    expect(spy).not.toHaveBeenCalled();
  });

  // Review 1 L-1: 409 çakışmada sunucunun iletisi, 5xx'te genel ileti; ağ iletisi yalnız fetch hatasında.
  it.each([
    [
      409,
      {
        code: 'customer.title_taken',
        title:
          'Aktarım sırasında bir unvan başka bir kartla çakıştı; hiçbir müşteri aktarılmadı. Yeniden deneyin.',
        status: 409,
      },
      'Aktarım sırasında bir unvan başka bir kartla çakıştı; hiçbir müşteri aktarılmadı. Yeniden deneyin.',
    ],
    [
      500,
      { code: 'server.error', title: 'Beklenmeyen bir hata oluştu.', status: 500 },
      SERVER_MESSAGE,
    ],
  ])(
    'aktarım %i döndüğünde iken "Aktarım tamamlanamadı" ve doğru iletiyi gösterir',
    async (status, body, message) => {
      mockFetch((request) =>
        path(request) === '/api/customer-imports/preview' ? json(200, PREVIEW) : json(status, body),
      );
      renderPanel();
      await choose();
      await userEvent.click(await screen.findByRole('button', { name: 'Aktar' }));

      const alert = await screen.findByRole('alert');
      expect(alert).toHaveTextContent('Aktarım tamamlanamadı');
      expect(alert).toHaveTextContent(message);
      expect(alert).not.toHaveTextContent(NETWORK_MESSAGE);
    },
  );

  // Review 1 I-4: dosya bırakma alanına bırakılan dosya denetlenir (mockup #aktar-bos).
  it('dosya bırakma alanına bırakıldığında iken önizlemeyi başlatır', async () => {
    mockFetch(() => json(200, PREVIEW));
    renderPanel();

    const zone = screen.getByText('ya da dosyayı buraya bırakın').parentElement as HTMLElement;
    fireEvent.drop(zone, { dataTransfer: { files: [xlsx()] } });

    expect(await screen.findByText('312 müşteri aktarılmaya hazır.')).toBeInTheDocument();
  });
});
