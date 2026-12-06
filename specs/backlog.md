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
- **B-4** — R-06 durmasından sonra `scripts/status` "FIX ROUND" (fix-4) önerir; `docs/process.md` R-06 durmasının kaydını ve status çevirisini vermiyor — Source: spec 0001, VERIFY round 2 (docs/process.md:58-64, :89-90) — Severity: Low
  — Recommendation: R-06 durmasının Note biçimini ekle; "status FIX ROUND gösterse de R-06 kararı insanda" notu — Deferred by: hilalnurtinas, 2026-12-06, R-06 sınırı (3 fix turu doldu)
- **B-5** — Backlog kaydı biçiminde `R-06 sınırı` gerekçesi yok; `Source: review round <n>` hangi turu gösterir belirsiz — Source: spec 0001, VERIFY round 2 (docs/process.md:96) — Severity: Low
  — Recommendation: gerekçe "<2 turda çözülmedi | R-06 sınırı>"; Source'un ertelendiği turu gösterdiğini tanımla — Deferred by: hilalnurtinas, 2026-12-06, R-06 sınırı (3 fix turu doldu)
- **B-6** — "`fix-4` yoktur" ile R-06 ramp'inin "continue" seçeneği ilişkisi belirsiz — Source: spec 0001, VERIFY round 2 (docs/process.md:61, prompts/recovery/fix-loop-limit.md) — Severity: Low
  — Recommendation: "continue = insanın açtığı ek tur; otomatik değil" — Deferred by: hilalnurtinas, 2026-12-06, R-06 sınırı (3 fix turu doldu)
- **B-7** — Şiddet yükseltmesi için ölçüt yok — Source: spec 0001, VERIFY round 2 (docs/process.md:28-32) — Severity: Info
  — Recommendation: "hassas alan kuralı ihlali en az Medium" gibi ipucu — Deferred by: hilalnurtinas, 2026-12-06, R-06 sınırı (3 fix turu doldu)
- **B-8** — fix-3'ün oluşturduğu uzun satırlar — Source: spec 0001, VERIFY round 2 (docs/process.md:17, :47, :104) — Severity: Info
  — Recommendation: satırları ≤100 karaktere yeniden kır — Deferred by: hilalnurtinas, 2026-12-06, R-06 sınırı (3 fix turu doldu)
