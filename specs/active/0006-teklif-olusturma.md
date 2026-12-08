# Spec 0006 — Teklif oluşturma ve Teklif Hattı listesi

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0006-plan.md`
- Self-critique: done

## Intent
Satış sorumlusu ve şirket sahibi, verdikleri teklifleri Excel yerine sistemde tutmak istiyor;
Teklif Hattı'nın ikinci dilimi budur (0005 müşteri kartının üstüne). Kullanıcı bir müşteri
kartına bağlı teklif oluşturur; teklif kurum ve yıl içinde boşluksuz `TKF-YYYY-NNN` numarasını ve
R0 sürümünü alır, TASLAK durumunda serbestçe düzenlenir ve Teklif Hattı'nın "Teklifler"
sekmesinde aranıp görülür. Başarı: numara çakışmasız ve boşluksuz, tutar kuruş hassasiyetinde
saklanır, yalnız Sahip ve Satış teklif yazar, hiçbir kurum başka kurumun teklifini göremez.
Bilinçli olarak yapılmayan: durum geçişleri, özet kartlar, yaş ve durum süzgeci (0007), revizyon
zinciri (R1…), işe dönüştürme, teklif silme, teklif PDF'i, kalemler, Excel içe aktarım.

## Requirements
1. Sahip veya Satış rolündeki kullanıcı yeni teklif oluşturabilir. Alanlar:
   - Müşteri (zorunlu): kurumun müşteri kartlarından biri.
   - Konu (zorunlu): kırpma ve boşluk düzeltmesi sonrası 1–200 karakter.
   - Tutar (zorunlu): KDV hariç; 0'dan büyük, en çok `999.999.999.999,99`; en çok 2 ondalık.
   - Teklif tarihi (zorunlu): varsayılan kurumun saat dilimine göre bugün; bugünden ileri
     olamaz, geçmiş tarih serbesttir.
   - Geçerlilik tarihi (isteğe bağlı): teklif tarihinden önce olamaz (aynı gün olabilir).
   - Sorumlu (zorunlu): kurumun Sahip veya Satış rolündeki bir kullanıcısı; varsayılan
     oluşturan kullanıcı. Rol kuralı yalnız sorumlu atanırken ya da değiştirilirken uygulanır;
     kayıtlı sorumlu korunarak teklifin diğer alanları düzenlenebilir.
   - Not (isteğe bağlı): en çok 2.000 karakter.
   Kurala uymayan bir alan varsa teklif kaydedilmez; hangi alanın neden kabul edilmediği alanın
   yanında söylenir, girilen değerler korunur.
2. Teklif oluşturulduğu anda TASLAK durumunu, R0 sürümünü ve `TKF-YYYY-NNN` numarasını alır.
   YYYY oluşturma anının kurumun saat dilimine göre yılıdır (teklif tarihinin yılı değil). NNN
   kurum ve yıl başına 001'den başlar, boşluksuz birer artar, en az üç hanedir (999'dan sonra
   1000). Ocak'ta girilen Aralık tarihli bir teklif de yeni yılın numarasını alır. Aynı anda
   oluşturulan teklifler aynı numarayı alamaz ve numara atlanmaz. Numara ve
   sürüm sonradan değişmez.
3. Tutar kuruşuyla saklanır. Gösterim kurumun para birimiyle (v1: `₺`), tr-TR, bin ayraçlıdır:
   - Listede kuruşsuz, yarım kuruş yukarı yuvarlanarak (`1.250.000,50` → `₺1.250.001`,
     `1.250.000,49` → `₺1.250.000`).
   - Formda girildiği ve saklandığı gibi kuruşlu (`1.250.000,50`).
   Form tr-TR biçimini kabul eder (`1.250.000,50`, `1250000,5`); başka biçim (ör. `1,250,000.50`)
   reddedilir. Yuvarlama ve tutar hesabı sunucudadır; önyüz yalnız biçimlendirir.
4. Sahip veya Satış, TASLAK bir teklifin numarası ve sürümü dışındaki tüm alanlarını
   düzenleyebilir; Requirement 1'deki kurallar aynen geçerlidir. Düzenleme R0'ın kendisini
   değiştirir (TASLAK gönderilmemiş sürümdür; `docs/domain.md` değişmez 3 bu spec'le bu açıklamayı
   alır). İki kullanıcı aynı teklifi düzenlerse sonra kaydeden ötekinin değişikliğinin üzerine
   yazamaz; çakışma söylenir, girilen değerler ekranda kalır (0005 Req 5 deseni).
5. Teklif silinmez (v1); yanlış açılan teklif 0007'deki VAZGEÇİLDİ ile kapanır.
6. Teklif Hattı sayfası iki sekmedir: "Teklifler" ve "Müşteriler". Yan menüdeki "Teklif Hattı"
   Teklifler sekmesini açar; Müşteriler sekmesi 0005'teki davranışın aynısıdır.
7. Teklifler listesi: sütunlar No (altında `R0`), müşteri, konu, tutar, durum rozeti, sorumlu,
   teklif tarihi. Varsayılan sıra son değişiklik (en yeni üstte; düzenleme de teklifi başa
   taşır; eşitlikte numara azalan), sayfa başına 50, toplam sayı
   gösterilir. Arama teklif no, müşteri unvanı ve konu içinde, 0005 Req 9'daki gibi büyük/küçük
   harfe ve Türkçe karaktere duyarsızdır. Liste bir müşteriye göre süzülebilir; süzgeç görünür
   ve tek dokunuşla kaldırılır.
   Teklif formundaki müşteri seçimi yazdıkça arar (aynı katlama), en çok 50 sonuç gösterir; seçili
   müşteri her zaman görünür kalır.
8. Müşteri kartı paneli "Bu müşterinin teklifleri" bağlantısı taşır; bağlantı Teklifler
   sekmesini o müşteriye göre süzülmüş açar.
9. Tüm roller kurumun tekliflerini görür. Finans ve Görüntüleyici için liste ve teklif salt
   okunurdur; oluşturma ve düzenleme kontrolleri gösterilmez ve sunucu bu rollerin her yazma
   isteğini reddeder.
10. Kullanıcı yalnız kendi kurumunun tekliflerini listeler, açar ve değiştirir; kurum yalnız
    oturumdan belirlenir. Başka kurumun teklif kimliği verilse de o teklif yok sayılır (varlığı
    sızdırılmaz). Teklife başka kurumun müşterisi ya da kullanıcısı bağlanamaz; bu istek de
    "bulunamadı" ile aynı biçimde reddedilir. Oturumsuz ya da süresi dolmuş oturumla hiçbir
    teklif verisine erişilemez.
11. Teklifin konusu ve notu kişisel bilgi içerebilir: uygulama loglarına ve hata yanıtlarına
    yazılmaz (KVKK; 0005 Req 11 deseni).

## User experience
- Flow:
  - Liste: yan menü "Teklif Hattı" → "Teklifler" sekmesi → arama, liste, sayfalama · müşteri
    kartındaki "Bu müşterinin teklifleri" → süzülmüş liste ("Müşteri: <unvan> ×").
  - Oluşturma: "Yeni teklif" (yalnız Sahip/Satış) → sağda teklif paneli, teklif tarihi bugün ve
    sorumlu kullanıcının kendisi dolu → "Kaydet" → panel kaydedilen teklifi `TKF-… · R0`
    kimliğiyle gösterir, teklif listenin başına gelir · "Vazgeç" paneli kaydetmeden kapatır.
  - Düzenleme: listeden bir satır → sağda teklif paneli → Sahip/Satış için alanlar
    düzenlenebilir → "Kaydet".
- States:
  - Teklifler listesi: başarı · boş ("Henüz teklif yok"; Sahip/Satış'a "Yeni teklif" düğmesi,
    diğerlerine yalnız metin) · aramada sonuç yok ("… ile eşleşen teklif yok", "Aramayı
    temizle") · müşteriye süzülmüş (süzgeç etiketi, o müşterinin teklifleri; teklifi yoksa
    "Bu müşterinin henüz teklifi yok") · yükleniyor (iskelet satırlar) · hata ("Teklifler
    yüklenemedi", "Yeniden dene") · salt okunur (Finans/Görüntüleyici: "Yeni teklif" yok,
    "Teklifleri yalnız görüntüleyebilirsiniz").
  - Teklif paneli: form (yeni / düzenle) · müşteri yok (kurumda hiç müşteri kartı yoksa: "Teklif
    için önce müşteri kartı açın", "Müşteriler"e bağlantı) · doğrulama hatası (alan yanında
    mesaj, ilk hatalı alana odak) · kaydediliyor ("Kaydediliyor…", alanlar pasif) · kayıt hatası
    ("Teklif kaydedilemedi. Bağlantınızı kontrol edip tekrar deneyin. Girdiğiniz bilgiler
    korunuyor.") · çakışma ("Bu teklif siz düzenlerken başka biri tarafından değiştirildi…",
    "Teklifi yeniden aç") · salt okunur (Finans/Görüntüleyici: alanlar metin) · yetki yok
    (Finans/Görüntüleyici yeni teklif adresinde: "Teklif oluşturamazsınız", düğme yok) · teklif
    yükleniyor (iskelet) · teklif yüklenemedi ("Teklif yüklenemedi", "Yeniden dene") · teklif
    bulunamadı (panel kapanır, liste kalır; varlığı söylenmez).
  - Müşteri kartı paneli: "Bu müşterinin teklifleri" bağlantısı (tüm roller).
- Design reference: Mockup: https://claude.ai/artifact/LkEtvJjuG1xsChdXzXoLJa · kaynak: docs/design/mockups/0006/index.html
- Accessibility: sekmeler `role="tablist"` ve ok tuşlarıyla; müşteri ve sorumlu seçimi klavyeyle
  aranır ve seçilir; tutar alanı `inputmode="decimal"`; alan hataları `aria-describedby`, form üstü
  mesajlar `role="alert"`; zorunlu alanlar metinle "(zorunlu)"; kontrast ≥ 4.5:1. Giriş ekranları
  masaüstü içindir.

## Constraints & out of scope
- Sensitive area: Para hesapları, Kiracı izolasyonu, Yetki ve roller, Kişisel veri (KVKK)
  (`docs/domain.md`, hassas alan 1, 2, 4, 6).
- Para birimi v1'de `₺` sabittir (BR-15; kurum ayarı henüz yok).
- Size: 12 kriter, tek yetenek (teklif oluştur, düzenle, listele); kept as one — hilalnurtinas,
  2026-12-08, hassas alan kriterleri (AC-2, AC-4, AC-8, AC-9) birlikte doğrulanmalı.
- Para: `decimal` / `numeric(18,2)`, `float` yasak; yuvarlama `AwayFromZero`
  (`docs/conventions.md`).
- Performans: kurum başına ≤2.000 teklif/yıl; liste ve arama bu hacimde bekletmeden açılır.
- Bu spec `docs/domain.md` değişmez 3'e açıklama ekler: "salt ekleme, gönderilmiş sürümler
  içindir; TASLAK sürüm (R0) gönderilene kadar düzenlenebilir" (0005 netleştirme kararı).
- Kapsam dışı: durum geçişleri, özet kartlar (açık hat toplamı, açık teklif sayısı, ortalama
  yaş), yaş sütunu ve durum süzgeci (0007); revizyon zinciri (R1…); işe dönüştürme; teklif
  silme; kalemler; teklif PDF'i; teklif formundan müşteri oluşturma; Excel içe aktarım; teklif
  olaylarının EventLog'u (oluşturma ve TASLAK düzenleme domain'deki olay listesinde yok).
- 0005'ten devralınan kararlar: `specs/done/0005-musteri-karti.md`, Constraints ("Sonraki
  spec'ler için netleştirme kararları").

## Acceptance criteria
- [ ] AC-1 — Sahip ve Satış rolündeki kullanıcı zorunlu alanlarla da, tüm alanlar doluyken de
  teklif oluşturur; teklif TASLAK, R0 ve `TKF-YYYY-NNN` numarasıyla listenin başında görünür;
  teklif tarihi varsayılanı kurumun saat dilimine göre bugün, sorumlu varsayılanı oluşturan.
- [ ] AC-2 — Numara kurum ve yıl başına 001'den boşluksuz artar: iki kurumun sayaçları
  birbirinden bağımsızdır; kurumun saat diliminde 31 Aralık 23:59'da oluşturulan teklif o yılın,
  1 Ocak 00:00'da oluşturulan yeni yılın 001'ini alır (teklif tarihi önceki yılın Aralık'ı olsa
  da); 999'dan sonraki numara `1000`'dir; aynı
  anda oluşturulan 10 teklif 10 farklı ve ardışık numara alır.
- [ ] AC-3 — Kurala uymayan girişler kaydedilmez ve alanın yanında mesajla reddedilir: müşteri
  yok, konu boş ya da 201 karakter, tutar 0, negatif, 3 ondalıklı ya da `1.000.000.000.000,00`,
  tr-TR dışı biçim (`1,250,000.50`), teklif tarihi yarın, geçerlilik teklif tarihinden önce,
  sorumlu Finans ya da Görüntüleyici, not 2.001 karakter. Sınırlar kabul edilir: konu 200
  karakter, tutar `0,01` ve `999.999.999.999,99`, teklif tarihi bugün, geçerlilik = teklif
  tarihi, not 2.000 karakter. Sorumlusu artık Satış olmayan bir teklif sorumlu değiştirilmeden
  düzenlenebilir.
- [ ] AC-4 — Tutar kuruşuyla saklanır ve geri okunur (`1.250.000,50` aynen); listede
  `₺1.250.001` (`,50` yukarı) ve `₺1.250.000` (`,49` aşağı), formda `1.250.000,50` görünür.
- [ ] AC-5 — Sahip ve Satış TASLAK teklifin tüm düzenlenebilir alanlarını değiştirir; numara ve
  R0 değişmez; AC-3 kuralları düzenlemede de geçerlidir.
- [ ] AC-6 — İki kullanıcı aynı teklifi açar ve ardışık kaydeder: ikinci kayıt reddedilir,
  birincinin değişikliği korunur, ikinci kullanıcı çakışma mesajını görür.
- [ ] AC-7 — Teklifler listesi son değişiklik sırasıyla (düzenlenen teklif başa gelir; eşitlikte
  numara azalan) 50'lik sayfalanır ve toplamı gösterir (51. teklif ikinci sayfada); arama teklif no, müşteri ve konuda Türkçe karaktere duyarsız
  eşleşir ("cinar" → "Çınar Mimarlık" teklifleri, "tkf-2026-00" → numaralar); müşteri süzgeci
  yalnız o müşterinin tekliflerini gösterir ve kaldırılabilir; müşteri kartındaki "Bu müşterinin
  teklifleri" süzülmüş listeyi açar.
- [ ] AC-8 — Finans ve Görüntüleyici listeyi ve teklifi görür; oluşturma/düzenleme kontrolleri
  gösterilmez; bu iki rolün oluşturma ve düzenleme istekleri sunucuda reddedilir (rol başına,
  istek başına test) ve veri değişmez.
- [ ] AC-9 — A kurumunun kullanıcısı B kurumunun teklifini listede görmez, aramada bulmaz,
  kimliğiyle açamaz ve düzenleyemez; A'nın teklifine B'nin müşterisi ya da kullanıcısı
  bağlanamaz; bu durumlarda yanıt "bulunamadı" ile aynıdır ve B'nin verisi değişmez. Oturumsuz ya
  da süresi dolmuş oturumla teklif istekleri reddedilir. Oluşturma, düzenleme ve reddedilen
  istekler sırasında üretilen uygulama loglarında ve hata yanıtlarında teklifin konusu ve notu
  bulunmaz (log çıktısı üzerinde test).
- [ ] AC-10 — Teklif Hattı'nda "Teklifler" ve "Müşteriler" sekmeleri vardır; yan menüdeki
  "Teklif Hattı" Teklifler'i açar; Müşteriler sekmesi 0005'in kabul kriterlerini korur.
- [ ] AC-11 — Teklifler listesinin başarı, boş, aramada sonuç yok, müşteriye süzülmüş,
  yükleniyor, hata ve salt okunur durumları mockup'la (yapısal kontrol listesi) uyumludur.
- [ ] AC-12 — Teklif panelinin form, müşteri yok, doğrulama hatası, kaydediliyor, kayıt hatası,
  çakışma, salt okunur, yetki yok, teklif yükleniyor ve teklif yüklenemedi durumları mockup'la
  uyumludur; kayıt hatası ve çakışmada girilen değerler kaybolmaz; teklif bulunamadığında panel
  kapanır ve liste kalır.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 0 |
| Fix rounds | 3 (R-06 sınırı) |
| Review findings: real / noise / deferred | 7 / 4 / 1 (B-18) — review 4 tur + VERIFY 2 tur |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 (henüz yayında değil) |
