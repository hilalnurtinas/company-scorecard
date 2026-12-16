// Spec 0031 — "İşi tamamla" ve "İşi iptal et" düğmeleri ve diyalogları (Req 3, 4, 5, 12, 13; AC-5
// doğrulama, AC-9 diyalog durumları, AC-11 klavye; mockup 0031 #tamamla-*, #iptal-*). Satır sayıları
// ve tutarlar sahte sunucunun `lineSummary`'sinden gelir; önyüz saymaz, toplamaz.
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { Job } from '../api/client';
import { deferred, json, mockFetch, problem, type Handler } from '../test/fetch';
import {
  CANCEL_REASON,
  DORUKKAYA,
  END_PREVIEW_2026_12,
  END_PREVIEW_2027_03,
  JOB_006_ENDED,
  JOB_006_OPEN_ENDED,
  JOB_001,
  JOB_001_ALL_COLLECTED,
  JOB_001_OPEN_ENDED,
  JOB_001_CANCELLED,
  JOB_001_COMPLETED,
  JOB_001_PARTLY_COLLECTED,
} from '../test/quotes';
import { freezeClock, signIn } from '../test/render';
import {
  CANCEL_CONFLICT_MESSAGE,
  CANCEL_ERROR_MESSAGE,
  COMPLETE_CONFLICT_MESSAGE,
  COMPLETE_ERROR_MESSAGE,
  endBoundsHint,
  JobTransitionActions,
  periodAblative,
  REASON_REQUIRED_MESSAGE,
  REASON_TOO_LONG_MESSAGE,
  validateCancelReason,
} from './JobTransitionDialogs';
import { JOB_FORBIDDEN_MESSAGE } from './useQuotes';

const HINT = 'En çok 500 karakter · İş bölümünde görünür';

interface Recorded {
  method: string;
  path: string;
  body: unknown;
}

/** Düğmeleri çizer; `transition` POST yanıtı (varsayılan 500), istekler kaydedilir. */
function renderActions(job: unknown, transition?: Handler) {
  const requests: Recorded[] = [];
  mockFetch(async (request) => {
    const body: unknown = request.method === 'GET' ? undefined : await request.clone().json();
    requests.push({ method: request.method, path: new URL(request.url).pathname, body });
    return transition === undefined ? problem(500, 'Hata') : transition(request);
  });
  const onTransitioned = vi.fn();
  const onReload = vi.fn();
  const onOpenChange = vi.fn();
  render(
    <JobTransitionActions
      job={job as Job}
      customerTitle={DORUKKAYA.title}
      onOpenChange={onOpenChange}
      onTransitioned={onTransitioned}
      onReload={onReload}
    />,
  );
  return { requests, onTransitioned, onReload, onOpenChange, user: userEvent.setup() };
}

async function openComplete(transition?: Handler) {
  const rendered = renderActions(JOB_001_ALL_COLLECTED, transition);
  const trigger = screen.getByRole('button', { name: 'İşi tamamla' });
  await rendered.user.click(trigger);
  const dialog = await screen.findByRole('dialog', { name: 'İşi tamamla' });
  return { ...rendered, trigger, dialog };
}

async function openCancel(transition?: Handler, job: unknown = JOB_001_PARTLY_COLLECTED) {
  const rendered = renderActions(job, transition);
  const trigger = screen.getByRole('button', { name: 'İşi iptal et' });
  await rendered.user.click(trigger);
  const dialog = await screen.findByRole('dialog', { name: 'İşi iptal et' });
  return { ...rendered, trigger, dialog };
}

function confirmItems(dialog: HTMLElement) {
  return within(dialog)
    .getAllByRole('listitem')
    .map((item) => [item.textContent, item.className]);
}

function reasonInput(dialog: HTMLElement) {
  return within(dialog).getByLabelText('Gerekçe (zorunlu)');
}

function posts(requests: Recorded[]) {
  return requests.filter((r) => r.method === 'POST');
}

describe('İş geçiş diyalogları', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  describe('düğmeler', () => {
    it('tahsil bekleyen satır varken iken "İşi tamamla" pasif ve açıklamaya aria-describedby ile bağlıdır; "İşi iptal et" etkindir (Req 3, G1)', () => {
      renderActions(JOB_001_PARTLY_COLLECTED);

      const complete = screen.getByRole('button', { name: 'İşi tamamla' });
      expect(complete).toBeDisabled();
      expect(complete).toHaveAttribute('class', 'sk-btn');
      expect(complete).toHaveAccessibleDescription(
        'Tüm satırlar tahsil edilince tamamlanabilir · 2 satır tahsil bekliyor',
      );
      expect(screen.getByRole('button', { name: 'İşi iptal et' })).toBeEnabled();
    });

    it('tüm satırlar tahsil edilmişken iken "İşi tamamla" birincil ve etkindir, açıklama yoktur', () => {
      renderActions(JOB_001_ALL_COLLECTED);

      const complete = screen.getByRole('button', { name: 'İşi tamamla' });
      expect(complete).toBeEnabled();
      expect(complete).toHaveAttribute('class', 'sk-btn sk-btn-primary');
      expect(complete).not.toHaveAttribute('aria-describedby');
      expect(screen.queryByText(/tahsil edilince tamamlanabilir/)).not.toBeInTheDocument();
    });
  });

  describe('süresiz iş (spec 0033 Req 6, plan A-3)', () => {
    it.each([
      ['tahsil bekleyen satır varken', JOB_001_OPEN_ENDED],
      [
        'tüm satırlar peşin tahsil edilmişken',
        { ...JOB_001_OPEN_ENDED, lineSummary: JOB_001_ALL_COLLECTED.lineSummary },
      ],
    ])('%s iken "İşi tamamla" ve açıklaması hiç çizilmez; "İşi iptal et" etkindir', (_, job) => {
      renderActions(job);

      expect(screen.queryByRole('button', { name: 'İşi tamamla' })).not.toBeInTheDocument();
      expect(screen.queryByText(/tahsil edilince tamamlanabilir/)).not.toBeInTheDocument();
      expect(screen.getByRole('button', { name: 'İşi iptal et' })).toBeEnabled();
    });
  });

  describe('tamamlama', () => {
    it('açıldığında iken özet, sunucunun tutarı ve uyarılarla onay gösterilir; odak başlıkta (mockup #tamamla-onay)', async () => {
      const { dialog, onOpenChange } = await openComplete();

      expect(dialog).toHaveAttribute('aria-modal', 'true');
      expect(dialog).toHaveClass('qt-dialog', 'qt-dialog-wide');
      expect(within(dialog).getByRole('heading', { level: 3, name: 'İşi tamamla' })).toHaveFocus();
      expect(dialog.querySelector('.rv-sum')).toHaveTextContent(
        'İŞ-001 · Dorukkaya İnşaat A.Ş. · Sözleşme ₺1.250.000,50 · 3 satır',
      );
      expect(confirmItems(dialog)).toEqual([
        ['Tüm satırlar tahsil edildi: ₺1.250.000,50.', 'strong'],
        ['İş TAMAMLANDI olur; satırlarında tahsilat ve tahsilat geri alma yapılamaz.', ''],
        ['Bu işlem geri alınamaz. Yanlış girilmiş bir tahsilat varsa önce onu düzeltin.', 'warn'],
      ]);
      expect(
        within(dialog)
          .getAllByRole('button')
          .map((b) => b.textContent),
      ).toEqual(['Vazgeç', 'İşi tamamla']);
      expect(onOpenChange).toHaveBeenLastCalledWith(true);
    });

    it('özetteki tutar sunucunun lineSummary.collectedAmount değeridir; önyüz satırları toplamaz (yasak 7)', async () => {
      // Yapay veri: satırlar ₺1.250.000,50 eder, sunucu bilerek farklı tutar döndürür.
      const rendered = renderActions({
        ...JOB_001_ALL_COLLECTED,
        lineSummary: { ...JOB_001_ALL_COLLECTED.lineSummary, collectedAmount: '999.99' },
      });
      await rendered.user.click(screen.getByRole('button', { name: 'İşi tamamla' }));
      const dialog = await screen.findByRole('dialog', { name: 'İşi tamamla' });
      expect(dialog).toHaveTextContent('Tüm satırlar tahsil edildi: ₺999,99.');
    });

    it('onaylandığında iken sürümle POST gönderilir; "Tamamlanıyor…" sürerken düğmeler pasif, sonra sunucunun işi bildirilir (mockup #tamamla-kaydediliyor)', async () => {
      const response = deferred();
      const { dialog, user, requests, onTransitioned } = await openComplete(() => response.promise);

      await user.click(within(dialog).getByRole('button', { name: 'İşi tamamla' }));

      expect(within(dialog).getByRole('button', { name: 'Tamamlanıyor…' })).toBeDisabled();
      expect(within(dialog).getByRole('button', { name: 'Vazgeç' })).toBeDisabled();
      expect(dialog).toHaveAttribute('aria-busy', 'true');
      // Kaydedilirken Esc diyaloğu kapatmaz.
      await user.keyboard('{Escape}');
      expect(screen.getByRole('dialog')).toBeInTheDocument();

      response.resolve(json(200, JOB_001_COMPLETED));

      await waitFor(() => {
        expect(onTransitioned).toHaveBeenCalledWith(JOB_001_COMPLETED, 'completed');
      });
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
      expect(posts(requests)).toEqual([
        { method: 'POST', path: `/api/jobs/${JOB_001.id}/complete`, body: { version: 3 } },
      ]);
    });

    it('istek başarısız olduğunda iken bağlantı hatası gösterilir (odakta); yeniden denenebilir (mockup #tamamla-hata)', async () => {
      const { dialog, user, onTransitioned } = await openComplete(() => problem(500, 'Hata'));

      await user.click(within(dialog).getByRole('button', { name: 'İşi tamamla' }));

      const alert = await within(dialog).findByRole('alert');
      expect(alert).toHaveTextContent(COMPLETE_ERROR_MESSAGE);
      expect(alert).toHaveClass('cs-alert', 'cs-alert-danger');
      expect(alert).toHaveFocus();
      expect(alert).not.toHaveTextContent('500');
      expect(within(dialog).getByRole('button', { name: 'İşi tamamla' })).toBeEnabled();
      expect(onTransitioned).not.toHaveBeenCalled();
    });

    it.each(['job.concurrency_conflict', 'job.closed', 'job.has_open_lines'])(
      '409 %s geldiğinde iken çakışma görünümü "Kapat" ve "İşi yeniden aç" ile gösterilir; yeniden aç işi yeniden yükletir (mockup #tamamla-cakisma, Req 13)',
      async (code) => {
        const { dialog, user, onReload, onTransitioned } = await openComplete(() =>
          json(409, { title: 'Çakışma', status: 409, code }),
        );

        await user.click(within(dialog).getByRole('button', { name: 'İşi tamamla' }));

        const conflict = await screen.findByRole('dialog', { name: 'İş değişti' });
        expect(conflict).toHaveClass('qt-dialog');
        expect(conflict).not.toHaveClass('qt-dialog-wide');
        expect(within(conflict).getByRole('heading', { name: 'İş değişti' })).toHaveFocus();
        expect(within(conflict).getByRole('alert')).toHaveTextContent(COMPLETE_CONFLICT_MESSAGE);
        expect(
          within(conflict)
            .getAllByRole('button')
            .map((b) => b.textContent),
        ).toEqual(['Kapat', 'İşi yeniden aç']);

        await user.click(within(conflict).getByRole('button', { name: 'İşi yeniden aç' }));

        expect(onReload).toHaveBeenCalledTimes(1);
        expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
        expect(onTransitioned).not.toHaveBeenCalled();
      },
    );

    it('çakışmada "Kapat" seçildiğinde iken diyalog kapanır, odak açan düğmeye döner', async () => {
      const { dialog, user, trigger, onReload } = await openComplete(() =>
        json(409, { title: 'Çakışma', status: 409, code: 'job.concurrency_conflict' }),
      );
      await user.click(within(dialog).getByRole('button', { name: 'İşi tamamla' }));
      const conflict = await screen.findByRole('dialog', { name: 'İş değişti' });

      await user.click(within(conflict).getByRole('button', { name: 'Kapat' }));

      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
      expect(trigger).toHaveFocus();
      expect(onReload).not.toHaveBeenCalled();
    });

    it.each(['Vazgeç', 'Esc'])(
      '%s ile kapatıldığında iken hiçbir istek gönderilmez ve odak "İşi tamamla" düğmesine döner (Req 12, AC-9)',
      async (how) => {
        const { dialog, user, trigger, requests, onOpenChange } = await openComplete();

        if (how === 'Esc') await user.keyboard('{Escape}');
        else await user.click(within(dialog).getByRole('button', { name: 'Vazgeç' }));

        expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
        expect(trigger).toHaveFocus();
        expect(posts(requests)).toEqual([]);
        expect(onOpenChange).toHaveBeenLastCalledWith(false);
      },
    );

    it('yalnız klavyeyle iken açılır, odak tuzakta döner ve Enter ile tamamlanır (AC-11)', async () => {
      const { user, requests, onTransitioned } = renderActions(JOB_001_ALL_COLLECTED, () =>
        json(200, JOB_001_COMPLETED),
      );

      await user.tab();
      expect(screen.getByRole('button', { name: 'İşi tamamla' })).toHaveFocus();
      await user.keyboard('{Enter}');
      const dialog = await screen.findByRole('dialog', { name: 'İşi tamamla' });
      await user.tab();
      expect(within(dialog).getByRole('button', { name: 'Vazgeç' })).toHaveFocus();
      await user.tab();
      const submit = within(dialog).getByRole('button', { name: 'İşi tamamla' });
      expect(submit).toHaveFocus();
      // Tuzak: son öğeden Tab ilk öğeye döner, sayfaya çıkmaz.
      await user.tab();
      expect(within(dialog).getByRole('button', { name: 'Vazgeç' })).toHaveFocus();
      await user.tab({ shift: true });
      expect(submit).toHaveFocus();
      await user.keyboard('{Enter}');

      await waitFor(() => {
        expect(onTransitioned).toHaveBeenCalledWith(JOB_001_COMPLETED, 'completed');
      });
      expect(posts(requests)).toHaveLength(1);
    });
  });

  describe('iptal', () => {
    it('açıldığında iken özet, düşen ve kalan satırlar (sunucunun sayıları), uyarılar ve gerekçe alanı gösterilir; odak gerekçede (mockup #iptal-onay)', async () => {
      const { dialog } = await openCancel();

      expect(dialog).toHaveClass('qt-dialog', 'qt-dialog-wide');
      expect(dialog.querySelector('.rv-sum')).toHaveTextContent(
        'İŞ-001 · Dorukkaya İnşaat A.Ş. · Sözleşme ₺1.250.000,50 · 3 satır',
      );
      expect(confirmItems(dialog)).toEqual([
        [
          'Tahsil edilmemiş 2 satır (₺833.333,67) planlı gelirden, projeksiyondan ve geciken tahsilattan düşer; satırlar silinmez, İPTAL görünür.',
          'strong',
        ],
        ['Tahsil edilmiş 1 satır (₺416.666,83) gerçekleşmede kalır.', ''],
        ['İş İPTAL olur; satırlarında tahsilat ve tahsilat geri alma yapılamaz.', ''],
        ['Bu işlem geri alınamaz.', 'warn'],
      ]);
      const reason = reasonInput(dialog);
      expect(reason).toHaveFocus();
      expect(reason.tagName).toBe('TEXTAREA');
      expect(reason).toHaveAccessibleDescription(HINT);
      expect(reason).not.toHaveAttribute('aria-invalid');
    });

    it('tahsil edilmiş satır yokken iken "gerçekleşmede kalır" maddesi gösterilmez', async () => {
      const { dialog } = await openCancel(undefined, JOB_001);

      expect(confirmItems(dialog).map(([text]) => text)).toEqual([
        'Tahsil edilmemiş 3 satır (₺1.250.000,50) planlı gelirden, projeksiyondan ve geciken tahsilattan düşer; satırlar silinmez, İPTAL görünür.',
        'İş İPTAL olur; satırlarında tahsilat ve tahsilat geri alma yapılamaz.',
        'Bu işlem geri alınamaz.',
      ]);
    });

    describe('doğrulama', () => {
      it('gerekçe kuralı iken boş ve yalnız boşluk "İptal gerekçesini yazın.", 501 karakter "Gerekçe en fazla 500 karakter olabilir." olur; kırpılmış 500 karakter geçerlidir (AC-5)', () => {
        expect(validateCancelReason('')).toBe(REASON_REQUIRED_MESSAGE);
        expect(validateCancelReason('   \n\t ')).toBe(REASON_REQUIRED_MESSAGE);
        expect(validateCancelReason('a'.repeat(501))).toBe(REASON_TOO_LONG_MESSAGE);
        expect(validateCancelReason('a'.repeat(500))).toBeNull();
        expect(validateCancelReason(`  ${'a'.repeat(500)}  `)).toBeNull();
      });

      it.each([
        ['boş', '', REASON_REQUIRED_MESSAGE],
        ['yalnız boşluk', '    ', REASON_REQUIRED_MESSAGE],
        ['501 karakter', 'a'.repeat(501), REASON_TOO_LONG_MESSAGE],
      ])(
        '%s gerekçe gönderildiğinde iken istek gönderilmez; hata alanın yanında aria-invalid ve aria-describedby ile okunur, odak gerekçede (mockup #iptal-dogrulama-hatasi)',
        async (_, text, message) => {
          const { dialog, user, requests } = await openCancel();
          const reason = reasonInput(dialog);
          if (text !== '') await user.type(reason, text);

          await user.click(within(dialog).getByRole('button', { name: 'İşi iptal et' }));

          expect(reason).toHaveAttribute('aria-invalid', 'true');
          expect(reason).toHaveClass('is-invalid');
          expect(reason).toHaveAccessibleDescription(`${HINT} ${message}`);
          expect(within(dialog).getByText(message)).toHaveClass('cs-err');
          expect(reason).toHaveFocus();
          expect(posts(requests)).toEqual([]);

          // Yazınca hata kalkar.
          await user.type(reason, 'x');
          expect(reason).not.toHaveAttribute('aria-invalid');
        },
      );

      it('500 karakterlik gerekçe iken kabul edilir ve kırpılmış gönderilir', async () => {
        const { dialog, user, requests } = await openCancel(() => json(200, JOB_001_CANCELLED));
        const text = 'a'.repeat(500);
        const reason = reasonInput(dialog);
        await user.click(reason);
        await user.paste(`  ${text}  `);

        await user.click(within(dialog).getByRole('button', { name: 'İşi iptal et' }));

        await waitFor(() => {
          expect(posts(requests)).toHaveLength(1);
        });
        expect(posts(requests)[0]?.body).toEqual({ reason: text, version: 3 });
      });

      it('sunucu 400 errors.reason döndürdüğünde iken mesaj alanın yanında aynı biçimde gösterilir', async () => {
        const { dialog, user } = await openCancel(() =>
          json(400, {
            title: 'Doğrulama',
            status: 400,
            errors: { Reason: ['Gerekçe en fazla 500 karakter olabilir.'] },
          }),
        );
        const reason = reasonInput(dialog);
        await user.type(reason, CANCEL_REASON);

        await user.click(within(dialog).getByRole('button', { name: 'İşi iptal et' }));

        await waitFor(() => {
          expect(reason).toHaveAttribute('aria-invalid', 'true');
        });
        expect(reason).toHaveAccessibleDescription(`${HINT} ${REASON_TOO_LONG_MESSAGE}`);
        expect(reason).toHaveValue(CANCEL_REASON);
        expect(reason).toHaveFocus();
      });
    });

    it('onaylandığında iken kırpılmış gerekçe ve sürümle POST gönderilir; "İptal ediliyor…" sürerken düğmeler ve gerekçe pasif (mockup #iptal-kaydediliyor)', async () => {
      const response = deferred();
      const { dialog, user, requests, onTransitioned } = await openCancel(() => response.promise);
      const reason = reasonInput(dialog);
      await user.type(reason, `  ${CANCEL_REASON} `);

      await user.click(within(dialog).getByRole('button', { name: 'İşi iptal et' }));

      expect(within(dialog).getByRole('button', { name: 'İptal ediliyor…' })).toBeDisabled();
      expect(within(dialog).getByRole('button', { name: 'Vazgeç' })).toBeDisabled();
      expect(reason).toBeDisabled();
      expect(dialog).toHaveAttribute('aria-busy', 'true');

      response.resolve(json(200, JOB_001_CANCELLED));

      await waitFor(() => {
        expect(onTransitioned).toHaveBeenCalledWith(JOB_001_CANCELLED, 'cancelled');
      });
      expect(posts(requests)).toEqual([
        {
          method: 'POST',
          path: `/api/jobs/${JOB_001.id}/cancel`,
          body: { reason: CANCEL_REASON, version: 3 },
        },
      ]);
    });

    it('istek başarısız olduğunda iken bağlantı hatası gösterilir; gerekçe korunur (mockup #iptal-hata)', async () => {
      const { dialog, user } = await openCancel(() => problem(500, 'Hata'));
      const reason = reasonInput(dialog);
      await user.type(reason, CANCEL_REASON);

      await user.click(within(dialog).getByRole('button', { name: 'İşi iptal et' }));

      const alert = await within(dialog).findByRole('alert');
      expect(alert).toHaveTextContent(CANCEL_ERROR_MESSAGE);
      expect(alert).toHaveFocus();
      expect(reason).toHaveValue(CANCEL_REASON);
      expect(reason).toBeEnabled();
    });

    it('403 geldiğinde iken yetki mesajı gösterilir, bağlantı hatası değil', async () => {
      const { dialog, user } = await openCancel(() => problem(403, 'Yasak'));
      await user.type(reasonInput(dialog), CANCEL_REASON);

      await user.click(within(dialog).getByRole('button', { name: 'İşi iptal et' }));

      expect(await within(dialog).findByRole('alert')).toHaveTextContent(JOB_FORBIDDEN_MESSAGE);
    });

    it.each(['job.concurrency_conflict', 'job.closed'])(
      '409 %s geldiğinde iken "İş iptal edilmedi." çakışması gösterilir (mockup #iptal-cakisma)',
      async (code) => {
        const { dialog, user, onReload } = await openCancel(() =>
          json(409, { title: 'Çakışma', status: 409, code }),
        );
        await user.type(reasonInput(dialog), CANCEL_REASON);

        await user.click(within(dialog).getByRole('button', { name: 'İşi iptal et' }));

        const conflict = await screen.findByRole('dialog', { name: 'İş değişti' });
        expect(within(conflict).getByRole('alert')).toHaveTextContent(CANCEL_CONFLICT_MESSAGE);
        expect(within(conflict).getByRole('heading', { name: 'İş değişti' })).toHaveFocus();
        await user.click(within(conflict).getByRole('button', { name: 'İşi yeniden aç' }));
        expect(onReload).toHaveBeenCalledTimes(1);
      },
    );

    it.each(['Vazgeç', 'Esc'])(
      '%s ile kapatıldığında iken gerekçe yazılmış olsa da hiçbir istek gönderilmez; odak "İşi iptal et" düğmesine döner (Req 12, AC-9)',
      async (how) => {
        const { dialog, user, trigger, requests } = await openCancel();
        await user.type(reasonInput(dialog), CANCEL_REASON);

        if (how === 'Esc') await user.keyboard('{Escape}');
        else await user.click(within(dialog).getByRole('button', { name: 'Vazgeç' }));

        expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
        expect(trigger).toHaveFocus();
        expect(posts(requests)).toEqual([]);
      },
    );

    it('yalnız klavyeyle iken açılır, gerekçe yazılır ve gönderilir (AC-11)', async () => {
      const { user, onTransitioned } = renderActions(JOB_001_PARTLY_COLLECTED, () =>
        json(200, JOB_001_CANCELLED),
      );

      // Pasif "İşi tamamla" sekme sırasında değildir.
      await user.tab();
      expect(screen.getByRole('button', { name: 'İşi iptal et' })).toHaveFocus();
      await user.keyboard('{Enter}');
      const dialog = await screen.findByRole('dialog', { name: 'İşi iptal et' });
      expect(reasonInput(dialog)).toHaveFocus();
      await user.keyboard(CANCEL_REASON);
      await user.tab();
      await user.tab();
      expect(within(dialog).getByRole('button', { name: 'İşi iptal et' })).toHaveFocus();
      await user.keyboard('{Enter}');

      await waitFor(() => {
        expect(onTransitioned).toHaveBeenCalledWith(JOB_001_CANCELLED, 'cancelled');
      });
    });
  });
});

// Spec 0034 — "Sonlandır" düğmesi ve "Süresiz işi sonlandır" diyaloğu (Req 1–4, 8, 9; AC-1, AC-3,
// AC-9; mockup 0034 #is-suresiz-aktif, #sonlandir-*). Önizlemenin bütün sayıları, tutarları ve son ay
// sınırları sahte sunucudan gelir; önyüz hesaplamaz.
describe('süresiz işi sonlandırma (spec 0034)', () => {
  const HINT_COLLECTED = 'Tahsil edilmiş son ay (Kasım 2026) ile Kasım 2027 arası.';
  const PERIOD_ERROR = 'Son ay tahsil edilmiş son aydan (Kasım 2026) önce olamaz.';
  const MARCH_ITEMS = [
    [
      "Mart 2027'den sonraki 8 satır (₺360.000,00) plandan çıkar; yeni sözleşme tutarı ₺270.000,00 (6 satır).",
      'strong',
    ],
    ['Plan artık uzamaz; kalan satırlar tahsil edilince iş tamamlanabilir.', ''],
    ['Tahsil edilmiş 2 satır (₺90.000,00) değişmez.', ''],
    ['Bu işlem geri alınamaz.', 'warn'],
  ];

  beforeEach(() => {
    freezeClock();
    signIn();
  });

  /** Sahte sunucu: önizleme son aya göre (varsayılan Aralık ve Mart 2027), POST `end` yanıtı. */
  function endApi(options: { preview?: Handler; end?: Handler } = {}): Handler {
    return (request) => {
      const url = new URL(request.url);
      if (request.method === 'GET' && url.pathname.endsWith('/end-preview')) {
        if (options.preview !== undefined) return options.preview(request);
        const period = url.searchParams.get('endPeriod');
        return json(200, period === '2027-03' ? END_PREVIEW_2027_03 : END_PREVIEW_2026_12);
      }
      return options.end === undefined ? problem(500, 'Hata') : options.end(request);
    };
  }

  function previewQueries(requests: Recorded[]) {
    return requests
      .filter((r) => r.method === 'GET' && r.path.endsWith('/end-preview'))
      .map((r) => r.path);
  }

  /** GET isteklerinin `endPeriod`'ları (fetch casusundan; sıra korunur). */
  function previewPeriods(spy: ReturnType<typeof vi.fn>) {
    return spy.mock.calls
      .map(([request]) => new URL((request as Request).url))
      .filter((url) => url.pathname.endsWith('/end-preview'))
      .map((url) => url.searchParams.get('endPeriod'));
  }

  async function openEnd(handler: Handler = endApi(), job: unknown = JOB_006_OPEN_ENDED) {
    const rendered = renderActions(job, handler);
    const trigger = screen.getByRole('button', { name: 'Sonlandır' });
    await rendered.user.click(trigger);
    const dialog = await screen.findByRole('dialog', { name: 'Süresiz işi sonlandır' });
    const input = within(dialog).getByLabelText('Son ay');
    return { ...rendered, trigger, dialog, input };
  }

  async function selectMarch(dialog: HTMLElement, input: HTMLElement) {
    fireEvent.change(input, { target: { value: '2027-03' } });
    await waitFor(() => {
      expect(confirmItems(dialog)).toEqual(MARCH_ITEMS);
    });
  }

  describe('düğmeler (Req 1, 5, 8)', () => {
    it('sonlandırılmamış süresiz AKTİF işte iken "Sonlandır" ve "İşi iptal et" görünür, "İşi tamamla" yoktur (mockup #is-suresiz-aktif)', () => {
      renderActions(JOB_006_OPEN_ENDED);

      expect(screen.getAllByRole('button').map((b) => b.textContent)).toEqual([
        'Sonlandır',
        'İşi iptal et',
      ]);
      expect(screen.getByRole('button', { name: 'Sonlandır' })).toHaveAttribute('class', 'sk-btn');
      expect(screen.queryByText(/tahsil edilince tamamlanabilir/)).not.toBeInTheDocument();
    });

    it('sonlandırılmış süresiz işte iken "Sonlandır" yoktur; "İşi tamamla" tahsil bekleyen satır varken pasif ve açıklamalıdır (mockup #is-suresiz-sonlandirilmis)', () => {
      renderActions(JOB_006_ENDED);

      expect(screen.getAllByRole('button').map((b) => b.textContent)).toEqual([
        'İşi tamamla',
        'İşi iptal et',
      ]);
      const complete = screen.getByRole('button', { name: 'İşi tamamla' });
      expect(complete).toBeDisabled();
      expect(complete).toHaveAccessibleDescription(
        'Tüm satırlar tahsil edilince tamamlanabilir · 4 satır tahsil bekliyor',
      );
    });

    it('sonlandırılmış süresiz işin tüm satırları tahsil edilmişken iken "İşi tamamla" etkin ve birincildir (0031 kuralı)', () => {
      renderActions({
        ...JOB_006_ENDED,
        lineSummary: {
          collectedCount: 6,
          collectedAmount: '270000.00',
          openCount: 0,
          openAmount: '0.00',
        },
      });

      const complete = screen.getByRole('button', { name: 'İşi tamamla' });
      expect(complete).toBeEnabled();
      expect(complete).toHaveAttribute('class', 'sk-btn sk-btn-primary');
      expect(screen.queryByRole('button', { name: 'Sonlandır' })).not.toBeInTheDocument();
    });

    it.each([
      ['eşit taksitli', JOB_001],
      ['aylık tekrarlı (bitişli)', { ...JOB_006_OPEN_ENDED, template: 'recurring' }],
    ])('%s işte iken "Sonlandır" yoktur', (_, job) => {
      renderActions(job);

      expect(screen.queryByRole('button', { name: 'Sonlandır' })).not.toBeInTheDocument();
      expect(screen.getByRole('button', { name: 'İşi tamamla' })).toBeInTheDocument();
    });
  });

  describe('diyalog', () => {
    it('açıldığında iken özet, varsayılan son ay (kurumun bu ayı), sunucunun sınır ipucu ve önizlemesi gösterilir; odak başlıkta (mockup #sonlandir-onay)', async () => {
      const { dialog, input, requests, onOpenChange } = await openEnd();

      expect(dialog).toHaveAttribute('aria-modal', 'true');
      expect(dialog).toHaveClass('qt-dialog', 'qt-dialog-wide');
      expect(
        within(dialog).getByRole('heading', { level: 3, name: 'Süresiz işi sonlandır' }),
      ).toHaveFocus();
      expect(dialog.querySelector('.rv-sum')).toHaveTextContent(
        'İŞ-006 · Dorukkaya İnşaat A.Ş. · Planlanan ₺630.000,00 · 14 satır',
      );
      expect(input).toHaveAttribute('type', 'month');
      expect(input).toHaveValue('2026-12');
      await waitFor(() => {
        expect(confirmItems(dialog)[0]).toEqual([
          "Aralık 2026'dan sonraki 11 satır (₺495.000,00) plandan çıkar; yeni sözleşme tutarı ₺135.000,00 (3 satır).",
          'strong',
        ]);
      });
      expect(input).toHaveAccessibleDescription(HINT_COLLECTED);
      expect(input).not.toHaveAttribute('aria-invalid');
      expect(dialog.querySelector('[aria-live="polite"]')).toContainElement(
        within(dialog).getByRole('list'),
      );
      expect(previewQueries(requests)).toEqual([`/api/jobs/${JOB_006_OPEN_ENDED.id}/end-preview`]);
      expect(
        within(dialog)
          .getAllByRole('button')
          .map((b) => b.textContent),
      ).toEqual(['Vazgeç', 'Sonlandır']);
      expect(posts(requests)).toEqual([]);
      expect(onOpenChange).toHaveBeenLastCalledWith(true);
    });

    it('son ay değiştiğinde iken önizleme sunucudan güncellenir: Mart 2027 için mockup metinleri (AC-3)', async () => {
      const { dialog, input } = await openEnd();
      const spy = vi.mocked(fetch);
      await waitFor(() => {
        expect(within(dialog).getAllByRole('listitem')).toHaveLength(4);
      });

      await selectMarch(dialog, input);

      expect(input).toHaveAccessibleDescription(HINT_COLLECTED);
      expect(previewPeriods(spy)).toEqual(['2026-12', '2027-03']);
    });

    it('önizleme tutarları sunucunun dizeleridir; önyüz hesaplamaz (yasak 7)', async () => {
      // Yapay veri: tutarlar birbirini tutmaz, önyüz yalnız biçimlendirir.
      const { dialog } = await openEnd(
        endApi({
          preview: () =>
            json(200, {
              ...END_PREVIEW_2026_12,
              removedAmount: '1.10',
              newContractAmount: '2.20',
              collectedAmount: '3.30',
            }),
        }),
      );

      await waitFor(() => {
        expect(dialog).toHaveTextContent(
          "Aralık 2026'dan sonraki 11 satır (₺1,10) plandan çıkar; yeni sözleşme tutarı ₺2,20 (3 satır).",
        );
      });
      expect(dialog).toHaveTextContent('Tahsil edilmiş 2 satır (₺3,30) değişmez.');
    });

    it('son ay hızla değiştirildiğinde iken önizleme beklemeden sonra yalnız son ay için istenir (debounce)', async () => {
      const handler = endApi();
      const rendered = renderActions(JOB_006_OPEN_ENDED, handler);
      const spy = vi.mocked(fetch);
      await rendered.user.click(screen.getByRole('button', { name: 'Sonlandır' }));
      const dialog = await screen.findByRole('dialog', { name: 'Süresiz işi sonlandır' });
      const input = within(dialog).getByLabelText('Son ay');
      await waitFor(() => {
        expect(within(dialog).getAllByRole('listitem')).toHaveLength(4);
      });

      fireEvent.change(input, { target: { value: '2027-01' } });
      fireEvent.change(input, { target: { value: '2027-02' } });
      fireEvent.change(input, { target: { value: '2027-03' } });
      await waitFor(() => {
        expect(confirmItems(dialog)).toEqual(MARCH_ITEMS);
      });

      expect(previewPeriods(spy)).toEqual(['2026-12', '2027-03']);
    });

    it('eski önizleme yanıtı sonra geldiğinde iken atılır: son istek kazanır', async () => {
      const late = deferred();
      const { dialog, input } = await openEnd(
        endApi({
          preview: (request) => {
            const period = new URL(request.url).searchParams.get('endPeriod');
            if (period === '2027-01') return late.promise;
            return json(200, period === '2027-03' ? END_PREVIEW_2027_03 : END_PREVIEW_2026_12);
          },
        }),
      );
      const spy = vi.mocked(fetch);
      await waitFor(() => {
        expect(within(dialog).getAllByRole('listitem')).toHaveLength(4);
      });

      fireEvent.change(input, { target: { value: '2027-01' } });
      await waitFor(() => {
        expect(previewPeriods(spy)).toContain('2027-01');
      });
      fireEvent.change(input, { target: { value: '2027-03' } });
      await waitFor(() => {
        expect(confirmItems(dialog)).toEqual(MARCH_ITEMS);
      });
      late.resolve(json(200, { ...END_PREVIEW_2027_03, endPeriod: '2027-01', removedCount: 10 }));
      await new Promise((resolve) => setTimeout(resolve, 50));

      expect(confirmItems(dialog)).toEqual(MARCH_ITEMS);
    });

    it('son ay kurala uymadığında iken sunucunun mesajı alanın altında (aria-invalid, aria-describedby); önizleme yerine ipucu; "Sonlandır" istek göndermez (mockup #sonlandir-dogrulama-hatasi)', async () => {
      const { dialog, input, user, requests } = await openEnd(
        endApi({
          preview: (request) => {
            const period = new URL(request.url).searchParams.get('endPeriod');
            if (period === '2026-10') {
              return json(400, {
                title: 'Doğrulama',
                status: 400,
                errors: { endPeriod: [PERIOD_ERROR] },
              });
            }
            return json(200, END_PREVIEW_2026_12);
          },
        }),
      );
      await waitFor(() => {
        expect(within(dialog).getAllByRole('listitem')).toHaveLength(4);
      });

      fireEvent.change(input, { target: { value: '2026-10' } });

      await waitFor(() => {
        expect(input).toHaveAttribute('aria-invalid', 'true');
      });
      expect(input).toHaveClass('is-invalid');
      expect(input).toHaveAccessibleDescription(`${HINT_COLLECTED} ${PERIOD_ERROR}`);
      expect(within(dialog).queryByRole('list')).not.toBeInTheDocument();
      const live = dialog.querySelector('[aria-live="polite"]');
      expect(live).toHaveTextContent('Hatayı düzeltince önizleme görünür.');

      await user.click(within(dialog).getByRole('button', { name: 'Sonlandır' }));

      expect(input).toHaveFocus();
      expect(posts(requests)).toEqual([]);
    });

    it('önizleme seçili ay için hazır değilken iken "Sonlandır" istek göndermez', async () => {
      const pending = deferred();
      const { dialog, user, requests } = await openEnd(endApi({ preview: () => pending.promise }));

      await user.click(within(dialog).getByRole('button', { name: 'Sonlandır' }));

      expect(posts(requests)).toEqual([]);
      expect(screen.getByRole('dialog')).toBeInTheDocument();
    });

    it('önizleme hazır değilken (yükleniyor, bekleme, hata) iken "Sonlandır" aria-disabled ve "Önizleme bekleniyor." ile açıklanır; tıklanınca istek gitmez (review round 1 L-2)', async () => {
      const first = deferred();
      let fail = false;
      const { dialog, input, user, requests } = await openEnd(
        endApi({
          preview: (request) => {
            const period = new URL(request.url).searchParams.get('endPeriod');
            if (period === '2026-12') return first.promise;
            if (fail) return problem(500, 'Hata');
            return json(200, END_PREVIEW_2027_03);
          },
        }),
      );
      const submit = within(dialog).getByRole('button', { name: 'Sonlandır' });

      // Yükleniyor.
      expect(submit).toHaveAttribute('aria-disabled', 'true');
      expect(submit).toHaveAccessibleDescription('Önizleme bekleniyor.');
      await user.click(submit);
      expect(posts(requests)).toEqual([]);
      expect(screen.getByRole('dialog')).toBeInTheDocument();

      // Hazır: etkin, açıklama yok.
      first.resolve(json(200, END_PREVIEW_2026_12));
      await waitFor(() => {
        expect(submit).not.toHaveAttribute('aria-disabled');
      });
      expect(submit).not.toHaveAttribute('aria-describedby');
      expect(within(dialog).queryByText('Önizleme bekleniyor.')).not.toBeInTheDocument();

      // Son ay değişti, bekleme süresi dolmadı: yine pasif ve açıklamalı.
      fireEvent.change(input, { target: { value: '2027-03' } });
      expect(submit).toHaveAttribute('aria-disabled', 'true');
      expect(submit).toHaveAccessibleDescription('Önizleme bekleniyor.');
      await waitFor(() => {
        expect(confirmItems(dialog)).toEqual(MARCH_ITEMS);
      });
      expect(submit).not.toHaveAttribute('aria-disabled');

      // Önizleme hatası: pasif, açıklaması "Önizleme alınamadı." — bekleme metni yok (VERIFY round 1 Info-3); istek gitmez.
      fail = true;
      fireEvent.change(input, { target: { value: '2027-04' } });
      expect(await within(dialog).findByText('Önizleme alınamadı.')).toBeInTheDocument();
      expect(submit).toHaveAttribute('aria-disabled', 'true');
      expect(submit).toHaveAccessibleDescription('Önizleme alınamadı.');
      expect(within(dialog).queryByText('Önizleme bekleniyor.')).not.toBeInTheDocument();
      await user.click(submit);
      expect(posts(requests)).toEqual([]);
    });

    it('son ay alan hatasında iken "Sonlandır" aria-disabled, açıklaması "Önizleme bekleniyor." değil; tıklanınca odak alana (review round 1 L-2)', async () => {
      const { dialog, input, user, requests } = await openEnd(
        endApi({
          preview: () =>
            json(400, { title: 'Doğrulama', status: 400, errors: { endPeriod: [PERIOD_ERROR] } }),
        }),
      );
      await waitFor(() => {
        expect(input).toHaveAttribute('aria-invalid', 'true');
      });
      const submit = within(dialog).getByRole('button', { name: 'Sonlandır' });

      expect(submit).toHaveAttribute('aria-disabled', 'true');
      expect(submit).not.toHaveAttribute('aria-describedby');
      expect(within(dialog).queryByText('Önizleme bekleniyor.')).not.toBeInTheDocument();
      await user.click(submit);
      expect(input).toHaveFocus();
      expect(posts(requests)).toEqual([]);
    });

    it('önizleme alınamadığında iken mesaj ve "Yeniden dene" gösterilir; yeniden denenince önizleme görünür', async () => {
      let fail = true;
      const { dialog, user } = await openEnd(
        endApi({
          preview: () => (fail ? problem(500, 'Hata') : json(200, END_PREVIEW_2026_12)),
        }),
      );
      expect(await within(dialog).findByText('Önizleme alınamadı.')).toBeInTheDocument();
      fail = false;

      await user.click(within(dialog).getByRole('button', { name: 'Önizlemeyi yeniden dene' }));

      await waitFor(() => {
        expect(within(dialog).getAllByRole('listitem')).toHaveLength(4);
      });
    });

    it('onaylandığında iken {endPeriod, version} POST edilir; "Sonlandırılıyor…" sürerken alan ve düğmeler pasif, Esc kapatmaz; sonra sunucunun işi bildirilir (mockup #sonlandir-kaydediliyor)', async () => {
      const response = deferred();
      const { dialog, input, user, requests, onTransitioned } = await openEnd(
        endApi({ end: () => response.promise }),
      );
      await selectMarch(dialog, input);

      await user.click(within(dialog).getByRole('button', { name: 'Sonlandır' }));

      expect(within(dialog).getByRole('button', { name: 'Sonlandırılıyor…' })).toBeDisabled();
      expect(within(dialog).getByRole('button', { name: 'Vazgeç' })).toBeDisabled();
      expect(input).toBeDisabled();
      expect(dialog).toHaveAttribute('aria-busy', 'true');
      await user.keyboard('{Escape}');
      expect(screen.getByRole('dialog')).toBeInTheDocument();

      response.resolve(json(200, JOB_006_ENDED));

      await waitFor(() => {
        expect(onTransitioned).toHaveBeenCalledWith(JOB_006_ENDED, 'ended');
      });
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
      expect(posts(requests)).toEqual([
        {
          method: 'POST',
          path: `/api/jobs/${JOB_006_OPEN_ENDED.id}/end`,
          body: { endPeriod: '2027-03', version: 7 },
        },
      ]);
    });

    it('istek başarısız olduğunda iken bağlantı hatası gösterilir (odakta); son ay korunur, yeniden denenebilir (mockup #sonlandir-hata)', async () => {
      const { dialog, input, user, onTransitioned } = await openEnd(
        endApi({ end: () => problem(500, 'Hata') }),
      );
      await selectMarch(dialog, input);

      await user.click(within(dialog).getByRole('button', { name: 'Sonlandır' }));

      const alert = await within(dialog).findByRole('alert');
      expect(alert).toHaveTextContent(
        'İş sonlandırılamadı. Bağlantınızı kontrol edip tekrar deneyin.',
      );
      expect(alert).toHaveClass('cs-alert', 'cs-alert-danger');
      expect(alert).toHaveFocus();
      expect(input).toHaveValue('2027-03');
      expect(input).toBeEnabled();
      expect(confirmItems(dialog)).toEqual(MARCH_ITEMS);
      expect(within(dialog).getByRole('button', { name: 'Sonlandır' })).toBeEnabled();
      expect(onTransitioned).not.toHaveBeenCalled();

      // Sonraki önizleme yanıtı odağı uyarıya taşımaz: kullanıcı son ay alanında kalır.
      input.focus();
      fireEvent.change(input, { target: { value: '2026-12' } });
      await waitFor(() => {
        expect(dialog).toHaveTextContent("Aralık 2026'dan sonraki 11 satır");
      });
      expect(input).toHaveFocus();
    });

    it('sonlandırmada 400 endPeriod geldiğinde iken mesaj alanın altında, odak alanda; önizleme yerine ipucu', async () => {
      const message = 'Son ay en fazla Kasım 2027 olabilir.';
      const { dialog, input, user } = await openEnd(
        endApi({
          end: () =>
            json(400, { title: 'Doğrulama', status: 400, errors: { endPeriod: [message] } }),
        }),
      );
      await selectMarch(dialog, input);

      await user.click(within(dialog).getByRole('button', { name: 'Sonlandır' }));

      await waitFor(() => {
        expect(input).toHaveAttribute('aria-invalid', 'true');
      });
      expect(input).toHaveAccessibleDescription(`${HINT_COLLECTED} ${message}`);
      expect(input).toHaveFocus();
      expect(within(dialog).getByText('Hatayı düzeltince önizleme görünür.')).toBeInTheDocument();
    });

    it('403 geldiğinde iken yetki mesajı gösterilir, bağlantı hatası değil', async () => {
      const { dialog, input, user } = await openEnd(endApi({ end: () => problem(403, 'Yasak') }));
      await selectMarch(dialog, input);

      await user.click(within(dialog).getByRole('button', { name: 'Sonlandır' }));

      expect(await within(dialog).findByRole('alert')).toHaveTextContent(JOB_FORBIDDEN_MESSAGE);
    });

    it.each(['job.concurrency_conflict', 'job.closed', 'job.cannot_end'])(
      '409 %s geldiğinde iken "İş sonlandırılmadı." çakışması "Kapat" ve "İşi yeniden aç" ile gösterilir (mockup #sonlandir-cakisma, Req 9)',
      async (code) => {
        const { dialog, input, user, onReload, onTransitioned } = await openEnd(
          endApi({ end: () => json(409, { title: 'Çakışma', status: 409, code }) }),
        );
        await selectMarch(dialog, input);

        await user.click(within(dialog).getByRole('button', { name: 'Sonlandır' }));

        const conflict = await screen.findByRole('dialog', { name: 'İş değişti' });
        expect(conflict).not.toHaveClass('qt-dialog-wide');
        expect(within(conflict).getByRole('heading', { name: 'İş değişti' })).toHaveFocus();
        expect(within(conflict).getByRole('alert')).toHaveTextContent(
          'Bu iş siz işlem yaparken değişti. İş sonlandırılmadı.',
        );
        expect(
          within(conflict)
            .getAllByRole('button')
            .map((b) => b.textContent),
        ).toEqual(['Kapat', 'İşi yeniden aç']);

        await user.click(within(conflict).getByRole('button', { name: 'İşi yeniden aç' }));

        expect(onReload).toHaveBeenCalledTimes(1);
        expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
        expect(onTransitioned).not.toHaveBeenCalled();
      },
    );

    it.each([
      ['403', () => problem(403, 'Yasak'), JOB_FORBIDDEN_MESSAGE],
      [
        'endPeriod dışı alanla 400',
        () =>
          json(400, { title: 'Doğrulama', status: 400, errors: { version: ['Sürüm geçersiz.'] } }),
        'Sürüm geçersiz.',
      ],
    ])(
      'önizlemede %s geldiğinde iken önizleme hata durumu ve uyarı gösterilir; "Hatayı düzeltince önizleme görünür." gösterilmez (review round 1 L-3)',
      async (_, preview, message) => {
        const { dialog, input } = await openEnd(endApi({ preview }));

        expect(await within(dialog).findByText('Önizleme alınamadı.')).toBeInTheDocument();
        expect(
          within(dialog).getByRole('button', { name: 'Önizlemeyi yeniden dene' }),
        ).toBeInTheDocument();
        expect(within(dialog).getByRole('alert')).toHaveTextContent(message);
        expect(
          within(dialog).queryByText('Hatayı düzeltince önizleme görünür.'),
        ).not.toBeInTheDocument();
        expect(input).not.toHaveAttribute('aria-invalid');
        expect(within(dialog).getByRole('button', { name: 'Sonlandır' })).toHaveAttribute(
          'aria-disabled',
          'true',
        );
      },
    );

    it('önizlemede 409 job.cannot_end geldiğinde iken çakışma görünümü gösterilir', async () => {
      await openEnd(
        endApi({
          preview: () => json(409, { title: 'Çakışma', status: 409, code: 'job.cannot_end' }),
        }),
      );

      const conflict = await screen.findByRole('dialog', { name: 'İş değişti' });
      expect(within(conflict).getByRole('alert')).toHaveTextContent(
        'Bu iş siz işlem yaparken değişti. İş sonlandırılmadı.',
      );
    });

    it('çakışmada "Kapat" seçildiğinde iken diyalog kapanır, odak "Sonlandır" düğmesine döner', async () => {
      const { dialog, input, user, trigger, onReload } = await openEnd(
        endApi({
          end: () => json(409, { title: 'Çakışma', status: 409, code: 'job.concurrency_conflict' }),
        }),
      );
      await selectMarch(dialog, input);
      await user.click(within(dialog).getByRole('button', { name: 'Sonlandır' }));
      const conflict = await screen.findByRole('dialog', { name: 'İş değişti' });

      await user.click(within(conflict).getByRole('button', { name: 'Kapat' }));

      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
      expect(trigger).toHaveFocus();
      expect(onReload).not.toHaveBeenCalled();
    });

    it.each(['Vazgeç', 'Esc'])(
      '%s ile kapatıldığında iken hiçbir şey yazılmaz ve odak "Sonlandır" düğmesine döner',
      async (how) => {
        const { dialog, input, user, trigger, requests, onOpenChange } = await openEnd();
        await selectMarch(dialog, input);

        if (how === 'Esc') await user.keyboard('{Escape}');
        else await user.click(within(dialog).getByRole('button', { name: 'Vazgeç' }));

        expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
        expect(trigger).toHaveFocus();
        expect(posts(requests)).toEqual([]);
        expect(onOpenChange).toHaveBeenLastCalledWith(false);
      },
    );

    it('yalnız klavyeyle iken açılır, odak tuzakta döner ve Enter ile sonlandırılır (AC-9)', async () => {
      const { user, requests, onTransitioned } = renderActions(
        JOB_006_OPEN_ENDED,
        endApi({ end: () => json(200, JOB_006_ENDED) }),
      );

      await user.tab();
      expect(screen.getByRole('button', { name: 'Sonlandır' })).toHaveFocus();
      await user.keyboard('{Enter}');
      const dialog = await screen.findByRole('dialog', { name: 'Süresiz işi sonlandır' });
      await waitFor(() => {
        expect(within(dialog).getAllByRole('listitem')).toHaveLength(4);
      });
      await user.tab();
      expect(within(dialog).getByLabelText('Son ay')).toHaveFocus();
      await user.tab();
      expect(within(dialog).getByRole('button', { name: 'Vazgeç' })).toHaveFocus();
      await user.tab();
      const submit = within(dialog).getByRole('button', { name: 'Sonlandır' });
      expect(submit).toHaveFocus();
      // Tuzak: son öğeden Tab ilk öğeye döner, sayfaya çıkmaz.
      await user.tab();
      expect(within(dialog).getByLabelText('Son ay')).toHaveFocus();
      await user.tab({ shift: true });
      expect(submit).toHaveFocus();
      await user.keyboard('{Enter}');

      await waitFor(() => {
        expect(onTransitioned).toHaveBeenCalledWith(JOB_006_ENDED, 'ended');
      });
      expect(posts(requests)).toEqual([
        {
          method: 'POST',
          path: `/api/jobs/${JOB_006_OPEN_ENDED.id}/end`,
          body: { endPeriod: '2026-12', version: 7 },
        },
      ]);
    });
  });

  describe('metin yardımcıları', () => {
    it('sınır ipucu: tahsilat varsa "Tahsil edilmiş son ay", yoksa ve en erken başlangıçsa "Başlangıç dönemi", değilse genel ifade (Req 2)', () => {
      expect(endBoundsHint(END_PREVIEW_2027_03, '2026-10')).toBe(HINT_COLLECTED);
      const none = { ...END_PREVIEW_2027_03, collectedCount: 0, collectedAmount: '0.00' };
      expect(endBoundsHint({ ...none, earliestPeriod: '2026-10' }, '2026-10')).toBe(
        'Başlangıç dönemi (Ekim 2026) ile Kasım 2027 arası.',
      );
      expect(endBoundsHint({ ...none, earliestPeriod: '2026-11' }, '2026-10')).toBe(
        'Kasım 2026 ile Kasım 2027 arası.',
      );
    });

    it('tahsil edilmiş satır yokken iken "Tahsil edilmiş … değişmez" maddesi gösterilmez', async () => {
      const { dialog } = await openEnd(
        endApi({
          preview: () =>
            json(200, { ...END_PREVIEW_2026_12, collectedCount: 0, collectedAmount: '0.00' }),
        }),
      );

      await waitFor(() => {
        expect(within(dialog).getAllByRole('listitem')).toHaveLength(3);
      });
      expect(dialog).not.toHaveTextContent('Tahsil edilmiş 0 satır');
    });

    it.each([
      ['2027-03', "Mart 2027'den"],
      ['2026-12', "Aralık 2026'dan"],
      ['2025-05', "Mayıs 2025'ten"],
      ['2030-01', "Ocak 2030'dan"],
      ['2040-01', "Ocak 2040'tan"],
      ['2029-07', "Temmuz 2029'dan"],
    ])('%s → %s (çıkma hâli eki)', (period, expected) => {
      expect(periodAblative(period)).toBe(expected);
    });
  });
});
