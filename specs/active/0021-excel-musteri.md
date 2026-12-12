# Spec 0021 — Excel'den müşteri aktarımı

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0021-plan.md`
- Self-critique: done
- Source: `docs/domain.md` v1 kapsamı ("Excel içe aktarım (müşteri, açık teklif, gider — zorunlu)"),
  hassas alan 5, `docs/security.md` Input & output, `docs/testing.md` madde 6; bölme kararı: altyapı
  ve müşteriler bu spec, açık teklifler ve giderler ayrı spec'ler (hilalnurtinas, önceden onay,
  2026-12-12)
- Design: Mockup: yayımlanmadı (insan kararı) · kaynak: docs/design/mockups/0021/index.html (bu taslağın
  commit'i)

## Intent
Yeni bir kurum, müşteri listesini zaten bir Excel dosyasında tutuyor. Müşterileri tek tek yazmak
yerine dosyayı yükleyip bir kerede aktarabilsin: önce ne olacağını görsün, hatalı satır varsa hangi
hücrede neyin yanlış olduğunu öğrensin, düzeltip yeniden yüklesin; hepsi geçerliyse tek tıkla
aktarsın. Dosya güvenilmeyen girdidir: boyutu ve satır sayısı sınırlıdır, makro ve formül
çalıştırılmaz, doğrulamadan geçmeyen hiçbir şey yazılmaz (hep-ya-hiç).

Başarı ölçütleri:
- 300 müşterilik bir liste şablona yapıştırılıp tek yüklemede aktarılır.
- Hatalı bir dosya hiçbir kayıt bırakmaz; hata raporu her sorunu hücre adresiyle söyler.

Bilinçli olarak yapılmayanlar: açık teklif ve gider aktarımı (ayrı spec'ler; bu spec'in altyapısını
kullanır), mevcut müşteriyi güncelleme (upsert), `.xls`/`.csv`/`.ods`, birden çok sayfa, aktarımı geri
alma (müşteri silinmez; 0005 Req 6), arka planda iş kuyruğu.

## Requirements
1. **Giriş noktası:** Müşteriler sayfasında Sahip ve Satış için "Excel'den aktar" düğmesi vardır;
   sağda aktarım paneli açılır. Finans ve Görüntüleyici düğmeyi görmez; sunucu bu rollerin aktarım
   isteklerini reddeder (403).
2. **Şablon:** panelde "Şablonu indir" bağlantısı sunucunun ürettiği `musteri-sablonu.xlsx`
   dosyasını indirir: tek sayfa "Müşteriler", ilk satır başlıklar **Unvan**, **Yetkili kişi**,
   **E-posta**, **Telefon**, **Etiketler**; ikinci satır örnek değil boştur. Panel, etiketlerin
   virgülle ayrıldığını ve yalnız Unvan'ın zorunlu olduğunu söyler.
3. **Dosya kuralları** (hassas alan 5): yalnız `.xlsx` (Office Open XML çalışma kitabı) kabul edilir;
   uzantıya değil içeriğe bakılır. Makrolu çalışma kitabı (`.xlsm` ya da içinde VBA projesi olan),
   şifreli, bozuk ya da `.xlsx` olmayan dosya reddedilir: "Dosya okunamadı. Yalnız .xlsx biçiminde,
   makrosuz Excel dosyası yükleyin." En fazla **5 MB**; büyükse "Dosya 5 MB'tan büyük." Açılmış
   (sıkıştırılmamış) içerik sınırı aşılırsa (sıkıştırma bombası) aynı "Dosya okunamadı" iletisi.
   Yalnız ilk sayfa okunur; ilk satır başlıktır.
4. **Başlıklar:** sütunlar başlık adıyla eşleşir (Türkçe büyük/küçük harf ve baş/son boşluk farkı
   gözetilmez; sıra serbesttir). "Unvan" başlığı yoksa ya da bir başlık iki kez geçiyorsa dosya
   reddedilir: "Başlık satırında Unvan sütunu yok." / "Başlık satırında '<ad>' iki kez geçiyor."
   Tanınmayan başlıklı sütunlar okunmaz; önizleme bunları "Okunmayan sütunlar: …" diye söyler.
5. **Satırlar:** başlıktan sonraki, en az bir tanınan hücresi dolu her satır bir müşteridir; tümüyle
   boş satırlar atlanır. En fazla **10.000** veri satırı; fazlası "Dosyada 10.000'den fazla satır
   var." ile reddedilir. Veri satırı yoksa "Dosyada aktarılacak satır yok."
6. **Hücre değerleri** metin olarak okunur: sayı hücresi yazıldığı gibi (telefon `5321234567`),
   tarih ve mantıksal hücreler görüntülenen metniyle. **Formül çalıştırılmaz:** formül içeren
   hücrenin formülü değerlendirilmez, önbellekteki sonucu da kullanılmaz; hücre "C14: Formül içeren
   hücre kabul edilmez." hatasıdır. `=`, `+`, `-`, `@` ile başlayan metin hücreleri formül değil düz
   metindir ve diğer metinler gibi doğrulanır (formül enjeksiyonu; `docs/security.md`).
7. **Doğrulama:** her satır müşteri kartının alan kurallarıyla doğrulanır (0005 Req 2: kırpma, uzunluk,
   e-posta ve telefon biçimi, etiket sayısı ve uzunluğu; etiketler virgülle ayrılır). Unvan benzersizliği
   (0005 Req 3, Türkçe harf kuralları) hem kurumun mevcut kartlarına hem dosyanın kendi satırlarına
   karşı denetlenir.
8. **Önizleme:** kullanıcı dosyayı seçince sunucu dosyayı doğrular ama **hiçbir şey yazmaz**. Sonuç:
   - Geçerliyse: "<N> müşteri aktarılmaya hazır." ve ilk 10 satırın önizleme tablosu (Unvan, Yetkili
     kişi, E-posta, Telefon, Etiketler), "Aktar" ve "Vazgeç".
   - Hatalıysa: "<K> hata bulundu. Dosyayı düzeltip yeniden yükleyin; hiçbir müşteri aktarılmadı."
     ve hata listesi, her satırda hücre adresi ve neden: "C14: E-posta geçerli değil.", "A7: Unvan
     boş olamaz.", "A22: Bu unvan 9. satırda da var.", "A30: Bu unvanla bir müşteri zaten var."
     Liste satır sırasıyladır, en çok 200 hata gösterir ("ve <M> hata daha"). "Aktar" yoktur.
9. **Aktarım (hep-ya-hiç):** "Aktar" aynı dosyayı yeniden gönderir; sunucu dosyayı **yeniden
   doğrular** ve geçerliyse tüm müşterileri tek transaction'da yazar; tek bir satır bile geçersizse
   ya da yazma sırasında bir çakışma çıkarsa (önizlemeden sonra başka biri aynı unvanı açtı) hiçbir
   müşteri yazılmaz ve hata listesi döner. Başarıda panel "<N> müşteri aktarıldı." der, liste yenilenir.
10. **Olay kaydı:** başarılı aktarım tek bir "Müşteriler Excel'den aktarıldı" olayı yazar: aktarılan
    müşteri sayısı, kullanıcı, zaman. Dosya adı, hücre içerikleri ve kişisel veri olaya yazılmaz.
11. **KVKK ve loglar:** yetkili kişi, e-posta ve telefon değerleri loglara, olay kaydına ve hata
    iletilerine yazılmaz; hata iletileri değeri tekrar etmez, yalnız hücre adresi ve nedeni söyler
    (unvan hataları dahil: "Bu unvanla bir müşteri zaten var." unvanı yazmaz). Yüklenen dosya diske
    ya da veritabanına saklanmaz; istek bitince bellekten atılır.
12. **Yetki ve izolasyon:** aktarım yalnız oturumdaki kurumun müşterilerini yazar; benzersizlik başka
    kurumun unvanlarına bakmaz ve onları sızdırmaz. Oturumsuz istek reddedilir.
13. **Hız:** 10.000 satırlık geçerli dosyanın önizlemesi ve aktarımı ayrı ayrı < 10 sn; reddedilen
    büyük dosya < 2 sn'de döner.

## User experience
- Flow: Müşteriler → "Excel'den aktar" → sağda panel ("Şablonu indir", "Dosya seç") → dosya seçilir →
  "Dosya denetleniyor…" → önizleme (geçerli: özet + ilk 10 satır + "Aktar"/"Vazgeç"; hatalı: hata
  listesi + "Başka dosya seç") → "Aktar" → "Aktarılıyor…" → "<N> müşteri aktarıldı." + "Kapat"; liste
  yenilenmiş.
- States: panel boş (şablon + dosya seç) · denetleniyor · geçerli önizleme · hata listesi · dosya
  reddedildi (biçim/boyut/satır/başlık) · aktarılıyor · aktarıldı · aktarım başarısız (yeniden
  doğrulamada hata ya da çakışma: hata listesi, "hiçbir müşteri aktarılmadı") · ağ hatası ("Dosya
  gönderilemedi. Bağlantınızı kontrol edip tekrar deneyin.") · Finans/Görüntüleyici: düğme yok.
- Accessibility: dosya seçici etiketli ve klavyeyle erişilir; denetleme ve aktarım sırasında panel
  `aria-busy`; sonuç özeti `role="status"`, hata listesi başlıklı liste ve ilk hata odaklanmaz (liste
  okunur); "Aktar" yalnız geçerli önizlemede vardır.
- Design reference: Mockup: yayımlanmadı (insan kararı) · kaynak: docs/design/mockups/0021/index.html
- Mobile: panel tam genişlik; önizleme tablosu kendi kutusunda yatay kayar, sayfa kaymaz.

## Constraints & out of scope
- Hassas alan 5 (Excel içe aktarım), 4 (yetki), 6 (KVKK): sınırlar `docs/security.md` Input & output.
- Excel kütüphanesi yalnız Infrastructure'da; Application dosyayı bir arayüz üzerinden satır/hücre
  metni olarak alır (`docs/architecture.md` yasak bağımlılık 2). Yazma, Customers modülünün komutuyla
  yapılır (Import modülü müşteri tablosuna doğrudan yazmaz).
- Performans: Req 13.
- Dışarıda: açık teklif ve gider aktarımı (ayrı spec'ler); mevcut müşteriyi güncelleme, birleştirme;
  aktarımı geri alma; `.xls`, `.csv`, `.ods`; birden çok sayfa; sütun eşleme ekranı; arka plan işi ve
  ilerleme çubuğu (aktarım istek içinde biter).

## Öz-eleştiri kararları (hilalnurtinas, önceden onay, 2026-12-12)
- **Formül hücresi reddedilir** (Req 6): önbellekteki sonucu almak, kullanıcının görmediği bir değeri
  yazmak olurdu; formülü metin almak ise "=" ile başlayan unvanlar üretirdi. Önekli düz metin
  hücreleri (`=`, `+`, `-`, `@`) kabul edilir, dışa aktarımda kaçışlanır (`docs/security.md`).
- **Durumsuz iki istek** (Req 8–9): önizleme ve aktarım aynı dosyayla ayrı isteklerdir; sunucu dosyayı
  saklamaz (KVKK, Req 11) ve aktarımda yeniden doğrular. Geçici iş tablosu gerekmez (mimarideki "aktarım
  işi durumu" bu spec'te kullanılmaz).
- **Excel kütüphanesi plan aşamasında** seçilir (`docs/security.md` Dependencies: amaç, lisans, bakım,
  zafiyet); ticari lisanslı paket yok.
- Hata listesi 200 ile sınırlı; tanınmayan sütunlar hata değil, önizlemede söylenir.
- Mockup Artifacts'a yayımlanmaz (0007'den beri insan kararı).

## Acceptance criteria
- [x] AC-1 — Şablon: "Şablonu indir" beş başlıklı, tek sayfalı `.xlsx` verir; bu dosya doldurulup
  yüklenince başlıklar tanınır.
- [x] AC-2 — Geçerli dosya: 3 satırlı geçerli dosya önizlemede "3 müşteri aktarılmaya hazır." ve
  satırları gösterir, veritabanına hiçbir şey yazılmaz; "Aktar" sonrası 3 kart 0005 kurallarıyla
  normalleşmiş hâlde vardır ve tek bir aktarım olayı yazılmıştır.
- [x] AC-3 — Hep-ya-hiç: 100 satırdan biri geçersizken önizleme ve aktarım hata listesini hücre
  adresiyle döner ve hiçbir müşteri yazılmaz; önizlemeden sonra başka kullanıcı aynı unvanı açarsa
  aktarım hiçbir müşteri yazmadan çakışmayı satırıyla bildirir.
- [x] AC-4 — Alan kuralları ve benzersizlik: boş unvan, uzun unvan, geçersiz e-posta, geçersiz telefon,
  11 etiket, dosya içi tekrar unvan (Türkçe harf farkıyla "İLGAZ"/"ilgaz") ve mevcut kartla aynı unvan
  her biri doğru hücre adresi ve iletiyle raporlanır; başka kurumdaki aynı unvan engel değildir.
- [x] AC-5 — Dosya reddi: `.xlsm` (uzantısı `.xlsx`'e çevrilmiş olsa da), şifreli, bozuk, `.csv`'nin
  adı `.xlsx` yapılmış, 5 MB'tan büyük, sıkıştırma bombası, 10.001 satırlı, Unvan başlıksız ve çift
  başlıklı dosyalar belirtilen iletiyle reddedilir ve hiçbir şey yazılmaz.
- [x] AC-6 — Formül: formül içeren hücre hatadır ve formül değerlendirilmez; `=HYPERLINK(...)`, `+90…`,
  `-`, `@` ile başlayan metin hücreleri düz metin olarak saklanır ve kartta aynen görünür.
- [x] AC-7 — Hücre türleri ve satırlar: sayı hücresindeki telefon metin olarak okunur; tümüyle boş satırlar
  atlanır; tanınmayan sütunlar okunmaz ve önizlemede adlarıyla söylenir; başlık sırası serbesttir.
- [x] AC-8 — Yetki, izolasyon, KVKK: Finans ve Görüntüleyici düğmeyi görmez ve istekleri 403 alır;
  oturumsuz istek 401; aktarım yalnız kendi kurumuna yazar; e-posta, telefon, yetkili kişi değerleri ve
  dosya adı loglarda, olay kaydında ve hata iletilerinde geçmez.
- [x] AC-9 — Hız: 10.000 satırlık geçerli dosyanın önizlemesi ve aktarımı ayrı ayrı < 10 sn.
- [x] AC-10 — Ekran mockup'la aynı anlamda (masaüstü 1440×900 ve mobil 390×844; `docs/process.md`
  yapısal kontrol listesi): panelin tüm durumları.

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
| Fix rounds | 4 (R-06 kök neden analizi fix-4 öncesi, plan A-5) |
| Review findings: real / noise / deferred | 27 / 4 / 3 (review 1: 16/1/0; review 2: 4/0/0; review 3: 4/2/0; review 4: 3/0/0; review 5: 0/0/1 → B-26; VERIFY 1: 0/1/2 → B-27, B-28) |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 |
