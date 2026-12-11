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
- **B-14** — Giriş yanıt süresi farkıyla kayıtlı e-posta tespiti (kullanıcı numaralandırma) — Source: spec 0004 self-critique (G6) — Severity: Low
  — Recommendation: giriş hız sınırı ve OTP ile birlikte güvenlik spec'inde sabit süreli doğrulama — Deferred by: hilalnurtinas, 2026-12-06, walking skeleton kapsam dışı
- **B-15** — Node 22 → Node 24 LTS geçişi (Node 22 desteği Nisan 2027'de biter) — Source: spec 0004 plan R2 — Severity: Low
  — Recommendation: `brew install node@24`, `check.conf` requires ≥ 24, `docs/conventions.md` sürüm satırı — Deferred by: hilalnurtinas, 2026-12-06, iskelet mevcut Node 22 ile
- **B-19** — Kurum silme (KVKK) event_log ve (spec 0008 ile) teklif sürümleri append-only tetikleyicilerine takılır (FK ON DELETE CASCADE satır tetikleyicisini çalıştırır) — Source: spec 0007, review round 1 (src/Persistence/Migrations/20261208094302_AddQuoteTransitionsAndEventLog.cs:133) — Severity: Medium
  — Recommendation: kurum silme yolu ADR ile tasarlansın (ör. tetikleyici yalnız ayrıcalıklı bir purge fonksiyonunun SET LOCAL ile açtığı oturum ayarında DELETE'e izin verir) — Deferred by: auto (ADR-0002), 2026-12-08, kurum silme özelliği yok; kayıt M-3 düzeltmesi
- **B-20** — JobSection testleri Toplam'ın kaynağını sabitlemiyor: her fixture'da sözleşme tutarı satır toplamına eşit, önyüzde `lines.reduce` gerilemesi (yasak 7) testlerden geçer — Source: spec 0012, review round 4 (web/src/quotes/JobSection.test.tsx:150) — Severity: Low
  — Recommendation: JobSection.test.tsx'e `contractAmount` satır toplamından farklı (ör. satırlar 1.250.000,50, `contractAmount: '1250000.51'`) yapay bir fixture ile Toplam hücresinin `₺1.250.000,51` gösterdiğini doğrulayan küçük bir test; adı amacın BR-8 senaryosu değil Toplam'ın kaynağını sabitlemek olduğunu söylesin (yasak 7). Üretim kodu değişmez. — Deferred by: auto (ADR-0002), 2026-12-10, R-06 sınırı
- **B-21** — Geliştirme tohumu boş veritabanında açılışta çöküyor: `SeedTargetsAsync` +03:00 ofsetli `DateTimeOffset`'i timestamptz'e yazıyor (Npgsql yalnız UTC kabul eder; Known trap 1) — Source: spec 0016, VERIFY round 1 (src/Persistence/Seed/DevelopmentDataSeeder.cs:465) — Severity: Low
  — Recommendation: 0015 tohumunun zamanları `.ToUniversalTime()` ile UTC'ye çevrilsin; ayrı `/fix-bug` (0016 diff'inde değil, plan R11 tohuma dokunmayı dışarıda bıraktı) — Deferred by: auto (ADR-0002), 2026-12-11, 0016 kapsamı dışı (0015 kaynaklı; bug-fix akışında triyaj insanda)
