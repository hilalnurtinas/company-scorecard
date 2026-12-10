// Spec 0013 — "Tahsilatı geri al" düğmesi ve diyaloğu (Req 2, 9, 10, 12; AC-6 doğrulama, AC-7
// iptal/Esc, AC-9 diyaloğun altı durumu ve klavye; mockup 0013 #geri-alma-*). Ay, geçmiş ay,
// gecikme günü ve bölünmüş satırın kalanı sahte sunucunun `reversalPreview`'ından gelir; önyüz
// hesap yapmaz.
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { RevenueLineDetail } from '../api/client';
import { deferred, json, mockFetch, problem, type Handler } from '../test/fetch';
import { freezeClock, signIn } from '../test/render';
import {
  DETAIL_001_PARTIAL_PAST,
  DETAIL_003,
  DETAIL_003_REVERSED,
  DETAIL_004_COLLECTED,
  LINE_003,
} from '../test/revenue';
import {
  amountSuffix,
  RECORD_KEPT_MESSAGE,
  REASON_REQUIRED_MESSAGE,
  REVERSE_CONFLICT_MESSAGE,
  REVERSE_ERROR_MESSAGE,
  REVERSE_PREVIEW_ERROR_MESSAGE,
  ReverseAction,
} from './ReverseCollectionDialog';
import { FORBIDDEN_MESSAGE } from './useRevenueLines';

const REASON = "Yanlış satıra işlendi; ödeme İŞ-005'e aitti.";
const HINT = "En çok 500 karakter · Geçmiş'te görünür";

interface Recorded {
  method: string;
  path: string;
  body: unknown;
}

/** Düğmeyi (diyalog kapalı) çizer ve "Tahsilatı geri al" ile diyaloğu açar. */
async function openDialog(line: unknown = DETAIL_003, reverse?: Handler) {
  const requests: Recorded[] = [];
  mockFetch(async (request) => {
    const body: unknown = request.method === 'GET' ? undefined : await request.clone().json();
    requests.push({ method: request.method, path: new URL(request.url).pathname, body });
    return reverse === undefined ? problem(500, 'Hata') : reverse(request);
  });
  const onReversed = vi.fn();
  const onReload = vi.fn();
  const onOpenChange = vi.fn();
  render(
    <ReverseAction
      line={line as RevenueLineDetail}
      onOpenChange={onOpenChange}
      onReversed={onReversed}
      onReload={onReload}
    />,
  );
  const user = userEvent.setup();
  const trigger = screen.getByRole('button', { name: 'Tahsilatı geri al' });
  await user.click(trigger);
  const dialog = await screen.findByRole('dialog', { name: 'Tahsilatı geri al' });
  return { dialog, trigger, user, requests, onReversed, onReload, onOpenChange };
}

function reasonInput(dialog: HTMLElement) {
  return within(dialog).getByLabelText('Gerekçe (zorunlu)');
}

function confirmItems(dialog: HTMLElement) {
  return within(dialog)
    .getAllByRole('listitem')
    .map((item) => item.textContent);
}

function submit(dialog: HTMLElement) {
  return within(dialog).getByRole('button', { name: 'Tahsilatı geri al' });
}

describe('Tahsilatı geri al diyaloğu', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('bu ayın tahsilatında iken tek adımlı odak tuzaklı diyalogdur: satır özeti, düşülecek ay, GECİKTİ · N g ve kaydın silinmediği yazılır; odak gerekçede', async () => {
    const { dialog, requests, onOpenChange } = await openDialog();

    expect(dialog).toHaveAttribute('aria-modal', 'true');
    expect(within(dialog).getByRole('heading', { name: 'Tahsilatı geri al' })).toBeVisible();
    expect(dialog).toHaveTextContent(
      'İŞ-003 · Mavitaş Gıda A.Ş. · Ekim 2026 · Tahsil edilen ₺95.000,00 · 02.12.2026',
    );
    expect(confirmItems(dialog)).toEqual([
      'Gerçekleşmeden ₺95.000,00 düşülecek (Aralık 2026).',
      'Satır yeniden tahsil bekler; dönemi geçtiği için GECİKTİ · 36 g görünür.',
      RECORD_KEPT_MESSAGE,
    ]);
    const reason = reasonInput(dialog);
    expect(reason).toHaveFocus();
    expect(reason).toHaveValue('');
    expect(reason).toHaveAccessibleDescription(HINT);
    expect(reason).not.toHaveAttribute('aria-invalid');
    expect(
      within(dialog)
        .getAllByRole('button')
        .map((button) => button.textContent),
    ).toEqual(['Vazgeç', 'Tahsilatı geri al']);
    expect(onOpenChange).toHaveBeenLastCalledWith(true);
    expect(requests).toEqual([]);
  });

  it('dönemi bu ay olan satırda iken "Satır yeniden tahsil bekler." yazılır, gecikme yazılmaz', async () => {
    const { dialog } = await openDialog(DETAIL_004_COLLECTED);

    expect(confirmItems(dialog)).toEqual([
      'Gerçekleşmeden ₺612.000,00 düşülecek (Aralık 2026).',
      'Satır yeniden tahsil bekler.',
      RECORD_KEPT_MESSAGE,
    ]);
  });

  it('geçmiş ay tahsilatı ve bölünmüş satırda iken satırın GECİKTİ olacağı, tutarıyla yeniden tahsil beklediği, kalan satırın ayrı kaldığı ve geçmiş ayın değiştiği yazılır', async () => {
    const { dialog } = await openDialog(DETAIL_001_PARTIAL_PAST);

    expect(dialog).toHaveTextContent(
      'İŞ-001 · Dorukkaya İnşaat A.Ş. · Kasım 2026 · Tahsil edilen ₺250.000,00 · 28.11.2026',
    );
    expect(confirmItems(dialog)).toEqual([
      'Gerçekleşmeden ₺250.000,00 düşülecek (Kasım 2026).',
      // Spec 0013 Req 2 (A-2): bölünmüş satırda da durum maddesi, ardından kalan satır maddesi.
      'Satır yeniden tahsil bekler; dönemi geçtiği için GECİKTİ · 6 g görünür.',
      "Satır ₺250.000,00 tutarıyla yeniden tahsil bekler; aynı dönemdeki ₺166.666,83'lük satır ayrı kalır.",
      'Tahsilat geçmiş bir aya (Kasım 2026) ait; o ayın gerçekleşmesi değişir.',
      RECORD_KEPT_MESSAGE,
    ]);
    expect(within(dialog).getByText(/^Tahsilat geçmiş bir aya/)).toHaveClass('warn');
    expect(within(dialog).getByText(/^Gerçekleşmeden/)).toHaveClass('strong');
  });

  it.each(['', '   \n  '])(
    'gerekçe boş ya da yalnız boşluk (%j) iken istek atılmaz; "Geri alma gerekçesini yazın." alanın yanında okunur, odak gerekçede',
    async (typed) => {
      const { dialog, user, requests } = await openDialog();
      const reason = reasonInput(dialog);
      if (typed !== '') await user.type(reason, typed);

      await user.click(submit(dialog));

      expect(reason).toHaveAttribute('aria-invalid', 'true');
      expect(reason).toHaveClass('is-invalid');
      expect(reason).toHaveAccessibleDescription(`${HINT} ${REASON_REQUIRED_MESSAGE}`);
      expect(reason).toHaveFocus();
      expect(requests).toEqual([]);

      // Yazınca hata kalkar.
      await user.type(reason, 'x');
      expect(reason).not.toHaveAttribute('aria-invalid');
      expect(within(dialog).queryByText(REASON_REQUIRED_MESSAGE)).not.toBeInTheDocument();
    },
  );

  it('sunucu gerekçeyi reddettiğinde iken mesaj alanın yanında, odak gerekçede, yazılan gerekçe korunur', async () => {
    const message = 'Gerekçe en fazla 500 karakter olabilir.';
    const { dialog, user, requests } = await openDialog(DETAIL_003, () =>
      json(400, { title: 'Geçersiz', status: 400, errors: { Reason: [message] } }),
    );
    const long = 'a'.repeat(501);
    const reason = reasonInput(dialog);
    await user.click(reason);
    await user.paste(long);

    await user.click(submit(dialog));

    await waitFor(() => {
      expect(reason).toHaveFocus();
    });
    expect(reason).toHaveAttribute('aria-invalid', 'true');
    expect(reason).toHaveAccessibleDescription(`${HINT} ${message}`);
    expect(reason).toHaveValue(long);
    expect(within(dialog).queryByRole('alert')).not.toBeInTheDocument();
    expect(requests).toHaveLength(1);
  });

  it('"Tahsilatı geri al" iken "Geri alınıyor…" gösterir; düğmeler ve gerekçe kapalıdır; başarıda diyalog kapanır ve geri alınan satır bildirilir', async () => {
    const save = deferred();
    const { dialog, user, requests, onReversed, onOpenChange } = await openDialog(
      DETAIL_003,
      () => save.promise,
    );
    await user.type(reasonInput(dialog), `  ${REASON}  `);

    await user.click(submit(dialog));

    expect(within(dialog).getByRole('button', { name: 'Geri alınıyor…' })).toBeDisabled();
    expect(within(dialog).getByRole('button', { name: 'Vazgeç' })).toBeDisabled();
    expect(reasonInput(dialog)).toBeDisabled();
    expect(dialog).toHaveAttribute('aria-busy', 'true');
    expect(dialog).toHaveFocus();
    // Esc geri alınırken diyaloğu kapatmaz.
    await user.keyboard('{Escape}');
    expect(screen.getByRole('dialog')).toBeInTheDocument();
    expect(requests).toEqual([
      {
        method: 'POST',
        path: `/api/revenue-lines/${LINE_003.id}/reverse-collection`,
        body: { reason: REASON, version: 4 },
      },
    ]);

    save.resolve(json(200, DETAIL_003_REVERSED));

    await waitFor(() => {
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    });
    expect(onReversed).toHaveBeenCalledWith(DETAIL_003_REVERSED);
    expect(onOpenChange).toHaveBeenLastCalledWith(false);
  });

  it.each([
    ['sunucu hatası', () => problem(500, 'Hata')],
    [
      'ağ hatası',
      () => {
        throw new TypeError('Failed to fetch');
      },
    ],
  ] as const)(
    '%s olduğunda iken "Tahsilat geri alınamadı…" uyarısı odakta; gerekçe korunur ve yeniden denenebilir',
    async (_, failure) => {
      let fail = true;
      const { dialog, user, requests, onReversed } = await openDialog(DETAIL_003, () =>
        fail ? failure() : json(200, DETAIL_003_REVERSED),
      );
      await user.type(reasonInput(dialog), REASON);

      await user.click(submit(dialog));

      const alert = await within(dialog).findByRole('alert');
      expect(alert).toHaveTextContent(REVERSE_ERROR_MESSAGE);
      await waitFor(() => {
        expect(alert).toHaveFocus();
      });
      expect(reasonInput(dialog)).toHaveValue(REASON);
      expect(reasonInput(dialog)).toBeEnabled();
      expect(onReversed).not.toHaveBeenCalled();

      fail = false;
      await user.click(submit(dialog));
      await waitFor(() => {
        expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
      });
      expect(requests).toHaveLength(2);
      expect(onReversed).toHaveBeenCalledWith(DETAIL_003_REVERSED);
    },
  );

  it.each([
    ['satır bu arada değişti', 409, 'revenue_line.concurrency_conflict'],
    ['satır tahsil edilmemiş', 409, 'revenue_line.not_collected'],
    ['satır bulunamadı', 404, undefined],
  ])(
    '%s iken çakışma uyarısı ve "Satırı yeniden aç" gösterilir; yeniden açınca diyalog kapanır',
    async (_, status, code) => {
      const { dialog, user, onReload, onReversed } = await openDialog(DETAIL_003, () =>
        json(status, { title: 'Çakışma', status, ...(code === undefined ? {} : { code }) }),
      );
      await user.type(reasonInput(dialog), REASON);

      await user.click(submit(dialog));

      const alert = await within(dialog).findByRole('alert');
      expect(alert).toHaveTextContent(REVERSE_CONFLICT_MESSAGE);
      expect(within(dialog).getByRole('heading', { name: 'Tahsilatı geri al' })).toHaveFocus();
      expect(within(dialog).queryByLabelText('Gerekçe (zorunlu)')).not.toBeInTheDocument();
      expect(
        within(dialog).queryByRole('button', { name: 'Tahsilatı geri al' }),
      ).not.toBeInTheDocument();

      await user.click(within(alert).getByRole('button', { name: 'Satırı yeniden aç' }));

      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
      expect(onReload).toHaveBeenCalledTimes(1);
      expect(onReversed).not.toHaveBeenCalled();
    },
  );

  it('rol yetkili değilse (403) iken "Bu işlem için yetkiniz yok." gösterilir, gerekçe korunur', async () => {
    const { dialog, user } = await openDialog(DETAIL_003, () => problem(403, 'Yasak'));
    await user.type(reasonInput(dialog), REASON);

    await user.click(submit(dialog));

    expect(await within(dialog).findByRole('alert')).toHaveTextContent(FORBIDDEN_MESSAGE);
    expect(reasonInput(dialog)).toHaveValue(REASON);
  });

  it('Vazgeç ile iken hiçbir şey yazılmaz ve odak "Tahsilatı geri al" düğmesine döner', async () => {
    const { dialog, trigger, user, requests, onReversed } = await openDialog();
    await user.type(reasonInput(dialog), REASON);

    await user.click(within(dialog).getByRole('button', { name: 'Vazgeç' }));

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(trigger).toHaveFocus();
    expect(requests).toEqual([]);
    expect(onReversed).not.toHaveBeenCalled();
  });

  it('Esc tuşunda iken diyalog kapanır, hiçbir şey yazılmaz ve odak düğmeye döner', async () => {
    const { dialog, trigger, user, requests } = await openDialog();
    await user.type(reasonInput(dialog), REASON);

    await user.keyboard('{Escape}');

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(trigger).toHaveFocus();
    expect(requests).toEqual([]);
  });

  it('klavyeyle iken baştan sona tamamlanır: Tab diyalog içinde döner, Enter geri alır', async () => {
    const { dialog, user, requests, onReversed } = await openDialog(DETAIL_003, () =>
      json(200, DETAIL_003_REVERSED),
    );
    const reason = reasonInput(dialog);
    const cancel = within(dialog).getByRole('button', { name: 'Vazgeç' });
    const confirm = submit(dialog);

    // Gerekçe → Vazgeç → Tahsilatı geri al → (başa) gerekçe; Shift+Tab sondan döner.
    expect(reason).toHaveFocus();
    await user.keyboard(REASON);
    await user.tab();
    expect(cancel).toHaveFocus();
    await user.tab();
    expect(confirm).toHaveFocus();
    await user.tab();
    expect(reason).toHaveFocus();
    await user.tab({ shift: true });
    expect(confirm).toHaveFocus();

    await user.keyboard('{Enter}');

    await waitFor(() => {
      expect(onReversed).toHaveBeenCalledWith(DETAIL_003_REVERSED);
    });
    expect(requests.map((r) => r.body)).toEqual([{ reason: REASON, version: 4 }]);
  });

  it('satırda geri alma önizlemesi yoksa iken "Önizleme alınamadı." yazılır ve geri alma gönderilmez', async () => {
    const { dialog, user, requests } = await openDialog({
      ...DETAIL_003,
      reversalPreview: undefined,
    });
    await user.type(reasonInput(dialog), REASON);

    await user.click(submit(dialog));

    expect(dialog).toHaveTextContent(REVERSE_PREVIEW_ERROR_MESSAGE);
    expect(submit(dialog)).toHaveAttribute('aria-disabled', 'true');
    expect(requests).toEqual([]);
  });
});

describe('amountSuffix', () => {
  it.each([
    ['166666.83', 'lük'],
    ['250000.00', 'lik'],
    ['95000.00', 'lik'],
    ['416666.80', 'lik'],
    ['100.00', 'lük'],
    ['1250000.00', 'lik'],
    ['2000000.00', 'luk'],
    ['3000000000.00', 'lık'],
    ['16.00', 'lık'],
    ['19.00', 'luk'],
    ['40.00', 'lık'],
    ['0.00', 'lık'],
  ])('tutar %s iken Türkçe ek "%s" olur', (amount, suffix) => {
    expect(amountSuffix(amount)).toBe(suffix);
  });
});
