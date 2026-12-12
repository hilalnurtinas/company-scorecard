# Spec 0023 — Excel'den gider aktarımı

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0023-plan.md`
- Self-critique: done
- Source: `docs/domain.md` v1 kapsamı ("Excel içe aktarım (müşteri, açık teklif, gider — zorunlu)"), hassas alan
  5, 2, 4, 6; spec 0021 bölme kararı (hilalnurtinas, önceden onay, 2026-12-12); altyapı spec 0021–0022
- Design: Mockup: yayımlanmadı (insan kararı) · kaynak: docs/design/mockups/0023/index.html (bu taslağın
  commit'i)

## Intent
Finans sorumlusu geçmiş ayların giderlerini bir Excel listesinde tutuyor (muhasebe dökümü, banka hareketi
özeti). Giderleri tek tek girmek yerine dosyayı yükleyip aktarabilsin; aktarılan giderler Giderler ekranında ve
karnenin gelir − gider kartında, gider dağılımında ve projeksiyonunda olağan giderler gibi görünür. Akış ve
güvenlik kuralları müşteri ve teklif aktarımıyla aynıdır (spec 0021, 0022): önizleme yazmaz, hatalar hücre
adresiyle söylenir, aynı dosyanın ikinci kez yüklenmesi onaysız geçmez, aktarım hep-ya-hiç, dosya güvenilmeyen
girdidir.

Başarı ölçütleri:
- Bir yıllık gider dökümü (≈ 600 satır) tek yüklemede aktarılır; Giderler ekranının ay toplamları ve kategori özeti
  bunları hemen gösterir.
- Geçmiş aya düşen her aktarılan gider olay kaydında geçmiş ay düzeltmesi olarak işaretlidir (BR-12).

Bilinçli olarak yapılmayanlar: tekrar kuralı aktarımı (kural ekranda bir kez tanımlanır), aktarım sırasında kategori
açma, mevcut gideri güncelleme, aktarımı geri alma (giderler ekranda tek tek silinir), KDV ayrımı.

## Requirements
1. **Giriş noktası:** Giderler ekranında Sahip ve Finans için "Excel'den aktar" düğmesi; sağda aktarım paneli
   (0021–0022 ortak paneli, gider başlıklarıyla). Satış ve Görüntüleyici düğmeyi görmez; sunucu bu rollerin
   isteklerini reddeder (403).
2. **Şablon:** "Şablonu indir" → `gider-sablonu.xlsx`: tek sayfa "Giderler", başlıklar **Tarih**, **Kategori**,
   **Tutar**, **Açıklama**. Panel zorunlu alanları (Tarih, Kategori, Tutar), tutarın KDV hariç olduğunu, kategorinin
   Giderler ekranındaki bir kategori adı olması gerektiğini ve seçilebilir tarih aralığını söyler.
3. **Dosya, başlık, satır ve hücre kuralları** spec 0021 Req 3–6 ve 0022 Req 3 ile aynıdır (okuyucu, sınırlar,
   iletiler, sayı hücresinin Excel hassasiyetinde okunması, özel tarih biçimleri). Zorunlu başlıklar: Tarih, Kategori,
   Tutar.
4. **Alan kuralları** (0019 Req 4 ile aynı; iletiler gider formuyla aynı):
   - **Tarih:** tarih hücresi ya da `GG.AA.YYYY`; geçen yılın Ocak'ından gelecek yılın Aralık'ına kadar (seçilebilir
     aylar, 0019 Req 1).
   - **Kategori:** kurumun mevcut bir gider kategorisinin adı; eşleşme kategori adı kuralıyla (Türkçe büyük/küçük harf
     ve boşluk farkı gözetilmez, 0019 Req 5). Yoksa "Bu adla gider kategorisi yok. Önce Giderler ekranında açın."
   - **Tutar:** sayı hücresi ya da tr-TR metin; 0'dan büyük, en çok iki ondalık, en çok `999.999.999.999,99`.
   - **Açıklama** (isteğe bağlı): en çok 200 karakter.
5. **Önizleme** (hiçbir şey yazmaz): geçerliyse "<N> gider aktarılmaya hazır · toplam <₺tutar>" ve ilk 10 satır
   (Tarih, Kategori, Tutar, Açıklama); kaç satırın geçmiş aya düştüğü ("<K> gider geçmiş aylara yazılacak; olay
   kaydında işaretlenir."); hatalıysa hata listesi. **Olası tekrar:** kurumda aynı tarih, kategori, tutar ve
   açıklamalı bir gider varsa satır "A12: Kurumda aynı tarih, kategori, tutar ve açıklamayla bir gider var." uyarısını
   alır; "Tekrarları da aktar" işaretlenmeden aktarılmaz (0022 Req 5 ile aynı akış).
6. **Aktarım (hep-ya-hiç):** sunucu dosyayı yeniden doğrular; geçerliyse her satır için tekrar kuralına bağlı olmayan
   bir gider yazar ve her biri için olağan "gider eklendi" olayını (geçmiş aya düşüyorsa geçmiş ay işaretiyle, BR-12),
   bütün aktarım için tek bir "Giderler Excel'den aktarıldı" olayı (sayı) yazar. Tek bir satır geçersizse, bir kategori
   arada silindiyse ya da olası tekrarlar onaylanmadan geldiyse hiçbir gider yazılmaz ve hata listesi döner. Başarıda
   "<N> gider aktarıldı."; Giderler ekranı yenilenir.
7. **Görünürlük:** aktarılan giderler Giderler ekranında (ay listesi, ay toplamı, kategori özeti), karnede (gelir −
   gider, gider dağılımı, geçmiş ay işareti; spec 0020) olağan giderler gibi görünür ve tek tek düzenlenip silinebilir.
8. **KVKK ve loglar:** 0021 Req 11 ile aynı; açıklama ve dosya adı loglara, olay kaydına ve hata iletilerine yazılmaz.
9. **Yetki ve izolasyon:** yalnız oturumdaki kurumun kategorileri eşleşir; başka kurumun kategori adı "yok" sayılır.
   Aktaranın güncel rolü Sahip ya da Finans değilse aktarım reddedilir (0022 review 1 L-1 dersi). Oturumsuz istek
   reddedilir.
10. **Hız:** 10.000 satırlık geçerli dosyanın önizlemesi ve aktarımı ayrı ayrı < 15 sn.

## User experience
- Flow: Giderler → "Excel'den aktar" → panel ("Şablonu indir", "Dosya seç") → "Dosya denetleniyor…" → önizleme
  (geçerli: özet + toplam + geçmiş ay notu + ilk 10 satır + olası tekrar uyarıları ve onay kutusu + "Aktar"/"Vazgeç";
  hatalı: hata listesi + "Başka dosya seç") → "Aktarılıyor…" → "<N> gider aktarıldı." + "Kapat"; ekran yenilenmiş.
- States: 0021–0022 panel durumları (boş · denetleniyor · geçerli önizleme · olası tekrar · hata listesi · dosya
  reddedildi · aktarılıyor · aktarıldı · aktarım başarısız · ağ hatası) ve Satış/Görüntüleyici: düğme yok.
- Design reference: Mockup: yayımlanmadı (insan kararı) · kaynak: docs/design/mockups/0023/index.html
- Accessibility: 0021–0022 ile aynı (ortak panel).
- Mobile: panel tam genişlik; önizleme tablosu kendi kutusunda kayar.

## Constraints & out of scope
- Hassas alan 5 (Excel), 2 (para), 4 (roller), 6 (KVKK). Okuyucu ve sınırları değişmez.
- Yazma Expenses modülünün komutuyla yapılır (Import modülü gider tablosuna doğrudan yazmaz).
- Performans: Req 10.
- Dışarıda: tekrar kuralı aktarımı; kategori açma; güncelleme; geri alma; KDV; `.xls`/`.csv`; arka plan işi.

## Öz-eleştiri kararları (hilalnurtinas, önceden onay, 2026-12-12)
- **Kategori önceden var olmalı** (Req 4): yanlış yazılmış ad sessizce yeni kategori açmasın; kategoriler Giderler
  ekranında bir kez açılır (0022'deki müşteri kararıyla aynı).
- **Tekrar kuralı aktarılmaz:** kural bir kez tanımlanır; dökümdeki her satır olağan gider olur (öneri akışı
  bozulmaz).
- **Olası tekrar anahtarı:** tarih + kategori + tutar + normalleşmiş açıklama; engellemez, onay ister (0022 Req 5).
- **Geçmiş ay işareti satır başına** (BR-12): her aktarılan gider kendi "gider eklendi" olayını yazar; karnenin
  "geçmiş ay değişti" işareti doğal olarak çalışır (spec 0020).
- **Rol:** Sahip ve Finans (giderleri yazan roller, 0019); aktaranın güncel rolü veritabanından denetlenir.
- Mockup Artifacts'a yayımlanmaz (0007'den beri insan kararı).

## Acceptance criteria
- [x] AC-1 — Şablon: "Şablonu indir" dört başlıklı tek sayfalı `.xlsx` verir; doldurulup yüklenince başlıklar
  tanınır.
- [x] AC-2 — Geçerli dosya: 3 satırlı dosya önizlemede sayıyı, toplamı, geçmiş ay sayısını ve satırları gösterir,
  hiçbir şey yazmaz; "Aktar" sonrası 3 gider tekrar kuralına bağlı olmadan yazılır, her biri için "gider eklendi"
  olayı (geçmiş aya düşenler işaretli, açıklama olayda yok) ve tek bir aktarım olayı vardır.
- [x] AC-3 — Hep-ya-hiç: 100 satırdan biri geçersizken hiçbir gider ve olay yazılmaz; önizlemeden sonra bir satırın
  kategorisi silinirse aktarım hiçbir şey yazmadan hatayı satırıyla bildirir; yazma sırasında düşen kayıt her şeyi
  geri alır.
- [x] AC-4 — Alan kuralları: boş ve seçilebilir aralık dışı tarih, `GG.AA.YYYY` dışı metin tarih, olmayan ve başka
  kurumdaki kategori, Türkçe harf farkıyla eşleşen kategori (kabul), sıfır/negatif/üç ondalıklı tutar, sayı hücresindeki
  ondalıklı tutar (kabul, kuruşu kuruşuna), 201 karakterlik açıklama her biri doğru hücre adresi ve iletiyle raporlanır.
- [x] AC-5 — Olası tekrar: aynı dosya ikinci kez yüklendiğinde bütün satırlar uyarı alır; onaysız aktarım reddedilir,
  onaylı aktarım yazar.
- [x] AC-6 — Görünürlük: aktarılan giderler Giderler ekranının ay listesinde, toplamında ve kategori özetinde, karnenin
  gelir − gider kartında ve gider dağılımında görünür; geçmiş aya düşen gider karnedeki "geçmiş ay değişti" işaretini
  koyar; aktarılan bir gider düzenlenip silinebilir.
- [x] AC-7 — Dosya kuralları ve güvenlik 0021 ile aynı: makrolu/bozuk dosya ve formül hücresi aynı iletilerle
  reddedilir (gider ucunda örnek ret testleri).
- [x] AC-8 — Yetki, izolasyon, KVKK: Satış ve Görüntüleyici 403, oturumsuz 401, güncel rolü Finans'tan Satış'a
  çekilmiş aktaran 403; başka kurumun kategorisi eşleşmez; açıklama ve dosya adı loglarda, olay kaydında ve hata
  iletilerinde geçmez.
- [x] AC-9 — Hız: 10.000 satırlık geçerli dosyanın önizlemesi ve aktarımı ayrı ayrı < 15 sn.
- [x] AC-10 — Ekran mockup'la aynı anlamda (1440×900 ve 390×844; `docs/process.md` yapısal kontrol listesi): panelin
  tüm durumları, geçmiş ay notu ve olası tekrar dahil.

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
| Fix rounds | 3 |
| Review findings: real / noise / deferred | 4 / 2 / 1 (review 1: 2/2/0; VERIFY 1: 1/0/1 → B-32; review 3: 1/0/0) |
| Regressions introduced | 1 (fix-2 arama kutusunu sağa itti; review 3'te yakalandı, fix-3 — birleşmeden önce) |
| Bugs escaped to production | 0 |
