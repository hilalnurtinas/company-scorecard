# Spec 0022 — Excel'den açık teklif aktarımı

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0022-plan.md`
- Self-critique: done
- Source: `docs/domain.md` v1 kapsamı ("Excel içe aktarım (müşteri, açık teklif, gider — zorunlu)"), hassas alan
  5, 2, 4, 6; spec 0021 bölme kararı (altyapı ve müşteriler 0021, açık teklifler bu spec, giderler ayrı spec;
  hilalnurtinas, önceden onay, 2026-12-12)
- Design: Mockup: yayımlanmadı (insan kararı) · kaynak: docs/design/mockups/0022/index.html (bu taslağın
  commit'i)

## Intent
Kurum, sisteme geçmeden önce gönderdiği ve henüz sonuçlanmamış teklifleri bir Excel listesinde tutuyor. Bu
teklifleri tek tek girip göndermek yerine dosyayı yükleyip aktarabilsin; aktarılan teklifler GÖNDERİLDİ olarak
Teklif Hattı'na, açık teklif kartına ve karneye girer. Akış ve güvenlik kuralları müşteri aktarımıyla aynıdır
(spec 0021): önizleme yazmaz, hatalar hücre adresiyle söylenir, aktarım hep-ya-hiç, dosya güvenilmeyen girdidir.

Başarı ölçütleri:
- 150 açık teklifin listesi şablona yapıştırılıp tek yüklemede aktarılır; Teklif Hattı özeti ve karnenin açık
  teklif kartı bunları hemen gösterir.
- Hatalı ya da aynı dosyanın ikinci kez yüklenmesi sessiz kalmaz.

Bilinçli olarak yapılmayanlar: gider aktarımı (ayrı spec), TASLAK / REVİZYONDA / sonuçlanmış (KAZANILDI,
KAYBEDİLDİ, VAZGEÇİLDİ) teklif aktarımı, revizyon geçmişi, eksik müşterinin aktarım sırasında açılması, mevcut
teklifi güncelleme, aktarımı geri alma (teklif silinmez; 0006 Req 5).

## Requirements
1. **Giriş noktası:** Teklifler sekmesinde Sahip ve Satış için "Excel'den aktar" düğmesi; sağda aktarım paneli
   (0021'deki panelin aynısı, teklif başlıklarıyla). Finans ve Görüntüleyici düğmeyi görmez; sunucu bu rollerin
   isteklerini reddeder (403).
2. **Şablon:** "Şablonu indir" → `teklif-sablonu.xlsx`: tek sayfa "Teklifler", başlıklar **Müşteri**, **Konu**,
   **Tutar**, **Teklif tarihi**, **Gönderim tarihi**, **Geçerlilik tarihi**, **Sorumlu**, **Not**. Panel zorunlu
   alanları (Müşteri, Konu, Tutar, Teklif tarihi), tutarın KDV hariç olduğunu, sorumlunun e-postayla yazıldığını
   ve müşterilerin önce aktarılması gerektiğini söyler.
3. **Dosya, başlık, satır ve hücre kuralları** spec 0021 Req 3–6 ile aynıdır (yalnız makrosuz `.xlsx`, 5 MB,
   10.000 veri satırı, ilk çalışma sayfası, başlık eşleme, boş satır, formül hücresi hatası, önekli metin düz metin;
   okuyucunun sınırları ve iletileri değişmez). Zorunlu başlıklar: Müşteri, Konu, Tutar, Teklif tarihi; eksikse
   "Başlık satırında '<ad>' sütunu yok."
4. **Alan kuralları** (0006 Req 1 ile aynı; iletiler teklif formuyla aynı):
   - **Müşteri:** kurumun mevcut bir müşteri kartının unvanı; eşleşme 0005 Req 3'teki gibi Türkçe harf ve boşluk
     kurallarıyla. Yoksa "Bu unvanla müşteri yok. Önce müşteriyi açın ya da aktarın."
   - **Konu:** 1–200 karakter.
   - **Tutar:** sayı hücresi ya da tr-TR metin (`1.250.000,50`, `1250000,5`); 0'dan büyük, en çok
     `999.999.999.999,99`, en çok 2 ondalık. Başka biçim (`1,250,000.50`) ya da kuruş hassasiyetini aşan sayı
     reddedilir.
   - **Teklif tarihi:** tarih hücresi ya da `GG.AA.YYYY`; bugünden (kurum saat dilimi) ileri olamaz.
   - **Gönderim tarihi** (isteğe bağlı; boşsa teklif tarihi): teklif tarihinden önce ve bugünden ileri olamaz.
   - **Geçerlilik tarihi** (isteğe bağlı): teklif tarihinden önce olamaz.
   - **Sorumlu** (isteğe bağlı; boşsa aktaran kullanıcı): kurumun Sahip ya da Satış rolündeki bir kullanıcısının
     e-postası (büyük/küçük harf duyarsız). Değilse "Bu e-postayla Sahip ya da Satış rolünde kullanıcı yok."
   - **Not** (isteğe bağlı): en çok 2.000 karakter.
5. **Önizleme** (hiçbir şey yazmaz): geçerliyse "<N> teklif aktarılmaya hazır · toplam <₺tutar>" ve ilk 10 satır
   (Müşteri, Konu, Tutar, Teklif tarihi, Gönderim tarihi, Sorumlu); hatalıysa 0021 Req 8'deki hata listesi.
   **Olası tekrar:** kurumda aynı müşteri, konu, tutar ve teklif tarihine sahip bir teklif varsa (durumu ne olursa
   olsun) satır "A12: Kurumda aynı müşteri, konu, tutar ve teklif tarihiyle bir teklif var (TKF-2026-014)." uyarısını
   alır. Uyarı aktarımı engellemez; önizleme "<K> satır olası tekrar" diye söyler ve "Aktar" düğmesi yanında
   "Tekrarları da aktar" onay kutusu ister (işaretlenmeden "Aktar" pasif).
6. **Aktarım (hep-ya-hiç):** sunucu dosyayı yeniden doğrular; geçerliyse her satır için bir teklif açar ve aynı
   işlemde gönderir: durum GÖNDERİLDİ, R0 Gönderim tarihinde gönderilmiş, numara `TKF-YYYY-NNN` (aktarım anının
   yılı, 0006 Req 2), numaralar dosya sırasıyla ve boşluksuz. Her teklif için olağan olaylar yazılır (oluşturma ve
   TASLAK → GÖNDERİLDİ geçişi, gönderim tarihiyle) ve bütün aktarım için tek bir "Teklifler Excel'den aktarıldı"
   olayı (sayı). Tek bir satır geçersizse, arada bir müşteri ya da sorumlu uygunluğunu yitirdiyse ya da olası
   tekrarlar onaylanmadan geldiyse hiçbir teklif yazılmaz ve hata listesi döner. Başarıda "<N> teklif aktarıldı.";
   liste yenilenir.
7. **Görünürlük:** aktarılan teklifler Teklif Hattı listesinde ve özetinde (açık hat, ortalama yaş gönderim
   tarihinden), karnenin açık teklif kartında ve müşteri kartının teklif listesinde olağan teklifler gibi görünür;
   kazanma, kaybetme, revizyon akışları onlarda da çalışır.
8. **KVKK ve loglar:** 0021 Req 11 ile aynı; ek olarak konu, not ve sorumlu e-postası loglara, olay kaydına ve hata
   iletilerine yazılmaz (hata iletisi değeri tekrar etmez; olası tekrar uyarısı yalnız mevcut teklifin numarasını
   söyler).
9. **Yetki ve izolasyon:** yalnız oturumdaki kurumun müşterileri ve kullanıcıları eşleşir; başka kurumun müşteri
   unvanı ya da kullanıcı e-postası "yok" sayılır ve sızdırılmaz. Oturumsuz istek reddedilir.
10. **Hız:** 10.000 satırlık geçerli dosyanın önizlemesi ve aktarımı ayrı ayrı < 15 sn.

## User experience
- Flow: Teklif Hattı → Teklifler → "Excel'den aktar" → panel ("Şablonu indir", "Dosya seç") → "Dosya denetleniyor…" →
  önizleme (geçerli: özet + toplam + ilk 10 satır + olası tekrar uyarıları ve onay kutusu + "Aktar"/"Vazgeç"; hatalı:
  hata listesi + "Başka dosya seç") → "Aktarılıyor…" → "<N> teklif aktarıldı." + "Kapat"; liste yenilenmiş.
- States: 0021'in panel durumları (boş · denetleniyor · geçerli önizleme · hata listesi · dosya reddedildi ·
  aktarılıyor · aktarıldı · aktarım başarısız · ağ hatası · Finans/Görüntüleyici düğme yok) ve **olası tekrar**
  (uyarı listesi, onay kutusu işaretlenmeden "Aktar" pasif).
- Design reference: Mockup: yayımlanmadı (insan kararı) · kaynak: docs/design/mockups/0022/index.html
- Accessibility: 0021 ile aynı; onay kutusu etiketli, uyarı listesi başlıklı.
- Mobile: panel tam genişlik; önizleme tablosu kendi kutusunda kayar.

## Constraints & out of scope
- Hassas alan 5 (Excel), 2 (para: `numeric(18,2)`, tutar ayrıştırma sunucuda), 4 (roller), 6 (KVKK).
- Okuyucu ve sınırları spec 0021'deki gibidir (`ISpreadsheetReader`); bu spec okuyucuya hücre türünü (metin, sayı,
  tarih) bildirme yeteneği ekleyebilir, güvenlik sınırları gevşetilmez.
- Yazma Quotes modülünün komutuyla yapılır (Import modülü teklif tablosuna doğrudan yazmaz).
- Performans: Req 10.
- Dışarıda: gider aktarımı; TASLAK/REVİZYONDA/sonuçlanmış teklif; revizyon geçmişi; müşteri oluşturma; güncelleme;
  geri alma; `.xls`/`.csv`; sütun eşleme ekranı; arka plan işi.

## Öz-eleştiri kararları (hilalnurtinas, önceden onay, 2026-12-12)
- **Müşteri önceden var olmalı** (Req 4): aktarım müşteri açmaz; yanlış yazılmış unvan sessizce yeni kart açmasın.
  Müşteri aktarımı (0021) önce yapılır; panel bunu söyler.
- **Olası tekrar engellemez, onay ister** (Req 5): aynı dosyanın ikinci kez yüklenmesi en olası hatadır; ama aynı
  müşteriye aynı tutarla iki teklif gerçek de olabilir. Anahtar: müşteri + normalleşmiş konu + tutar + teklif tarihi.
- **Hücre türü** (Constraints): tutar ve tarih için sayı/tarih hücresi ile tr-TR metin ayrılmalı (`1.250` sayı
  hücresinde 1,25; metinde 1.250); okuyucu hücre türünü bildirir, sınırları değişmez.
- **Yalnız GÖNDERİLDİ:** açık hat ve karne bunu sayar; REVİZYONDA bir revizyon zinciri gerektirir (kapsam dışı).
- Mockup Artifacts'a yayımlanmaz (0007'den beri insan kararı).

## Acceptance criteria
- [x] AC-1 — Şablon: "Şablonu indir" sekiz başlıklı tek sayfalı `.xlsx` verir; doldurulup yüklenince başlıklar
  tanınır.
- [x] AC-2 — Geçerli dosya: 3 satırlı dosya önizlemede sayıyı, toplamı ve satırları gösterir, hiçbir şey yazmaz;
  "Aktar" sonrası 3 teklif GÖNDERİLDİ, R0 gönderim tarihinde gönderilmiş, dosya sırasıyla ardışık numaralı; her biri
  için oluşturma ve gönderim olayı ve tek bir aktarım olayı yazılmıştır.
- [x] AC-3 — Hep-ya-hiç: 100 satırdan biri geçersizken hiçbir teklif ve olay yazılmaz, numara sayacı ilerlemez;
  önizlemeden sonra bir satırın sorumlusu rol değiştirirse (Satış → Finans) aktarım hiçbir şey yazmadan hatayı
  satırıyla bildirir.
- [x] AC-4 — Alan kuralları: mevcut olmayan müşteri, Türkçe harf farkıyla eşleşen müşteri (kabul), boş ve 201
  karakterlik konu, sıfır/negatif/üç ondalıklı/İngilizce biçimli tutar, sayı hücresindeki tutar (kabul), gelecek
  teklif tarihi, teklif tarihinden önceki gönderim ve geçerlilik tarihi, Finans rolündeki ve başka kurumdaki
  sorumlu e-postası, 2.001 karakterlik not her biri doğru hücre adresi ve iletiyle raporlanır.
- [x] AC-5 — Olası tekrar: kurumda aynı müşteri, konu, tutar ve teklif tarihli teklif varken satır uyarıyı mevcut
  numarayla alır; onay kutusu işaretlenmeden aktarım reddedilir (hiçbir şey yazılmaz), işaretliyken aktarılır;
  aynı dosya ikinci kez yüklendiğinde bütün satırlar olası tekrar olarak görünür.
- [x] AC-6 — Görünürlük: aktarılan teklifler Teklif Hattı listesinde, özetinde (ortalama yaş gönderim tarihinden),
  karnenin açık teklif kartında ve müşteri kartında görünür; aktarılan bir teklif kazanılabilir ve revize edilebilir.
- [x] AC-7 — Dosya kuralları ve güvenlik 0021 ile aynı: makrolu/bozuk dosya, formül hücresi ve sınır aşımları aynı
  iletilerle reddedilir (okuyucu testleri ortak; teklif ucunda örnek ret testleri).
- [x] AC-8 — Yetki, izolasyon, KVKK: Finans ve Görüntüleyici 403, oturumsuz 401; başka kurumun müşterisi ve
  kullanıcısı eşleşmez ve sızdırılmaz; konu, not, sorumlu e-postası ve dosya adı loglarda, olay kaydında ve hata
  iletilerinde geçmez.
- [x] AC-9 — Hız: 10.000 satırlık geçerli dosyanın önizlemesi ve aktarımı ayrı ayrı < 15 sn.
- [x] AC-10 — Ekran mockup'la aynı anlamda (1440×900 ve 390×844; `docs/process.md` yapısal kontrol listesi):
  panelin tüm durumları, olası tekrar dahil.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 1 (öz-eleştiri kararları, onaydan önce) |
| Fix rounds | 1 |
| Review findings: real / noise / deferred | 7 / 3 / 5 (review 1: 6/2/1 → B-29; review 2: 0/0/3 → B-30; VERIFY 1: 0/1/1 → B-28) |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 |
