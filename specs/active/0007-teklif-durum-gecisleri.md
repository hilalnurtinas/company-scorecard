# Spec 0007 — Teklif durum geçişleri ve açık hat özeti

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0007-plan.md`
- Self-critique: done

## Intent
Satış sorumlusu ve şirket sahibi, teklifin müşteriye gönderildiğini, kaybedildiğini ya da
vazgeçildiğini sistemde işaretlemek ve açık teklif hattını tek bakışta görmek istiyor; Teklif
Hattı'nın üçüncü dilimi budur (0005 müşteri, 0006 teklif üzerine). Kullanıcı TASLAK teklifi
gönderim tarihiyle gönderir (R0 donar), açık teklifi kayıp nedeniyle KAYBEDİLDİ ya da VAZGEÇİLDİ
olarak kapatır; yanlış açılmış taslağı doğrudan VAZGEÇİLDİ yapabilir. Teklif Hattı'nın üstünde açık
hat toplamı, açık teklif sayısı ve ortalama yaş kartları; listede yaş sütunu ve durum süzgeci
görünür. Başarı: BR-1 (bu spec'le güncellenmiş hali) dışında geçiş yapılamaz, kayıp nedeni zorunlu,
her oluşturma ve geçiş salt ekleme olay kaydına yazılır, gönderilmiş teklif düzenlenemez. Bilinçli
olarak yapılmayan: REVİZYONDA ve revizyonlar, KAZANILDI ve işe dönüştürme, geçiş geri alma, kazanma
oranı.

## Requirements
1. Sahip veya Satış rolündeki kullanıcı TASLAK bir teklifi **gönderir**: gönderim tarihi seçer
   (varsayılan kurumun saat dilimine göre bugün; bugünden ileri ve teklif tarihinden önce olamaz).
   Teklif GÖNDERİLDİ olur ve sürümü (R0) donar: bundan sonra teklifin hiçbir alanı (sorumlu dahil)
   düzenlenemez; tutar değişikliği revizyon spec'iyle gelir; düzenleme
   isteği reddedilir ve kullanıcıya teklifin gönderildiği söylenir.
2. Sahip veya Satış, GÖNDERİLDİ bir teklifi **kaybedildi** olarak kapatır: kayıp nedeni zorunludur
   (fiyat · rakip · zamanlama · diğer); açıklama isteğe bağlıdır, en çok 500 karakter; neden "diğer"
   ise açıklama zorunludur. Kapanış tarihi seçilir (varsayılan bugün; bugünden ileri ve gönderim
   tarihinden önce olamaz).
3. Sahip veya Satış, TASLAK ya da GÖNDERİLDİ bir teklifi **vazgeçildi** olarak kapatır: kapanış
   tarihi (Requirement 2'deki kurallar; TASLAK'ta alt sınır teklif tarihidir) ve isteğe bağlı
   açıklama (en çok 500 karakter).
4. Bu spec'te geçerli geçişler yalnız şunlardır: TASLAK → GÖNDERİLDİ, TASLAK → VAZGEÇİLDİ,
   GÖNDERİLDİ → KAYBEDİLDİ, GÖNDERİLDİ → VAZGEÇİLDİ. KAYBEDİLDİ ve VAZGEÇİLDİ son durumlardır; geri
   alma yoktur. Başka her geçiş isteği reddedilir, teklif ve olay kaydı değişmez. (BR-1'in REVİZYONDA
   ve KAZANILDI kolları kendi spec'lerinde gelir.) `docs/domain.md` BR-1 bu spec'le TASLAK →
   VAZGEÇİLDİ'yi alır.
5. Her geçişten önce kullanıcıdan onay alınır; onay metni geçişin geri alınamadığını söyler.
6. İki kullanıcı aynı teklifte aynı anda geçiş ya da düzenleme yaparsa yalnız biri uygulanır;
   diğerine teklifin değiştiği söylenir (0005/0006 deseni).
7. **Olay kaydı:** teklifin oluşturulması ve her geçişi kuruma ait, salt ekleme bir olay kaydına
   yazılır: teklif, olay türü, eski ve yeni durum, işlemi yapan kullanıcı, işlem zamanı (sunucu
   saati) ve ek bilgi (seçilen tarih, kayıp nedeni kodu). Kayıp/vazgeçme açıklaması olay kaydına
   değil teklifin kapanış bilgisine yazılır ve kapalı teklifin panelinde görünür. Geçiş ile olay kaydı birlikte yazılır: biri
   yazılamazsa ikisi de yazılmaz. Olay kaydı güncellenemez ve silinemez. Açıklama metinleri olay
   kaydının görünen özetine girmez.
8. Teklif panelinde **Geçmiş** bölümü olay kaydını eskiden yeniye gösterir: olay (ör.
   "Oluşturuldu", "Gönderildi · 05.12.2026", "Kaybedildi · Fiyat"), kim, ne zaman.
9. **Özet kartlar** Teklifler sekmesinin üstündedir:
   - Açık hat toplamı: GÖNDERİLDİ ve REVİZYONDA tekliflerin geçerli tutarlarının toplamı, tam tutar
     (`₺1.250.001`; kısaltma yok).
   - Açık teklif sayısı.
   - Ortalama yaş: açık tekliflerin gönderim tarihinden kurumun bugününe gün sayısının ortalaması,
     tam güne yarım yukarı yuvarlanmış ("12 gün"); açık teklif yoksa "—". Yaş, kurumun saat
     dilimine göre takvim günü farkıdır; bugün gönderilen teklifin yaşı 0'dır.
   Kartlar müşteri süzgecine uyar; arama ve durum süzgecinden etkilenmez. Hesap sunucudadır.
10. Listede **yaş** sütunu açık tekliflerde "N g", diğerlerinde "—" gösterir. **Durum süzgeci** tek
    seçimlidir: Tümü · Açık (GÖNDERİLDİ + REVİZYONDA) · TASLAK · GÖNDERİLDİ · KAYBEDİLDİ ·
    VAZGEÇİLDİ; varsayılan Tümü; arama ve müşteri süzgeciyle birlikte çalışır. Süzgeç adreste
    tutulmaz; panel açılıp kapanınca ve geçişten sonra korunur. Başarılı geçişten sonra liste ve
    özet kartlar yenilenir, teklif son değişiklik sırasında başa gelir.
11. Durum rozetleri `docs/design/design-system/project/components/Badge/README.md` eşlemesini
    izler (GÖNDERİLDİ bilgi, KAYBEDİLDİ tehlike, VAZGEÇİLDİ ve TASLAK nötr).
12. Finans ve Görüntüleyici geçiş yapamaz: geçiş düğmeleri gösterilmez, sunucu bu rollerin her
    geçiş isteğini reddeder. Tüm roller özet kartları, yaşı, süzgeci ve geçmişi görür.
13. Kullanıcı yalnız kendi kurumunun teklifinde geçiş yapar ve geçmişini görür; başka kurumun
    teklif kimliği verilse de o teklif yok sayılır (varlığı sızdırılmaz). Oturumsuz ya da süresi
    dolmuş oturumla geçiş yapılamaz.
14. Kayıp ve vazgeçme açıklamaları uygulama loglarına ve hata yanıtlarına yazılmaz (KVKK).

## User experience
- Flow:
  - Gönder: TASLAK teklif paneli → "Gönder" → onay kutusu (gönderim tarihi, "Gönderildikten sonra
    teklif düzenlenemez.") → "Gönder" → panel GÖNDERİLDİ, salt okunur, Geçmiş'e satır eklenir.
  - Kaybedildi: GÖNDERİLDİ teklif paneli → "Kaybedildi" → kapanış formu (kayıp nedeni, açıklama,
    kapanış tarihi) → "Kaybedildi olarak kapat".
  - Vazgeçildi: TASLAK ya da GÖNDERİLDİ teklif paneli → "Vazgeçildi" → kapanış formu (açıklama,
    kapanış tarihi) → "Vazgeçildi olarak kapat".
  - Liste: özet kartlar → durum süzgeci → yaş sütunlu tablo.
- States:
  - Teklifler listesi (0006'ya ek): özet kartlar dolu · özet kartlar açık teklif yokken ("₺0",
    "0", "—") · özet kartlar yükleniyor (iskelet) · özet kartlar hata (kartlar "—", "Özet
    yüklenemedi", "Yeniden dene"; liste etkilenmez) · durum süzgecinde sonuç yok ("Bu durumda teklif
    yok", "Süzgeci temizle").
  - Teklif paneli (0006'ya ek): TASLAK (form + "Gönder", "Vazgeçildi") · gönder onayı · GÖNDERİLDİ
    (salt okunur + "Kaybedildi", "Vazgeçildi" + Geçmiş) · kaybedildi formu · vazgeçildi formu ·
    geçiş doğrulama hatası (alan yanında: "Kayıp nedenini seçin.", "Açıklama zorunludur.", tarih
    kuralları) · geçiş kaydediliyor ("Kaydediliyor…") · geçiş hatası ("Durum değiştirilemedi.
    Bağlantınızı kontrol edip tekrar deneyin.") · geçiş çakışması ("Bu teklif siz işlem yaparken
    değişti…", "Teklifi yeniden aç") · kapalı teklif (KAYBEDİLDİ/VAZGEÇİLDİ: salt okunur, kayıp
    nedeni ve kapanış tarihi, Geçmiş, düğme yok) · salt okunur rol (Finans/Görüntüleyici: düğme
    yok, Geçmiş görünür).
- Design reference: Mockup: yayımlanmadı (insan kararı) · kaynak: docs/design/mockups/0007/index.html @e761914
- Accessibility: onay ve kapanış formları odak tuzaklı diyalog (`role="dialog"`, `aria-modal`,
  Esc kapatır, odak tetikleyen düğmeye döner); kayıp nedeni radyo grubu (`fieldset`/`legend`);
  özet kartlar `aria-live="polite"` ile güncellenir; rozetler metin taşır; kontrast ≥ 4.5:1.

## Constraints & out of scope
- Sensitive area: Salt ekleme kayıtları, Yetki ve roller, Kiracı izolasyonu, Para hesapları,
  Kişisel veri (KVKK) (`docs/domain.md`, hassas alan 1, 2, 3, 4, 6).
- Bu spec `docs/domain.md`'yi günceller: BR-1'e TASLAK → VAZGEÇİLDİ; EventLog tanımına "teklif
  oluşturma" (0006'da yoktu).
- Mockup Artifacts'a yayımlanmaz; onaylı sürüm repodaki kaynağın commit'idir, ship galerisi yerel
  dosyadır (`docs/process.md` adım 2'den sapma; insan kararı — hilalnurtinas, 2026-12-08).
- Size: 14 kriter; kept as one — hilalnurtinas, 2026-12-08, olay kaydının tek tüketicisi bu iş,
  geçiş ve olay kaydı aynı işlemde doğrulanmalı.
- Bu spec olay kaydını (EventLog) kurar; BR-12 ve hedef tarihçesi sonraki spec'lerde aynı kaydı
  kullanır.
- 0006'dan devralınan notlar: TASLAK olmayan teklifin düzenlenmesi sunucuda kuralla reddedilir
  (0006 review round 1 I-3); liste R0'a bağlıdır, revizyon spec'i en yüksek sürüme çevirir (I-1,
  bu spec'te değişmez).
- Kapsam dışı: REVİZYONDA ve revizyonlar; KAZANILDI ve işe dönüştürme (BR-4); geçiş geri alma;
  kazanma oranı; karnedeki açık hat kartı (karne spec'i); olay kaydının ayrı bir ekranı;
  bildirimler.

## Acceptance criteria
- [ ] AC-1 — Sahip ve Satış TASLAK teklifi gönderir: durum GÖNDERİLDİ, gönderim tarihi saklanır
  (varsayılan bugün); yarın ve teklif tarihinden önceki tarih reddedilir, bugün ve teklif tarihi
  kabul edilir; gönderilmiş teklifin düzenleme isteği reddedilir ve teklif değişmez.
- [ ] AC-2 — GÖNDERİLDİ teklif kayıp nedeniyle KAYBEDİLDİ olur; nedensiz istek, "diğer" +
  açıklamasız istek, 501 karakter açıklama ve gönderimden önceki kapanış tarihi reddedilir;
  "fiyat" açıklamasız ve 500 karakter açıklama kabul edilir.
- [ ] AC-3 — TASLAK ve GÖNDERİLDİ teklif VAZGEÇİLDİ olur; kapanış tarihi kuralları (TASLAK'ta teklif
  tarihi, GÖNDERİLDİ'de gönderim tarihi alt sınır) uygulanır.
- [ ] AC-4 — Geçersiz geçişler reddedilir ve teklif ile olay kaydı değişmez: TASLAK → KAYBEDİLDİ,
  GÖNDERİLDİ → GÖNDERİLDİ, KAYBEDİLDİ ya da VAZGEÇİLDİ'den herhangi bir geçiş, tanımsız hedef
  (REVİZYONDA, KAZANILDI).
- [ ] AC-5 — Aynı teklifte iki eşzamanlı geçiş (ya da geçiş + düzenleme) yapıldığında yalnız biri
  uygulanır, olay kaydında yalnız onun satırı vardır, diğer istek çakışma alır.
- [ ] AC-6 — Oluşturma ve her geçiş olay kaydına tam bir satır yazar (teklif, tür, eski → yeni,
  kullanıcı, zaman, ek bilgi); olay kaydı yazılamazsa geçiş de uygulanmaz; olay kaydı satırını
  güncelleme ve silme girişimi reddedilir.
- [ ] AC-7 — Teklif panelindeki Geçmiş, olayları eskiden yeniye kim ve ne zaman bilgisiyle
  gösterir; açıklama metni Geçmiş özetinde görünmez.
- [ ] AC-8 — Özet kartlar bilinen veriyle doğru hesaplanır (ör. açık `1.250.000,50` + `395.000`
  → `₺1.645.001`; yaşlar 3, 4, 10 gün → "6 gün"; 2,5 → 3); TASLAK ve kapalı teklifler sayılmaz;
  müşteri süzgecine uyar, arama ve durum süzgecinden etkilenmez; açık teklif yokken `₺0`, `0`, `—`;
  bugün gönderilen teklifin yaşı 0'dır.
- [ ] AC-9 — Yaş sütunu açık tekliflerde gün, diğerlerinde "—" gösterir; durum süzgeci her seçenekte
  yalnız o durumdaki teklifleri gösterir ("Açık" = GÖNDERİLDİ + REVİZYONDA), arama ve müşteri
  süzgeciyle birleşir.
- [ ] AC-10 — Finans ve Görüntüleyici geçiş düğmelerini görmez; bu iki rolün her geçiş isteği
  sunucuda reddedilir (rol × geçiş testi) ve teklif ile olay kaydı değişmez.
- [ ] AC-11 — A kurumunun kullanıcısı B'nin teklifinde geçiş yapamaz ve geçmişini göremez; yanıt
  "bulunamadı" ile aynıdır, B'nin verisi değişmez; özet kartlar yalnız kendi kurumunun verisini
  sayar; oturumsuz ya da süresi dolmuş oturumla geçiş reddedilir.
- [ ] AC-12 — Kayıp ve vazgeçme açıklamaları, geçiş istekleri ve reddedilen istekler sırasında
  üretilen loglarda ve hata yanıtlarında bulunmaz (log çıktısı üzerinde test).
- [ ] AC-13 — Teklifler listesinin özet kartlar (dolu, açık yok, yükleniyor, hata), yaş sütunu ve
  durum süzgecinde sonuç yok durumları mockup'la (yapısal kontrol listesi) uyumludur.
- [ ] AC-14 — Teklif panelinin TASLAK, gönder onayı, GÖNDERİLDİ, kaybedildi formu, vazgeçildi
  formu, geçiş doğrulama hatası, kaydediliyor, geçiş hatası, geçiş çakışması, kapalı teklif ve salt
  okunur rol durumları mockup'la uyumludur; onay ve formlar klavyeyle kullanılır (Esc, odak dönüşü);
  durum süzgeci panel açılıp kapanınca ve geçişten sonra korunur.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 0 (A-2 R-10 cevapları plan düzeyinde) |
| Fix rounds | 3 (R-06 sınırı) |
| Review findings: real / noise / deferred | 9 / 5 / 0 (B-19 M-3 düzeltmesinin kaydı) — review 4 tur + VERIFY 2 tur |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 (henüz yayında değil) |
