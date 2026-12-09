# Spec 0008 — Teklif revizyon zinciri

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0008-plan.md`
- Self-critique: done

## Intent
Satış sorumlusu, müşteriyle pazarlık sürerken gönderilmiş bir teklifi yeni bir sürümle (R1, R2, …)
revize etmek istiyor; eski sürümler silinmez ve değişmez (BR-3). Kullanıcı GÖNDERİLDİ teklifi
revizyona açar (REVİZYONDA, son sürümün kopyası olarak yeni taslak sürüm), sürümü düzenler ve
gönderim tarihiyle gönderir (yeniden GÖNDERİLDİ, sürüm donar); revizyondayken teklifi kaybedildi ya
da vazgeçildi olarak da kapatabilir. Liste, özet ve panel geçerli sürümü (son gönderilmiş sürüm)
gösterir; panelde sürüm geçmişi okunur. Başarı: sürüm numaraları boşluksuz artar, gönderilmiş hiçbir
sürüm değişmez, her revizyon adımı olay kaydına yazılır, açık hat toplamı müşteriye gitmiş tutarı
sayar. Bilinçli olarak yapılmayan: KAZANILDI ve işe dönüştürme, sürümler arası fark görünümü,
revizyon iptali.

## Requirements
1. Sahip veya Satış, GÖNDERİLDİ bir teklifi **revize eder**: teklif REVİZYONDA olur ve son sürümün
   kopyası olarak (konu, tutar, geçerlilik tarihi, not) yeni bir taslak sürüm R(n+1) açılır. Sürüm
   numarası teklif içinde boşluksuz artar. Teklif son değişiklik sırasında başa gelir; geçerli tutar
   değişmediği için özet kartlar değişmez.
   Revizyon yalnız GÖNDERİLDİ'den açılır.
2. Taslak revizyonun yalnız sürüm alanları düzenlenir: konu, tutar, geçerlilik tarihi, not
   (0006 Req 1 kuralları; geçerlilik tarihi teklif tarihinden önce olamaz). Teklif düzeyindeki
   müşteri, sorumlu, teklif tarihi ve numara değişmez; değiştirme isteği reddedilir.
3. Sahip veya Satış, REVİZYONDA teklifin taslak sürümünü **gönderir**: gönderim tarihi seçer
   (varsayılan kurumun bugünü; bugünden ileri ve önceki sürümün gönderim tarihinden önce olamaz —
   aynı gün olabilir).
   Teklif GÖNDERİLDİ olur, sürüm donar. Kaydedilmemiş değişiklik varken gönderilemez (0007 M-1
   deseni).
4. REVİZYONDA teklif **kaybedildi** ya da **vazgeçildi** olarak kapatılabilir (0007 Req 2–3
   kuralları; kapanış tarihinin alt sınırı son gönderilmiş sürümün gönderim tarihidir). Gönderilmemiş
   taslak sürüm silinmez; "gönderilmedi" olarak salt okunur kalır.
5. Revizyon iptali yoktur. Bu spec'le geçerli geçişler 0007'dekilere ek olarak: GÖNDERİLDİ →
   REVİZYONDA, REVİZYONDA → GÖNDERİLDİ, REVİZYONDA → KAYBEDİLDİ, REVİZYONDA → VAZGEÇİLDİ. Başka her
   geçiş (REVİZYONDA → REVİZYONDA, TASLAK → REVİZYONDA, son durumlardan herhangi bir geçiş, KAZANILDI)
   reddedilir; teklif, sürümler ve olay kaydı değişmez.
6. **Salt ekleme:** gönderilmiş bir sürümün hiçbir alanı değiştirilemez ve hiçbir sürüm silinemez;
   girişim reddedilir (0007'deki olay kaydının katmanlı korumasıyla aynı yaklaşım: domain'de
   değiştirme metodu yok, veritabanında gönderilmiş sürümün UPDATE'ini ve her sürümün DELETE'ini
   reddeden tetikleyici). Gönderilmemiş sürüm (TASLAK R0, revizyon taslağı) güncellenebilir.
7. **Geçerli sürüm** son gönderilmiş sürümdür; **geçerli tutar** onun tutarıdır (`docs/domain.md`
   BR-3 bu spec'le bu açıklamayı alır). Açık hat toplamı REVİZYONDA teklifleri açık sayar ve geçerli
   tutarla toplar; taslak ya da gönderilmemiş sürümün tutarı hiçbir toplama girmez. Durum süzgecinin
   "Açık" ve "REVİZYONDA" seçenekleri 0007'deki gibi çalışır.
8. Teklifin **yaşı** ilk gönderimden (R0'ın gönderim tarihi) sayılır; revizyon onu sıfırlamaz.
9. İki kullanıcı aynı teklifte aynı anda revizyon, düzenleme ya da geçiş yaparsa yalnız biri
   uygulanır; diğerine teklifin değiştiği söylenir.
10. **Olay kaydı:** revizyonun açılması ("revizyon açıldı", yeni sürüm numarası) ve gönderilmesi
    ("revizyon gönderildi", sürüm numarası, gönderim tarihi) olay kaydına geçişle aynı işlemde
    yazılır; taslak sürümün kaydedilmesi olay değildir. Geçmiş bölümü bunları "R2 açıldı",
    "R2 gönderildi · 10.12.2026" olarak gösterir.
11. **Sürümler** bölümü teklif panelinde sürümleri R0'dan başlayarak sırayla listeler: tutar,
    gönderim tarihi, durum (gönderildi · taslak · gönderilmedi). Bir sürüme tıklanınca salt okunur
    görünümü açılır. Sürümler arası fark gösterilmez.
12. **Liste:** No sütununun altında geçerli sürüm (`R2`); konu ve tutar geçerli sürümden; REVİZYONDA
    rozeti `warning` (Badge README); REVİZYONDA satırında taslak sürümün tutarı ayrıca "R3 taslak:
    ₺…" olarak görünür. Arama geçerli sürümün konusunda yapılır.
13. Finans ve Görüntüleyici revizyon açamaz, düzenleyemez, gönderemez; düğmeler gösterilmez ve sunucu
    reddeder. Tüm roller sürümleri ve geçmişi görür.
14. Kullanıcı yalnız kendi kurumunun tekliflerinde revizyon yapar ve sürümlerini görür; başka kurumun
    teklifi "bulunamadı" ile aynıdır. Sürüm notları ve konuları loglara ve hata yanıtlarına yazılmaz
    (KVKK).

## User experience
- Flow:
  - Revize et: GÖNDERİLDİ teklif paneli → "Revize et" → onay ("R(n+1) açılır; gönderilene kadar
    müşteriye giden tutar R(n)'nin tutarıdır.") → panel REVİZYONDA, sürüm alanları düzenlenebilir.
  - Revizyonu gönder: REVİZYONDA paneli → "Kaydet" (gerekirse) → "Revizyonu gönder" → gönderim
    tarihi → panel GÖNDERİLDİ, yeni sürüm geçerli.
  - Sürüm görünümü: panel "Sürümler" → R0 → salt okunur sürüm görünümü → "Sürümlere dön".
- States:
  - Teklifler listesi (0007'ye ek): REVİZYONDA satırı (rozet, geçerli sürüm, "R3 taslak: ₺…").
  - Teklif paneli (0007'ye ek): GÖNDERİLDİ + "Revize et" · revize onayı · REVİZYONDA (sürüm alanları
    düzenlenebilir, teklif alanları salt okunur, "Revizyonu gönder", "Kaybedildi", "Vazgeçildi") ·
    revizyonu gönder diyaloğu · revizyon doğrulama hatası · revizyon kaydediliyor · revizyon hatası ·
    revizyon çakışması · Sürümler listesi · eski sürüm görünümü · kapalı teklif + "gönderilmedi"
    sürüm · salt okunur rol (Sürümler görünür, düğme yok).
- Design reference: Mockup: yayımlanmadı (insan kararı) · kaynak: docs/design/mockups/0008/index.html @17e7870
- Accessibility: 0007'nin diyalog kuralları (odak tuzağı, Esc, odak dönüşü); Sürümler listesi
  düğme ya da bağlantılardan oluşur, klavyeyle açılır; eski sürüm görünümünde odak başlığa gider,
  "Sürümlere dön" odağı listeye döndürür.

## Constraints & out of scope
- Sensitive area: Salt ekleme kayıtları, Para hesapları, Yetki ve roller, Kiracı izolasyonu,
  Kişisel veri (KVKK) (`docs/domain.md`, hassas alan 1, 2, 3, 4, 6).
- Bu spec `docs/domain.md` BR-3'e "geçerli sürüm son gönderilmiş sürümdür; revizyon taslağı
  gönderilene kadar geçerli tutarı değiştirmez" açıklamasını ekler.
- Mockup Artifacts'a yayımlanmaz; onaylı sürüm repodaki kaynağın commit'idir, ship galerisi yerel
  dosyadır (insan kararı — hilalnurtinas, 2026-12-08).
- Size: 14 kriter; kept as one — hilalnurtinas, 2026-12-08, tek yetenek (revizyon); geçiş, sürüm ve
  olay kaydı aynı işlemde doğrulanmalı.
- Sürüm tablosundaki silme engeli de ileride kurum silmeyi (KVKK) engeller: `specs/backlog.md` B-19
  bu spec'le sürümleri de kapsayacak biçimde güncellenir.
- 0006'dan devralınan not: liste ve okuma R0'a bağlıydı (0006 review round 1 I-1); bu spec geçerli
  sürüme çevirir.
- Kapsam dışı: KAZANILDI ve işe dönüştürme (BR-4); sürümler arası fark; revizyon iptali; sürüm
  PDF'i; müşteri ya da sorumlu değişikliği.

## Acceptance criteria
- [ ] AC-1 — Sahip ve Satış GÖNDERİLDİ teklifi revize eder: durum REVİZYONDA, yeni taslak sürüm
  son gönderilmiş sürümün kopyasıdır ve numarası bir artar (R0 → R1 → R2, boşluksuz); TASLAK,
  REVİZYONDA ve kapalı tekliften revizyon açma reddedilir, hiçbir şey yazılmaz.
- [ ] AC-2 — Taslak revizyonda konu, tutar, geçerlilik tarihi ve not düzenlenir (0006 kuralları
  ve sınırları); müşteri, sorumlu, teklif tarihi değiştirme isteği reddedilir; önceki sürümler
  değişmez.
- [ ] AC-3 — Revizyon gönderilir: durum GÖNDERİLDİ, sürüm donar, gönderim tarihi saklanır; yarın ve
  önceki sürümün gönderim tarihinden önceki tarih reddedilir, sınır günler kabul edilir; kaydedilmemiş
  değişiklik varken "Revizyonu gönder" pasiftir.
- [ ] AC-4 — REVİZYONDA teklif kayıp nedeniyle KAYBEDİLDİ ya da VAZGEÇİLDİ olur; kapanış tarihinin
  alt sınırı son gönderim tarihidir; gönderilmemiş sürüm "gönderilmedi" olarak kalır.
- [ ] AC-5 — Geçersiz geçişler (REVİZYONDA → REVİZYONDA, TASLAK → REVİZYONDA, son durumlardan revizyon
  ya da gönderim, KAZANILDI) reddedilir; teklif, sürümler ve olay kaydı değişmez.
- [ ] AC-6 — Gönderilmiş sürümü güncelleme ve herhangi bir sürümü silme girişimi her katmanda
  reddedilir ve satır değişmez.
- [ ] AC-7 — Geçerli tutar son gönderilmiş sürümün tutarıdır: R0 `100.000` gönderilmiş, R1 taslak
  `120.000` iken açık hat toplamı ve listedeki tutar `₺100.000`, liste "R1 taslak: ₺120.000" gösterir;
  R1 gönderilince `₺120.000` olur; KAYBEDİLDİ/VAZGEÇİLDİ olunca toplamdan çıkar.
- [ ] AC-8 — Yaş ilk gönderimden sayılır: R0 1 Aralık'ta, R1 5 Aralık'ta gönderilen teklifin
  8 Aralık'taki yaşı 7 gündür.
- [ ] AC-9 — Aynı teklifte iki eşzamanlı işlemden (revize + revize, revize + kapanış, düzenleme +
  gönderim) yalnız biri uygulanır, olay kaydında yalnız onun satırı vardır, sürüm numarası
  atlanmaz ya da tekrarlanmaz.
- [ ] AC-10 — Revizyon açma ve gönderme olay kaydına bir satır yazar (sürüm numarası, tarih,
  kullanıcı, zaman); olay yazılamazsa revizyon da yazılmaz; Geçmiş "R2 açıldı", "R2 gönderildi ·
  tarih" gösterir.
- [ ] AC-11 — Sürümler bölümü R0'dan başlayarak her sürümü tutar, gönderim tarihi ve durumla
  gösterir; eski sürüm salt okunur açılır ve klavyeyle geri dönülür.
- [ ] AC-12 — Finans ve Görüntüleyici revizyon düğmelerini görmez; bu rollerin revizyon açma,
  düzenleme ve gönderme istekleri sunucuda reddedilir (rol × işlem); A kurumu B'nin teklifinde
  revizyon yapamaz ve sürümlerini göremez ("bulunamadı" ile aynı); sürüm konusu ve notu loglarda ve
  hata yanıtlarında bulunmaz.
- [ ] AC-13 — Liste REVİZYONDA satırında rozeti, geçerli sürümü ve taslak tutarını gösterir; arama
  geçerli sürümün konusunda eşleşir (taslak konusunda değil).
- [ ] AC-14 — Panelin GÖNDERİLDİ + "Revize et", revize onayı, REVİZYONDA, revizyonu gönder, revizyon
  doğrulama hatası, kaydediliyor, hata, çakışma, Sürümler, eski sürüm, kapalı + "gönderilmedi" ve
  salt okunur rol durumları mockup'la uyumludur; diyaloglar klavyeyle kullanılır.

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 0 (onay sonrası); plan amendment A-1…A-6 |
| Fix rounds | 2 |
| Review findings: real / noise / deferred | 5 / 4 / 0 (review 1: 4 real; VERIFY 1: 1 real, 4 noise) |
| Regressions introduced | 1 — 0007 eşzamanlılık testinde 409 yerine 500 (tetikleyici), G1 build içinde yakalandı ve düzeltildi |
| Bugs escaped to production | 0 (ship anında) |
