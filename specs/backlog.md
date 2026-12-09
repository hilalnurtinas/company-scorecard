# Backlog — deferred findings

Findings a human triaged as **defer**: real, but fixed later by decision (`workflows/feature-development.md`,
step 7). Nothing lands here without that decision; noise is rejected in the triage record, not parked here.

- A criterion moved out at the ship gate (R-08, `→ moved to B-<n>`) lands here too, by the
  human's ship decision; the entry names the spec and criterion.
- One entry per finding, newest last. Delete the entry in the commit of the work that closes it.
- An entry that grows into new behavior becomes a spec (`specs/active/`), not a fix.

<!-- Format (labels stay English):
- **B-<n>** — <finding, one line> — Source: spec <NNNN>, review round <n> (<file:line>) — Severity: <…>
  — Recommendation: <the reviewer's action> — Deferred by: <name>, <YYYY-MM-DD>, <why>
  A decision deferred at bootstrap (its REPORT) uses Source: bootstrap <YYYY-MM-DD>.
-->

- **B-1** — Gelir dışı hedef metrikleri (yeni iş sayısı, marj, tahsilat oranı) — Source: bootstrap 2026-12-06 (domain brief §9) — Severity: low
  — Recommendation: v1 modelinde `Target.metric` alanı genişlemeye açık kurulsun; metrikler pilot geri bildirimiyle v2'de — Deferred by: hilalnurtinas, 2026-12-06, v1 tek metrikle (tahsil edilen gelir) çıkar
- **B-2** — Fiyatlandırma: kurum başı sabit mi, kullanıcı başı mı — Source: bootstrap 2026-12-06 (domain brief §9) — Severity: low
  — Recommendation: satış kararı; kodu etkilemez, faturalama gelene kadar beklesin — Deferred by: hilalnurtinas, 2026-12-06, ürün/satış kararı
- **B-3** — KDV dahil (brüt) gösterim tercihi — Source: bootstrap 2026-12-06 (domain brief §9) — Severity: low
  — Recommendation: v1 KDV hariç (BR-15); pilot talebi gelirse kurum ayarı olarak spec'lensin — Deferred by: hilalnurtinas, 2026-12-06, muhasebe ayrımını zayıflatma riski
- **B-9** — `git branch -d`'nin hangi ağaçtan koşulacağı yazılı değil; ana ağaç özellik dalında değilken "not fully merged" reddi — Source: spec 0002, VERIFY round 1 (docs/process.md:183-188) — Severity: Low
  — Recommendation: `git -C <birleştirme ağacı> branch -d …` yazılsın — Deferred by: auto (ADR-0002), 2026-12-06, R-06 sınırı
- **B-10** — "Bağımsız spec'ler paralel yürürken" tetikleyicisi tanımsız (birleştirme ağacı seçimi buna bağlı) — Source: spec 0002, VERIFY round 1 (docs/process.md:159-161) — Severity: Low
  — Recommendation: tetikleyici açıkça yazılsın (ör. başka bir spec In progress iken) — Deferred by: auto (ADR-0002), 2026-12-06, R-06 sınırı
- **B-11** — Zincirin "In progress" commit'i için plan referansı biçimi tanımsız — Source: spec 0002, VERIFY round 1 (docs/process.md:178-180) — Severity: Info
  — Recommendation: biçim yazılsın (ör. `[plan NNNN/build]`) — Deferred by: auto (ADR-0002), 2026-12-06, R-06 sınırı
- **B-13** — Küme ihlali sonrası devam yolu yazılı değil (diğer gruplar, ayrıklığın yeniden kontrolü) — Source: spec 0002, VERIFY round 2 (docs/process.md:177-178) — Severity: Info
  — Recommendation: "diğer gruplar devam eder; Amendment kümeyi genişletirse ayrıklık yeniden kontrol edilir; devam yolu Çakışma'daki gibi" — Deferred by: auto (ADR-0002), 2026-12-06, R-06 sınırı
- **B-14** — Giriş yanıt süresi farkıyla kayıtlı e-posta tespiti (kullanıcı numaralandırma) — Source: spec 0004 self-critique (G6) — Severity: Low
  — Recommendation: giriş hız sınırı ve OTP ile birlikte güvenlik spec'inde sabit süreli doğrulama — Deferred by: hilalnurtinas, 2026-12-06, walking skeleton kapsam dışı
- **B-15** — Node 22 → Node 24 LTS geçişi (Node 22 desteği Nisan 2027'de biter) — Source: spec 0004 plan R2 — Severity: Low
  — Recommendation: `brew install node@24`, `check.conf` requires ≥ 24, `docs/conventions.md` sürüm satırı — Deferred by: hilalnurtinas, 2026-12-06, iskelet mevcut Node 22 ile
- **B-16** — Mobilde (≤560 px) yan menü şeridi içerik kısaldıkça uzuyor (hata durumunda ekranın ~%36'sı); mockup'ta da aynı — Source: spec 0004, VERIFY round 1 (web/src/styles/bundle.css:48-50, web/src/styles/app.css:99-101) — Severity: Low
  — Recommendation: tasarım sistemi `bundle.css` mobil kuralına `grid-template-rows: auto 1fr` (ya da `align-content: start`); mockup yeni spec'te birlikte düzeltilsin (R-08) — Deferred by: hilalnurtinas, 2026-12-06, onaylı mockup'la uyumlu, AC-7 ihlali değil
- **B-17** — Plan 0005 criterion ↔ test map'inde AC-5 satırı `UpdateCustomer_StaleVersionPastPreCheck_RejectedByRowVersion` testini adlandırmıyor — Source: spec 0005, review round 4 (specs/plans/0005-plan.md:99) — Severity: Info
  — Recommendation: AC-5 satırına yeni test adını ekleyin (belge-yalnız) — Deferred by: auto (ADR-0002), 2026-12-08, R-06 sınırı
- **B-18** — Teklifler listesinde müşteriye süzülmüş boş durumdaki "Yeni teklif" düğmesinin panel yok (görünür) ve panel açık (gizli) dalları testsiz — Source: spec 0006, review round 4 (web/src/quotes/QuotesPage.tsx:183) — Severity: Low
  — Recommendation: `QuotesPage.test.tsx`'e owner/sales rolüyle iki test: `CINAR_PATH`'te boş durumda "Yeni teklif" görünür ve `${CINAR_PATH}/yeni`'ye gider; `${CINAR_PATH}/yeni`'de boş durumda düğme yok — Deferred by: auto (ADR-0002), 2026-12-08, R-06 sınırı
- **B-19** — Kurum silme (KVKK) event_log ve (spec 0008 ile) teklif sürümleri append-only tetikleyicilerine takılır (FK ON DELETE CASCADE satır tetikleyicisini çalıştırır) — Source: spec 0007, review round 1 (src/Persistence/Migrations/20261208094302_AddQuoteTransitionsAndEventLog.cs:133) — Severity: Medium
  — Recommendation: kurum silme yolu ADR ile tasarlansın (ör. tetikleyici yalnız ayrıcalıklı bir purge fonksiyonunun SET LOCAL ile açtığı oturum ayarında DELETE'e izin verir) — Deferred by: auto (ADR-0002), 2026-12-08, kurum silme özelliği yok; kayıt M-3 düzeltmesi

- **B-20** — Teklif formunda (TASLAK ve REVİZYONDA) tutar alanı kuruşlu gösterilir ("120.000,00"); mockup ve BR-15 varsayılanı kuruşsuz ("120.000") — Source: spec 0008, VERIFY round 1 (web/src/quotes/QuotePanel.tsx:746) — Severity: Low
  — Recommendation: kuruşsuz form gösterimini ayrı bir CHANGE olarak değerlendir (0006 `toAmountInput` davranışı ve `RevisionPanel.test.tsx:285` beklentisi değişir) — Deferred by: hilalnurtinas, 2026-12-09, ship kararı (0006'dan kalma, 0008 kapsamı dışı)

- **B-21** — Salt okunur rolde Teklifler listesindeki not süzgeçlerin altında, mockup'ta üstünde — Source: spec 0008, VERIFY round 1 (web/src/quotes/QuotesPage.tsx:157) — Severity: Info
  — Recommendation: notu mockup'taki gibi süzgeçlerin üstüne taşı — Deferred by: hilalnurtinas, 2026-12-09, ship kararı (0006'dan kalma, 0008 kapsamı dışı)

- **B-22** — `useFocusOnMount` (başlığa odak) pasif `useEffect`'te; yeni teklif paneliyle aynı yarış (async çizimden sonra bir görev boyunca odaksız an), testler bugün tesadüfi ek bekleme sayesinde dalgalanmıyor; aynı formda iki odak yolu farklı zamanlamada — Source: fix/ci-48241831206, review round 1 (web/src/quotes/QuotePanel.tsx:213, web/src/customers/CustomerPanel.tsx:145) — Severity: Low
  — Recommendation: iki dosyada `useFocusOnMount`'ı `useLayoutEffect`'e çevir; bir başlık-odak paneli için MutationObserver tekrar üretme testi ekle (ayrı bug fix) — Deferred by: hilalnurtinas, 2026-12-09, bu düzeltmenin kapsamını genişletmemek için

