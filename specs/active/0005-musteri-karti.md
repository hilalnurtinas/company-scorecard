# Spec 0005 — Müşteri kartı

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0005-plan.md`
- Self-critique: done

## Intent
Satış sorumlusu ve şirket sahibi, teklif verdikleri müşterileri Excel yerine sistemde hafif bir
kartla tutmak istiyor; Teklif Hattı'nın ilk dilimi budur ve teklif oluşturma (0006) bu kartlara
dayanır. Kullanıcı müşteri kartı açar (unvan, yetkili kişi, e-posta, telefon, etiketler),
düzenler, kurumunun müşterilerini Teklif Hattı altındaki listede arar ve görür. Başarı: aynı
müşteri kurum içinde iki kez açılamaz, yalnız Sahip ve Satış rolleri kart yazabilir, hiçbir kurum
başka bir kurumun müşterisini göremez ve iletişim bilgileri loglara düşmez. Bilinçli olarak
yapılmayan: CRM derinliği (iletişim geçmişi, aktivite, görev), vergi no ve adres (muhasebenin
alanı), müşteri silme ve arşivleme, Excel içe aktarım (ayrı spec), teklifler (0006).

## Requirements
1. Sahip veya Satış rolündeki kullanıcı yeni bir müşteri kartı oluşturabilir. Alanlar: unvan
   (zorunlu), yetkili kişi, e-posta, telefon, etiketler (hepsi isteğe bağlı).
2. Alan kuralları (baştaki ve sondaki boşluk kırpılır, içteki ardışık boşluk teke iner; kırpma
   sonrası boş kalan isteğe bağlı alan "girilmemiş" sayılır):
   - Unvan: zorunlu, en az 1, en çok 200 karakter.
   - Yetkili kişi: en çok 100 karakter.
   - E-posta: en çok 254 karakter, geçerli e-posta biçiminde (`ad@alan.uzantı`).
   - Telefon: en çok 30 karakter; yalnız rakam, boşluk, `+`, `(`, `)`, `-`; en az 7 rakam.
   - Etiketler: en çok 10 etiket, her biri 1–30 karakter; büyük/küçük harf farkıyla aynı olan
     etiketler tek etikete iner (ilk yazılış korunur).
   Kurala uymayan bir alan varsa kart kaydedilmez ve kullanıcıya hangi alanın neden kabul
   edilmediği alanın yanında söylenir; girilen değerler formda korunur.
3. Unvan kurum içinde benzersizdir. Karşılaştırma Türkçe büyük/küçük harf kurallarıyla
   (`İ`↔`i`, `I`↔`ı`) ve boşluk düzeltmesinden sonra yapılır; noktalama farkı ("Ltd." / "Ltd")
   farklı unvan sayılır. Aynı unvanla ikinci kart açılamaz; kullanıcıya mevcut kart adıyla
   söylenir ve o karta gitme yolu verilir. Başka bir kurumdaki aynı unvan engel değildir ve
   kullanıcıya hiçbir biçimde görünmez.
4. Sahip veya Satış, mevcut bir kartın tüm alanlarını düzenleyebilir; Requirement 2 ve 3 aynen
   geçerlidir (kartın kendi unvanını korumak çakışma sayılmaz).
5. Bir kullanıcı kartı açtıktan sonra başka biri aynı kartı kaydetmişse, ilk kullanıcının kaydı
   diğerinin değişikliğinin üzerine yazılmaz; kullanıcıya kartın değiştiği söylenir ve kartı
   yeniden açması önerilir. Girdiği değerler ekranda kalır.
6. Müşteri silinmez ve arşivlenmez (v1); yanlış açılan kart düzenlenerek düzeltilir.
7. Tüm roller (Sahip, Satış, Finans, Görüntüleyici) kurumunun müşteri listesini ve kartlarını
   görebilir. Finans ve Görüntüleyici için liste ve kart salt okunurdur; oluşturma ve düzenleme
   kontrolleri gösterilmez ve sunucu bu rollerin her yazma isteğini reddeder.
8. Müşteri listesi Teklif Hattı'nın altındadır (yan menüde "Teklif Hattı" → sayfada
   "Müşteriler"). Liste unvana göre Türkçe alfabe sırasıyla (A→Z) dizilir, sayfa başına 50 kart
   gösterir ve toplam müşteri sayısını söyler. Sütunlar: unvan, yetkili kişi, e-posta, telefon,
   etiketler.
9. Liste unvan, yetkili kişi ve etiket içinde arama yapar. Arama büyük/küçük harfe ve Türkçe
   karakterlere duyarsızdır: `ı/i`, `ş/s`, `ç/c`, `ğ/g`, `ö/o`, `ü/u` eş sayılır ("ilgaz",
   "ILGAZ" ve "Ilgaz"ı bulur). Arama sonucu da 50'lik sayfalanır.
10. Kullanıcı yalnız kendi kurumunun müşterilerini listeler, açar ve değiştirir. Kurum yalnız
    oturumdan belirlenir; başka bir kurumun müşteri kimliği verilse de o kart yok sayılır
    (varlığı sızdırılmaz). Oturumsuz ya da süresi dolmuş oturumla hiçbir müşteri verisine
    erişilemez.
11. Müşterinin yetkili kişi adı, e-postası ve telefonu uygulama loglarına ve hata mesajlarına
    yazılmaz (KVKK).

## User experience
- Flow:
  - Liste: yan menü "Teklif Hattı" → "Müşteriler" sayfası → arama kutusu, liste, sayfalama.
  - Oluşturma: "Yeni müşteri" (yalnız Sahip/Satış) → sağda kart paneli boş formla açılır →
    "Kaydet" → panel kaydedilmiş kartı gösterir, kart listede yerini alır · "Vazgeç" paneli
    kaydetmeden kapatır.
  - Düzenleme: listeden bir satır → sağda kart paneli (satır seçili) → Sahip/Satış için alanlar
    düzenlenebilir → "Kaydet".
  - Finans/Görüntüleyici: aynı liste ve panel, salt okunur; yeni müşteri adresine doğrudan
    giderse "yetki yok" durumu.
- States:
  - Müşteriler listesi: başarı (dolu liste) · boş ("Henüz müşteri yok"; Sahip/Satış'a "Yeni
    müşteri" düğmesi, diğerlerine yalnız metin) · aramada sonuç yok ("… ile eşleşen müşteri yok",
    "Aramayı temizle") · yükleniyor (iskelet satırlar) · hata ("Müşteriler yüklenemedi",
    "Yeniden dene") · salt okunur (Finans/Görüntüleyici: "Yeni müşteri" yok, "Müşterileri yalnız
    görüntüleyebilirsiniz").
  - Kart paneli: form (yeni/düzenle) · doğrulama hatası (alan yanında mesaj, ilk hatalı alana
    odak) · aynı unvan ("Bu unvanla bir müşteri zaten var: <unvan>", "Kartı aç") · kaydediliyor
    (alanlar ve düğmeler pasif, "Kaydediliyor…") · kayıt hatası ("Müşteri kaydedilemedi.
    Bağlantınızı kontrol edip tekrar deneyin.", girilenler korunur) · çakışma ("Bu kart siz
    düzenlerken başka biri tarafından değiştirildi…", "Kartı yeniden aç") · salt okunur
    (Finans/Görüntüleyici: alanlar metin) · yetki yok (Görüntüleyici/Finans yeni müşteri
    adresinde: "Müşteri ekleyemezsiniz", düğme yok) · kart yükleniyor (panelde iskelet satırlar)
    · kart yüklenemedi ("Müşteri kartı yüklenemedi", "Sunucuya ulaşılamadı. Verileriniz
    güvende.", "Yeniden dene") · kart bulunamadı (kart yok ya da başka kurumun: panel kapanır,
    liste kalır; kartın varlığı söylenmez).
- Design reference: Mockup: https://claude.ai/artifact/XRnTL7MzTw6ffVrqaZzTKP · kaynak: docs/design/mockups/0005/index.html
- Accessibility: arama kutusu, tablo satırları ve paneldeki tüm alanlar klavyeyle sırayla
  erişilir; satır Enter ile açılır, panel Esc ile kapanır (kaydedilmemiş değişiklik yoksa);
  alan etiketleri bağlı; alan hataları `aria-describedby` ile alana bağlı, form üstü
  mesajlar `role="alert"`; zorunlu alan metinle ("zorunlu") belirtilir, yalnız renkle değil;
  kontrast ≥ 4.5:1 (tasarım sistemi). Giriş ekranları masaüstü içindir (`docs/domain.md`); dar
  ekranda tablo kendi kabında yatay kayar.

## Constraints & out of scope
- Sensitive area: Kiracı izolasyonu, Yetki ve roller, Kişisel veri (KVKK) (`docs/domain.md`,
  hassas alan 1, 4, 6).
- Performans: kurum başına ≤10 kullanıcı; müşteri sayısı kurum başına birkaç bin mertebesinde
  (≤2.000 teklif/yıl) — liste ve arama bu hacimde bekletmeden açılır.
- Kapsam dışı: müşteri silme/arşivleme, birleştirme (mükerrer kart), vergi no, adres, birden çok
  yetkili kişi, iletişim geçmişi ve aktivite (CRM değildir), Excel'den müşteri içe aktarımı (kendi
  spec'i; benzersizlik kuralı Req 3 orada da geçerli olur), müşteri kartında teklif listesi
  (0006), müşteri değişikliklerinin olay kaydı (EventLog yalnız domain'de sayılan olaylar içindir).
- Split: proposed 0005 Müşteri kartı → 0006 Teklif oluşturma + Teklif Hattı liste ekranı →
  0007 Teklif durum geçişleri; kabul edildi — hilalnurtinas, 2026-12-06.
- Size: 11 kriter, tek yetenek (müşteri kartı); kept as one — hilalnurtinas, 2026-12-06, hassas
  alan kriterleri (AC-7, AC-8, AC-9) bölünmesin.
- Sonraki spec'ler için netleştirme kararları (hilalnurtinas, 2026-12-06; 0006/0007 bunları
  devralır):
  - REVİZYONDA geçişleri (GÖNDERİLDİ ⇄ REVİZYONDA) revizyon zinciri spec'iyle gelir.
  - KAZANILDI geçişi işe dönüştürme spec'iyle gelir (BR-4 bozulmasın); 0007'de yalnız
    TASLAK → GÖNDERİLDİ, → KAYBEDİLDİ (kayıp nedeni zorunlu; "diğer" ise kısa açıklama zorunlu),
    → VAZGEÇİLDİ.
  - TASLAK teklif (R0) serbestçe düzenlenir; GÖNDERİLDİ anında donar. 0006 ile `docs/domain.md`
    değişmez 3'e "salt ekleme gönderilmiş sürümler içindir" açıklaması eklenir.
  - Teklif alanları: müşteri (zorunlu), konu (zorunlu, ≤200), tutar (zorunlu, >0, KDV hariç,
    ≤2 ondalık), teklif tarihi (varsayılan bugün, kurum saat dilimi), geçerlilik tarihi (isteğe
    bağlı, teklif tarihinden önce olamaz), sorumlu (varsayılan oluşturan), not; kalem yok.
    `TKF-YYYY` yılı oluşturma yılı, sayaç her yıl ve kurum için 001'den.
  - Roller: Sahip ve Satış kurumun tüm müşteri ve tekliflerini yazar; Finans ve Görüntüleyici
    okur.
  - Teklif Hattı ekranı: üç özet kart (açık hat toplamı = GÖNDERİLDİ + REVİZYONDA geçerli tutar,
    TASLAK hariç; açık teklif sayısı; ortalama yaş = gönderilmeden bugüne gün), tablo (No,
    müşteri, konu, tutar, durum, yaş, sorumlu), durum filtresi, müşteri/no araması, son
    değişiklik sırası, 50'lik sayfa.

## Acceptance criteria
- [ ] AC-1 — Sahip ve Satış rolündeki kullanıcı yalnız unvanla da, tüm alanlar doluyken de yeni
  müşteri kartı oluşturur; kart listede Türkçe alfabe sırasındaki yerinde görünür ve boşluk
  düzeltmesi (Req 2) uygulanmış haliyle saklanır.
- [ ] AC-2 — Kurala uymayan girişler kaydedilmez ve alanın yanında mesajla reddedilir: boş ya da
  yalnız boşluk unvan, 201 karakter unvan, 101 karakter yetkili, 255 karakter ya da biçimsiz
  e-posta, 6 rakamlı ya da harf içeren telefon, 11. etiket, 31 karakter etiket; sınır değerleri
  (200, 100, 254, 30 karakter; 7 rakam; 10 etiket) kabul edilir.
- [ ] AC-3 — Kurum içinde aynı unvanla ikinci kart açılamaz: büyük/küçük harf farkı, Türkçe
  `İ/i`–`I/ı` eşlemesi ("İLGAZ"/"ilgaz") ve baştaki/sondaki/ardışık boşluk farkı aynı unvan
  sayılır; noktalama farkı farklı unvandır; başka kurumdaki aynı unvan oluşturmayı engellemez.
  Mesaj mevcut kartın unvanını verir.
- [ ] AC-4 — Sahip ve Satış mevcut kartın her alanını düzenler; kendi unvanını değiştirmeden
  kaydetmek çakışma sayılmaz; başka bir kartın unvanına çevirmek AC-3'teki gibi reddedilir.
- [ ] AC-5 — İki kullanıcı aynı kartı açar, ikisi ardışık kaydeder: ikinci kayıt reddedilir,
  birincinin değişikliği korunur ve ikinci kullanıcı çakışma mesajını görür.
- [ ] AC-6 — Liste unvana göre Türkçe alfabe sırasıyla (ör. "Çınar" "Cevher"den sonra, "Ilgaz"
  "İnci"den önce) 50'lik sayfalanır ve toplam sayıyı gösterir; 51. kart ikinci sayfadadır.
  Arama unvan, yetkili ve etikette büyük/küçük harf ve Türkçe karaktere duyarsız eşleşir
  ("cinar" → "Çınar Mimarlık").
- [ ] AC-7 — Finans ve Görüntüleyici listeyi ve kartı görür; oluşturma/düzenleme kontrolleri
  gösterilmez; bu iki rolün oluşturma ve düzenleme istekleri sunucuda reddedilir (rol başına,
  istek başına test) ve veri değişmez.
- [ ] AC-8 — A kurumunun kullanıcısı B kurumunun müşterisini listede görmez, aramada bulmaz,
  kimliğiyle açamaz ve düzenleyemez; dört durumda da yanıt "bulunamadı" ile aynıdır ve B'nin
  verisi değişmez. Oturumsuz ya da süresi dolmuş oturumla müşteri istekleri reddedilir.
- [ ] AC-9 — Müşteri oluşturma, düzenleme ve reddedilen istekler sırasında üretilen uygulama
  loglarında yetkili kişi adı, e-posta ve telefon bulunmaz (log çıktısı üzerinde test).
- [ ] AC-10 — Müşteriler listesinin başarı, boş, aramada sonuç yok, yükleniyor, hata ve salt
  okunur durumları mockup'la (yapısal kontrol listesi) uyumludur.
- [ ] AC-11 — Kart panelinin form, doğrulama hatası, aynı unvan, kaydediliyor, kayıt hatası,
  çakışma, salt okunur, yetki yok, kart yükleniyor ve kart yüklenemedi durumları mockup'la
  (yapısal kontrol listesi) uyumludur; kayıt hatası ve çakışmada girilen değerler kaybolmaz;
  kart bulunamadığında panel kapanır ve liste kalır.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 1 (A-1 kart paneli yükleme durumları, mockup sürüm 2) |
| Fix rounds | 3 (R-06 sınırı) |
| Review findings: real / noise / deferred | 14 / 5 / 1 (B-17) — review 4 tur + VERIFY 1 tur |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 (henüz yayında değil) |
