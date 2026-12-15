# Spec 0032 — Aylık tekrarlı ve elle dağıtım şablonu

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0032-plan.md`
- Self-critique: done

## Intent
Satış sorumlusu ve şirket sahibi, kazandıkları işin gelirini gerçeğe uygun planlamak istiyor. Bugün
kazanma sihirbazı yalnız "tek seferlik" ve "N eşit aylık taksit" sunuyor (spec 0011); aylık
bakım/abonelik sözleşmeleri ve düzensiz ödeme takvimli işler (ör. %30 peşin, %70 teslimde) yanlış
planlanıyor ya da Excel'e kaçıyor. Bu spec sihirbaza iki şablon ekler: **aylık tekrarlı (bitişli)** —
teklifin geçerli tutarı aylık bedeldir, her ay aynı bedel belirli sayıda ay boyunca — ve **elle** —
kullanıcı satırların dönemini ve tutarını kendisi girer, toplam sözleşme tutarına tam eşit olmadan
kaydedilemez.

Başarı ölçütleri: her iki şablonda satır toplamı her zaman sözleşme tutarına eşittir (BR-6,
invariant 2); kazanma, iş ve plan 0011'deki gibi tek işlemde hep-ya-hiç yazılır; yeni şablonların
satırları tahsilat, iş geçişleri ve karnede mevcut satırlarla aynı davranır.

Bilinçli olarak yapılmayanlar: **süresiz** aylık tekrarlı şablon (ayrı spec — kayan ufuk, BR-6'nın
süresiz yorumu ve sonlandırma davranışı orada), teklifsiz doğrudan sözleşme, açılmış bir işin
şablonunu ya da planını sonradan değiştirmek.

## Requirements
1. **Şablon seçenekleri.** Kazanma sihirbazının 2. adımında dağıtım şablonu dört seçenekten biridir:
   Tek seferlik · Eşit aylık taksit · Aylık tekrarlı · Elle. Varsayılan tek seferliktir. Tek seferlik
   ve eşit aylık taksitin davranışı, sınırları ve mesajları spec 0011'deki gibidir (değişmez).
   Adım 1'de teklifin geçerli tutarı **"Teklif tutarı"** etiketiyle gösterilir (0011'de "Sözleşme
   tutarı"); altında "Geçerli tutar (R1, gönderim 05.12.2026). Sözleşme tutarı 2. adımda şablona göre
   gösterilir; aylık tekrarlıda bu tutar aylık bedeldir." yazar.
2. **Aylık tekrarlı — tutarın anlamı.** Bu şablonda teklifin geçerli tutarı (BR-3: son gönderilmiş
   sürümün tutarı) **aylık bedeldir**; sözleşme tutarı = aylık bedel × ay sayısı. Her satırın tutarı
   tam aylık bedeldir; kuruş farkı oluşmaz. Sihirbaz bunu şablon seçilince açıkça söyler ("Aylık
   bedel ₺45.000,00 — teklifin geçerli tutarı (R1). Sözleşme tutarı = aylık bedel × ay sayısı.").
   `docs/domain.md` BR-4 bu spec'le "sözleşme tutarı teklifin geçerli tutarıdır; aylık tekrarlı
   şablonda geçerli tutar × ay sayısıdır" olarak netleşir; sözleşme tutarı iş açıldıktan sonra yine
   değiştirilemez. REVİZYONDA tekliften kazanılırsa aylık bedel son gönderilmiş sürümün tutarıdır;
   taslak sürüm uyarısı ve "gönderilmedi" davranışı 0011 Req 3'teki gibidir.
3. **Aylık tekrarlı — ay sayısı ve dönemler.** Ay sayısı 2–24 arası tam sayıdır (varsayılan 12); dışı
   ya da boş reddedilir ("Ay sayısı 2 ile 24 arasında olmalı.", alanın yanında). Satırlar başlangıç
   döneminden başlayarak ardışık aylara düşer. Başlangıç döneminin varsayılanı, sınırları,
   kazanma tarihine uyması ve mesajları 0011 Req 5'teki gibidir (kazanma ayı ile en fazla 12 ay
   ilerisi).
4. **Elle — satırlar.** Kullanıcı 1–24 satır girer; her satır bir dönem (takvim ayı) ve kuruşlu bir
   tutardır. Sihirbaz elle şablon seçilince bir satırla açılır: dönemi kazanma ayı, tutarı boş.
   "Satır ekle" yeni satırı bir önceki satırın sonraki ayı ve o anki kalan tutarla (kalan pozitifse;
   değilse boş) ekler; sonraki ay kazanma ayından 23 aydan fazla ileriyse ya da önceki satırın dönemi
   boşsa yeni satırın dönemi boş gelir; 24 satırda "Satır ekle" kapalıdır ve yanında "En fazla 24 satır eklenebilir."
   yazar. Tek satır kaldığında o satırın "Sil" düğmesi kapalıdır.
5. **Elle — kurallar.** Her satırın dönemi kazanma ayı ile kazanma ayından 23 ay sonrası arasındadır
   ("Dönem kazanma ayından önce olamaz.", "Dönem kazanma ayından en fazla 23 ay ileri olabilir.");
   bir dönem en çok bir satırda kullanılır ("Her dönem bir kez kullanılabilir.", tekrarlanan
   satırların hepsinde); tutar en az ₺0,01 ("Tutar en az ₺0,01 olmalı.") ve en çok 2 ondalıktır
   ("Tutar en çok 2 ondalık olabilir."); tutar biçimi formun tr-TR biçimidir (`375.000,15`).
   Boş tutar da "Tutar en az ₺0,01 olmalı." ile reddedilir; boş dönem "Dönem seçin." ile.
   Mesajlar ilgili satırın alanının yanındadır.
6. **Elle — toplam.** Sihirbaz satır toplamını, sözleşme tutarını ve farkı anında gösterir: toplam
   eksikse "Kalan ₺x", fazlaysa "Fazla ₺x", eşitse "Kalan ₺0,00 · toplam eşit". Toplam sözleşme
   tutarına **tam** eşit değilse kayıt yapılmaz ve "Satırların toplamı sözleşme tutarına eşit
   olmalı (kalan ₺x)." ya da "(fazla ₺x)." gösterilir. Boş ya da geçersiz tutarlı satır toplamda 0
   sayılır. Otomatik düzeltme ya da yuvarlama yoktur.
   Kaydedilince satırlar dönem sırasına dizilir.
7. **Önizleme.** Aylık tekrarlıda önizleme tablosu 0011 Req 6'daki gibidir (dönem, tutar; altında
   "Toplam · sözleşme tutarı" ve "12 ay × ₺45.000,00 = ₺540.000,00"). Elle şablonda satır tablosu
   önizlemenin yerini tutar. Önizleme ve toplam girdilerle anında güncellenir; girdi hatalıyken
   aylık tekrarlı önizlemesi "Hataları düzeltince önizleme görünür." gösterir.
8. **Şablon değiştirme.** Sihirbaz açık kaldıkça şablonlar arasında geçişte her şablonun girdileri
   korunur (geri dönünce aynı değerler görünür); "Geri" ile adım 1'e dönüp gelmek de girdileri
   korur. Kaydedilen yalnız seçili şablonun planıdır.
9. **Sunucu doğrulaması.** Req 3, 5 ve 6'daki her kural sunucuda da uygulanır; istemciyi atlayan bir
   istek (ör. 25 ay, 25 satır, 0 satır, tekrarlanan dönem, toplamı tutmayan satırlar, 3 ondalıklı
   tutar) reddedilir ve hiçbir şey yazılmaz. Satır toplamı sözleşme tutarına eşit olmayan bir plan
   hiçbir yoldan yazılmaz (BR-6, invariant 2).
10. **Kayıt.** Kaydetme 0011 Req 7–11'deki gibidir: teklif KAZANILDI, iş (şablon ve parametreleriyle),
    BEKLİYOR satırlar ve olay kaydı tek işlemde; biri yazılamazsa hiçbiri; bir teklif için en fazla
    bir iş; iş numarası kurum sayacından; iptal ya da kapatmada hiçbir şey yazılmaz; eşzamanlı
    işlemde yalnız biri uygulanır.
11. **Görünüm ve olay kaydı.** İş bölümündeki "Dağıtım" satırı: aylık tekrarlıda "Aylık tekrarlı · 12
    ay × ₺45.000,00", elle şablonda "Elle · 2 satır"; sözleşme tutarı ve satırlar 0011'deki gibi.
    "Kazanıldı" olayının ek bilgisi şablonu ve satır sayısını (aylık tekrarlıda ay sayısı) taşır;
    Geçmiş "Kazanıldı · İŞ-NNN" gösterir (değişmez).
12. **Sonraki adımlar.** Yeni şablonların satırları sıradan gelir planı satırlarıdır: İş ve Gelir
    Planı ekranında görünür, tahsilat (kısmi tahsilatla bölme dahil), tahsilatı geri alma, GECİKTİ
    hesabı, iş tamamlama ve iptal, karne gerçekleşmesi ve projeksiyonu bu satırlarda 0011'in
    satırlarındaki gibi çalışır. Bu davranışlarda değişiklik yoktur.
13. **Yetki ve kiracı.** 0011 Req 15–16 aynen: yalnız Sahip ve Satış kazanır; Finans ve
    Görüntüleyici yeni şablonlarla da kazanamaz (düğme yok, sunucu reddeder); başka kurumun teklifi
    "bulunamadı" ile reddedilir ve hiçbir şey yazılmaz; oturumsuz istek reddedilir.

## User experience
- Flow: Teklif paneli → "Kazanıldı" → **Teklifi kazan** sihirbazı adım 1 (0011'deki gibi; tutar
  etiketi "Teklif tutarı") → adım 2:
  şablon radyo grubu (dört seçenek) →
  - Aylık tekrarlı: bilgi kutusu (aylık bedel = geçerli tutar), ay sayısı, başlangıç dönemi,
    önizleme ve "12 ay × ₺45.000,00 = ₺540.000,00" → "Kazan ve iş aç".
  - Elle: satır tablosu (dönem, tutar, "Sil"), "Satır ekle", toplam özeti (satır toplamı, sözleşme
    tutarı, kalan/fazla) → "Kazan ve iş aç".
  - Sonuç: panel KAZANILDI, İş bölümünde yeni "Dağıtım" etiketi ve satırlar.
- States:
  - Adım 1: "Teklif tutarı" etiketi ve açıklaması (diğer adım 1 durumları 0011'deki gibi).
  - Adım 2 · aylık tekrarlı: dolu önizleme (12 ay) · doğrulama hatası (ay sayısı, başlangıç dönemi;
    önizleme yerine "Hataları düzeltince önizleme görünür.").
  - Adım 2 · elle: toplam eşit · toplam eksik (Kalan + hata uyarısı) · toplam fazla (Fazla + hata
    uyarısı) · satır hataları (dönem önce, tekrarlanan dönem, tutar ₺0,01'den küçük) · 24 satır
    sınırı ("Satır ekle" kapalı + açıklama).
  - Adım 2 · kaydediliyor, hata, çakışma: 0011'deki gibi (metin ve davranış değişmez).
  - Teklif paneli · kazanılmış iş: aylık tekrarlı iş · elle iş ("Dağıtım" etiketi ve satırlar).
- Design reference: Mockup: yayımlanmadı (insan kararı) · kaynak: docs/design/mockups/0032/index.html @8431a3a
  (sekmeler: `#kazan-adim1`, `#kazan-aylik-tekrarli`, `#kazan-aylik-tekrarli-hata`, `#kazan-elle`, `#kazan-elle-kalan`,
  `#kazan-elle-fazla`, `#kazan-elle-hata`, `#kazan-elle-24-satir`, `#teklif-kazanildi-tekrarli`,
  `#teklif-kazanildi-elle`); değişmeyen durumlar için docs/design/mockups/0011/index.html.
- Accessibility: şablon radyo grubu `fieldset`/`legend` (dört seçenek); elle satırlarının her alanı
  satır numarasıyla etiketli ("1. satır dönemi", "1. satır tutarı"), "Sil" düğmesi "1. satırı sil"
  adını taşır; satır ekleyince odak yeni satırın dönem alanına, silince bir önceki satırın dönem
  alanına gider; toplam özeti `aria-live="polite"`; hata uyarısı `role="alert"`; alan hataları
  `aria-invalid` + `aria-describedby`; kontrast ≥ 4.5:1; sihirbazın odak tuzağı ve Esc'i 0011'deki
  gibi.

## Constraints & out of scope
- Sensitive area: Para hesapları, Yetki ve roller, Kiracı izolasyonu, Salt ekleme kayıtları
  (`docs/domain.md`, hassas alan 1, 2, 3, 4).
- Para: `decimal`/`numeric(18,2)`, `float` yasak, `AwayFromZero` (`docs/conventions.md`); en büyük
  teklif tutarı (₺999.999.999.999,99) × 24 ay da sözleşme tutarı olarak saklanabilmelidir.
- Bu spec `docs/domain.md`'yi günceller: BR-4 (aylık tekrarlı şablonda sözleşme tutarı = geçerli
  tutar × ay sayısı), "Dağıtım şablonu" terimi (aylık tekrarlı bu spec'te yalnız bitişli; süresiz
  ayrı spec), olay kaydı satırı (kazanma ek bilgisinde satır sayısı).
- Supersedes: 0011 sihirbaz adım 1'in "Sözleşme tutarı" etiketi → "Teklif tutarı" + açıklama
  (Req 1; mockup `#kazan-adim1`); 0011'in geri kalanı aynen geçerli. 0011'in "Split" ve "Kapsam dışı" maddelerindeki aylık tekrarlı (bitişli) ve elle
  şablon bu spec'le gelir; süresiz şablon, teklifsiz iş ve plan düzenleme kapsam dışı kalır.
- Teklif tutarının "aylık" olduğu teklif tarafında işaretlenmez: Teklif Hattı kartları, teklif
  listesi, teklif PDF'i ve müşteri teklif bağlantısı tutarı bugünkü gibi gösterir. Aylık bedel
  anlamı yalnız kazanmada seçilen şablonla doğar. (Kapsam dışı; gerekirse ayrı spec.)
- Kapsam dışı: süresiz aylık tekrarlı şablon (ayrı spec); teklifsiz doğrudan sözleşme; açılmış
  işin şablonunu, satırlarını ya da sözleşme tutarını değiştirmek; kazanmayı geri almak; aylık
  tekrarlıda ay ortası başlangıç ya da kıst (gün bazlı) tutar; elle şablonda yüzde ile giriş.
- Mockup Artifacts'a yayımlanmaz; onaylı sürüm repodaki kaynağın commit'idir, ship galerisi yerel
  dosyadır (`docs/process.md` adım 2'den sapma; 0007'den beri insan kararı, 0032 netleştirme 6).
- Size: tek kullanıcı yeteneği (kazanırken planı seçmek), 13 gereksinim, 11 kabul kriteri. Önerilen
  bölme: aylık tekrarlı ve elle ayrı spec'ler; tek tutuldu — ikisi de aynı sihirbaz adımını, aynı
  sunucu doğrulama yolunu ve aynı BR-6 değişmezini paylaşıyor (öz-eleştiri G5, hilalnurtinas, 2026-12-15).

## Acceptance criteria
- [ ] AC-1 — Sihirbaz adım 2'de dört şablon seçeneği vardır, varsayılan tek seferliktir; tek
  seferlik ve eşit aylık taksit 0011'in AC-5, AC-6 ve AC-7 örnekleriyle aynı sonucu verir; adım 1
  tutarı "Teklif tutarı" etiketi ve açıklamasıyla gösterir.
- [ ] AC-2 — Aylık tekrarlı: geçerli tutarı ₺45.000,00 olan teklif 12 ay, başlangıç 2026-12 ile
  kazanılır → sözleşme tutarı ₺540.000,00; 2026-12 … 2027-11 arası 12 BEKLİYOR satır, her biri
  ₺45.000,00; kuruşlu bedelde (₺1.234,57 × 3) her satır ₺1.234,57 ve toplam ₺3.703,71; her durumda
  satır toplamı sözleşme tutarına eşittir; REVİZYONDA tekliften kazanmada aylık bedel son
  gönderilmiş sürümün tutarıdır.
- [ ] AC-3 — Aylık tekrarlı sınırları: 2 ve 24 ay kabul; 1, 25 ve boş "Ay sayısı 2 ile 24 arasında
  olmalı." ile reddedilir; başlangıç dönemi kazanma ayı ve 12 ay ilerisi kabul, bir ay öncesi ve 13
  ay ilerisi reddedilir; 24 ay × en büyük teklif tutarı (₺999.999.999.999,99) kabul edilir ve
  saklanan sözleşme tutarı ₺23.999.999.999.999,76'dır.
- [ ] AC-4 — Elle: ₺1.250.000,50 sözleşme → 2027-03 ₺875.000,35 ve 2026-12 ₺375.000,15 sırasıyla
  girilir, kaydedilince satırlar 2026-12, 2027-03 sırasıyla BEKLİYOR yazılır; ardışık olmayan
  dönemler ve tutarın tamamı tek satırda kabul edilir.
- [ ] AC-5 — Elle toplam: eksik toplamda "Kalan ₺500.000,20", fazlada "Fazla ₺100.000,00", eşitte
  "Kalan ₺0,00 · toplam eşit" gösterilir; eksik ya da fazla toplamla kayıt yapılmaz ve hata uyarısı
  görünür; toplamı tutmayan istek sunucuda da reddedilir ve hiçbir şey yazılmaz.
- [ ] AC-6 — Elle sınırları (istemci ve sunucu): 1 ve 24 satır kabul; 0 ve 25 satır reddedilir, 24
  satırda "Satır ekle" kapalıdır; dönem kazanma ayı ve +23 ay kabul, −1 ve +24 ay reddedilir; aynı
  dönem iki satırda reddedilir; boş dönem reddedilir; tutar ₺0,01 kabul, boş, ₺0,00, negatif ve 3
  ondalıklı tutar reddedilir (geçersiz tutar toplamda 0 sayılır) —
  her red mesajı ilgili alanın yanındadır.
- [ ] AC-7 — Sihirbaz davranışı: "Satır ekle" sonraki ayı ve pozitif kalanı önerir (sonraki ay +23
  sınırını aşıyorsa dönem boş gelir); tek satırda
  "Sil" kapalıdır; şablon değiştirip geri dönünce ve "Geri" ile adım 1'e gidip gelince girdiler
  korunur; yalnız seçili şablonun planı kaydedilir; önizleme ve toplam anında güncellenir.
- [ ] AC-8 — Hep-ya-hiç ve eşzamanlılık iki yeni şablonla da 0011 AC-8 ve AC-9'daki gibidir: iş,
  satır ya da olay kaydından biri yazılamazsa teklif değişmez ve hiçbir iş ya da satır kalmaz; aynı
  teklif eşzamanlı iki kazanmada tek iş açar.
- [ ] AC-9 — Görünüm ve olay kaydı: İş bölümünde "Aylık tekrarlı · 12 ay × ₺45.000,00" ve
  "Elle · 2 satır"; "Kazanıldı" olayı şablonu ve satır sayısını taşır, Geçmiş "Kazanıldı · İŞ-NNN"
  gösterir; olay kaydı güncellenemez ve silinemez.
- [ ] AC-10 — Sonraki adımlar: aylık tekrarlı ve elle işin satırlarında kısmi tahsilat satırı böler
  ve iş toplamı sözleşme tutarına eşit kalır; dönemi geçmiş BEKLİYOR satır GECİKTİ hesaplanır; iş
  iptalinde tahsil edilmemiş satırlar İPTAL görünür; karne projeksiyonunun planlı geliri bu
  satırları içerir.
- [ ] AC-11 — Ekran durumları mockup 0032'deki sekmelerle aynı anlamdadır; elle satır tablosu
  klavyeyle baştan sona doldurulup kaydedilir, satır ekleme/silmede odak Req'teki yere gider,
  etiketler ve `aria-live` toplam yerindedir. Yetki: Finans ve Görüntüleyici yeni şablonlarla da
  kazanamaz (düğme yok, sunucu reddeder); başka kurumun teklifi "bulunamadı" ile reddedilir ve
  hiçbir şey yazılmaz; oturumsuz istek reddedilir.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 1 (taslak öz-eleştiri kararlarıyla birlikte commit'lendi; ardından yalnız mockup sürümü yazıldı; onaydan sonra değişiklik yok) |
| Fix rounds | 3 (review 1 → fix-1, review 2 → fix-2, review 3 → fix-3; review 4 temiz) |
| Review findings: real / noise / deferred | 6 / 6 / 0 (real: review 1 L-1…L-4, review 2 I-1, review 3 L-1 — hepsi Low/Info; noise: review 1 I-1, I-2, VERIFY 1 V-1…V-4 — Info) |
| Regressions introduced | 0 (fix-2 bir belge yorumunu kaydırdı, review 3 L-1 olarak yakalandı ve fix-3'te düzeldi) |
| Bugs escaped to production | — (ship anında bilinmiyor) |
