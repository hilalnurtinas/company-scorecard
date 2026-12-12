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
- **B-23** — ANEW selftest residue testleri CI runner'ında kararsız: init'in (parent 1) başlattığı sistem süreci (`/sbin/fstrim`) run 1'de survivor sayılıyor, "a process from outside check does not fail it" ve "… the verdict is clean" kırmızı (2/695) — Source: spec 0017, review round 2 (CI run 48795771312, doctor işi, Self-test) — Severity: Low
  — Recommendation: ANEW çekirdeği (`scripts/residue`, `scripts/selftest`) yerelde yamanmaz (`docs/conventions.md` Known trap); upstream'e bildirilsin (init/launchd'nin başlattığı ve check'ten önce var olmayan sistem süreçleri survivor sayılmasın ya da öz-test bunlara karşı yalıtılsın); düzelince ANEW yükseltmesiyle kapanır — Deferred by: hilalnurtinas, 2026-12-11, ANEW çekirdeği, 0017 kapsamı dışı
- **B-24** — Aynı önerinin eşzamanlı bir onayı ve bir "Bu ay atla"sı ikisi de başarılı olur (gider ve atlama kaydı birlikte) — Source: spec 0019, review round 1 L-5 (c) (src/Persistence/Repositories/ExpenseRepository.cs:157) — Severity: Low
  — Recommendation: atlama ve onayı aynı kural-ay kilidine bağlamak (ör. `SELECT … FOR UPDATE` kural satırında) ya da atlamada gider varsa atlamayı reddetmek; zararsız (gider görünür, atlama yalnız öneriyi gizler) — Deferred by: auto (ADR-0002), 2026-12-12, zararsız yarış; ayrı iş
- **B-26** — Excel aktarımında 10.000 satırlık, 10 ya da daha çok farklı metin sütunlu geniş dosya "Dosya okunamadı" ile reddedilir (paylaşılan dize sınırı 100.000; 13+ sütunda 10 MB açılmış içerik sınırı) — Source: spec 0021, review round 5 L-1 (src/Application/Common/Import/ISpreadsheetReader.cs, `SpreadsheetLimits.Default`) — Severity: Low
  — Recommendation: paylaşılan dizeleri yalnız sayfanın başvurduğu en büyük indekse kadar say ya da sınırı satır × 16 sütuna ölçekle (toplam karakter 5 M sınırı kalır); sınır aşımında "Dosyada çok fazla sütun ya da metin var" gibi doğru ileti; 10.000 × N sütun testi; ya da kapsamı spec ve panel yardım metnine yaz (≈ 8 metin sütunu) — Deferred by: auto (ADR-0002), 2026-12-12, R-06 sınırı (dört fix turu geçti; güvenlik değil işlev sınırı)
- **B-27** — Excel aktarımının KVKK log testi telefon değerini denetlemiyor (yalnız yetkili kişi, e-posta, dosya adı ve bozuk e-posta); aktarımda telefonu loglamak testi yeşil bırakır — Source: spec 0021, VERIFY round 1 F-1 (tests/WebAPI.IntegrationTests/Imports/CustomerImportAccessTests.cs, `SalesImport_OwnTenantOnly_PersonalDataNotLogged`) — Severity: Low
  — Recommendation: aktarılan ve bozuk telefonu işaretçiden türet (`0532 {işaretçi rakamları}`), log iddiasına ekle; kod bugün telefonu loglamıyor (gerçek api.log'da 0 eşleşme) — Deferred by: auto (ADR-0002), 2026-12-12, R-06 sınırı (dört fix turu geçti; yalnız test kapsamı)
- **B-28** — Excel aktarım panelinde gizli dosya girişi DOM'da "Şablonu indir"den önce: klavye sırası görsel sırayla uyuşmuyor (WCAG 2.4.3) — Source: spec 0021, VERIFY round 1 F-2 (web/src/customers/CustomerImportPanel.tsx, `{picker}`) — Severity: Low
  — Recommendation: `{picker}` öğesini "Şablonu indir" bloğundan sonra, `.ix-drop`'un hemen önüne taşı (kardeş seçici aynı ebeveynde çalışmaya devam eder); panel açılınca başlığa odak / `scrollIntoView` (0021 VERIFY O-1; 0022 VERIFY F-1: mobilde panel ~2.800 px aşağıda açılıyor, ortak `web/src/imports/ImportPanel.tsx` — müşteri ve teklif panelinde) — Deferred by: auto (ADR-0002), 2026-12-12, R-06 sınırı (dört fix turu geçti; erişilebilirlik iyileştirmesi)
- **B-29** — Eşzamanlı iki teklif aktarımı olası tekrar denetimini birlikte geçer (denetim zincir transaction'ından ve sayaç kilidinden önce): aynı dosya iki sekmeden aynı anda gönderilirse iki takım teklif onaysız yazılır — Source: spec 0022, review round 1 L-2 (src/Application/Features/Imports/Quotes/QuoteImportCommands.cs) — Severity: Low
  — Recommendation: olası tekrar denetimini sayaç satırı kilitlendikten sonra, transaction içinde yeniden yap; ardışık yüklemede uyarı doğru çalışıyor, önyüzde "Aktar" istek sürerken pasif — Deferred by: auto (ADR-0002), 2026-12-12, zararsız yarış (veri kaybı yok, teklifler VAZGEÇİLDİ ile kapatılabilir); ayrı iş
- **B-30** — Teklif aktarımında Konu ya da Not sütununa yazılmış sayı hücresi 17 basamaklı ham metinle saklanır (4,1 → `4.0999999999999996`, nokta ayırıcıyla); ayrıca `IsDateFormatCode` için negatif durum testleri yok ve `QuoteImportValidation` içindeki yorum "EnsureAssigneeAsync ile aynı" diyor (tekli yol 400, aktarım 403) — Source: spec 0022, review round 2 L-1, I-1, I-2 (src/Application/Features/Imports/Quotes/QuoteImportValidation.cs:212, 216, 119; src/Infrastructure/Import/OpenXmlSpreadsheetReader.cs `IsDateFormatCode`) — Severity: Low
  — Recommendation: metin alanlarında Number hücresini `(decimal)double` + tr-TR ile metne çevir; `IsDateFormatCode` için `[Theory]` (mm:ss, [h]:mm:ss, 0.00"d", #,##0 "TL", [Red]0.00, General → false); yorumu "aynı değişmez; aktarımda 403" yap. 0021'den beri var, düşük olasılıklı — Deferred by: hilalnurtinas (önceden onay), 2026-12-12, ayrı küçük iş (yeni fix turu hassas alanda yeniden review gerektirir)
- **B-31** — Süre ölçen hacim testleri paylaşımlı GitHub runner'larında sınırın kıyısında ve ara ara kırmızı: PR #29'da `QuoteImportAccessTests.TenThousandRows_Under15s` 15,20 sn (performans düzeltildi, spec 0022 A-3) ve `RevenueLineListTests.ListRevenueLines_5000Lines_Under2s` 2,24 sn; aynı commit'in push çalışmaları yeşil — Source: spec 0022, PR #29 CI (runs 49015464324, 49017313885) — Severity: Low
  — Recommendation: hacim testlerini CI'da ölçüm biçimiyle sağlamlaştır (ısınmadan sonra birkaç ölçümün ortancası; ya da CI'da sınır × runner katsayısı ayrı bir yapılandırmayla) — kabul ölçütleri geliştirme makinesindeki hedefler olarak kalır; ya da hacim testlerini ayrı bir CI işine al ve yeniden denemeyle koş — Deferred by: hilalnurtinas (önceden onay), 2026-12-12, test altyapısı işi; ürün davranışı değişmez
