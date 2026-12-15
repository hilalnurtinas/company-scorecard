// Spec 0031 — "İşi tamamla" ve "İşi iptal et" düğmeleri ve diyalogları (Req 3, 4, 5, 12, 13; AC-5
// doğrulama, AC-9 diyalog durumları, AC-11 klavye; mockup 0031 #tamamla-*, #iptal-*). Satır sayıları
// ve tutarlar sahte sunucunun `lineSummary`'sinden gelir; önyüz saymaz, toplamaz.
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { Job } from '../api/client';
import { deferred, json, mockFetch, problem, type Handler } from '../test/fetch';
import {
  CANCEL_REASON,
  DORUKKAYA,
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
  JobTransitionActions,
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
