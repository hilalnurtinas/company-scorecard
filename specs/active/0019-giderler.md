# Spec 0019 — Giderler

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0019-plan.md`
- Self-critique: done

## Intent
Finans sorumlusu ve şirket sahibi, ay içindeki giderleri (kira, maaş, taşeron, pazarlama…)
Excel yerine burada tutmak istiyor; "bu ay ne harcadık, nereye harcadık" sorusu ekrandan
cevaplansın. Giderler kurumun tanımladığı kategorilere ayrılır. Kira gibi her ay tekrar eden
giderler bir kez tanımlanır; sonraki aylarda sistem onları önerir, tek tıkla onaylanır (BR-13).
Geçmiş bir aya dokunan her değişiklik olay kaydında görünür (BR-12).

Başarı ölçütleri:
- Finans bir ayın giderlerini tek ekranda girer, düzeltir ve kategoriye göre toplamı görür.
- Tekrarlı bir gider bir kez tanımlanır; sonraki ay yeniden yazılmadan tek tıkla onaylanır.
- Geçmiş aya yapılan gider düzeltmesi sessiz kalmaz; olay kaydına işaretli yazılır.

Bilinçli olarak yapılmayanlar: karnedeki gider tarafı (gelir − gider kartı, gider dağılımı, gider
projeksiyonu — spec 0020), giderlerin Excel'den içe aktarılması (ayrı spec), fatura/belge
ekleme, KDV ayrımı (BR-15), ay kilidi (BR-12), gider onay akışı, bütçe.

## Requirements
1. **Giderler ekranı** açılır: yan menüdeki "Giderler" artık pasif değildir ve tüm rollere
   açıktır. Ekranın üstünde **ay seçici** vardır: önceki ay / sonraki ay düğmeleri ve ay adı
   ("Aralık 2026"); varsayılan bu ay (kurumun saat dilimine göre). Seçilebilen aylar geçen yılın
   Ocak ayından gelecek yılın Aralık ayına kadardır; dışındaki bir ay istenirse sunucu reddeder.
2. **Ay listesi**, seçili ayın giderlerini tarih sırasıyla (aynı günde eklenme sırasıyla)
   gösterir. Sütunlar: **Tarih** (`03.12.2026`), **Kategori**, **Açıklama** (yoksa "—"),
   **Tutar** (kuruşsuz tam tutar, `₺85.000`; BR-15). Tekrarlı bir kuraldan gelen gider
   "Tekrarlı" rozeti taşır. Listenin altında **ay toplamı** vardır.
3. **Kategoriye göre** özet: seçili ayın onaylanmış giderleri kategori başına toplanır: kategori,
   tutar, ay toplamındaki pay (`%35`, aşağı yuvarlanır); tutara göre büyükten küçüğe. Gideri
   olmayan kategori özette yer almaz. Toplamlar kuruşlu tutarlar üzerinden hesaplanır, gösterimde
   kuruşsuza yuvarlanır (`AwayFromZero`); hesaplanır, saklanmaz (değişmez 4).
4. **Gider ekleme, düzenleme, silme** (Sahip ve Finans): "Gider ekle" ve bir gider satırı yan
   panelde formu açar. Alanlar: **Tarih** (zorunlu; giderin ayı tarihten gelir, seçili ay dışında
   da olabilir — kaydedince liste giderin ayını açar), **Kategori** (zorunlu, kurumun
   kategorilerinden), **Tutar** (zorunlu; pozitif, en çok 2 ondalık, en çok
   ₺999.999.999.999,99; tr-TR yazılır, bin ayracı isteğe bağlı: `12.500,50` ya da `12500,5`),
   **Açıklama** (isteğe bağlı, en çok 200 karakter). Tarih ay seçicinin aralığındadır (geçen yılın
   başı – gelecek yılın sonu); gelecek tarihli gider girilebilir ve o ayın toplamına girer. Hatalı
   alan yanındaki mesajla reddedilir: "Tarih seçin.", "Tarih geçen yılın başından gelecek yılın
   sonuna kadar olabilir.", "Kategori seçin.", "Tutar 0'dan büyük, en çok iki ondalıklı bir tutar olmalı.",
   "Tutar en fazla ₺999.999.999.999,99 olabilir.", "Açıklama en fazla 200 karakter olabilir."
   Panelde **Sil** onay ister ("Bu gider silinsin mi? Silinen gider geri getirilemez.").
5. **Kategoriler** (BR: kurum tanımlı): her kurum dört varsayılan kategoriyle başlar — "Personel",
   "Taşeron / dış hizmet", "Ofis ve operasyon", "Pazarlama". Sahip ve Finans "Kategoriler"
   panelinden kategori ekler ve adını değiştirir; hiç gideri ve tekrarlı kuralı olmayan kategori
   silinir, olanı silinemez ("Bu kategoride gider var; silinemez."). Kategori adı 1–60 karakterdir,
   baştaki ve sondaki boşluk atılır, kurum içinde benzersizdir (büyük/küçük harf ve tr-TR
   harfleri duyarsız): "Bu adla bir kategori zaten var." Giderler ve kurallar kategoriye bağlıdır:
   yeniden adlandırılan kategori geçmiş giderlerde de yeni adıyla görünür. Varsayılan kategoriler
   bu değişiklikle var olan kurumlara da eklenir.
6. **Tekrarlı gider** (BR-13): yeni gider eklenirken "Her ay tekrarla" seçilebilir; isteğe bağlı
   **Bitiş ayı** (giderin ayından önce olamaz: "Bitiş ayı başlangıçtan önce olamaz."; en geç
   gelecek yılın Aralık ayı). Kaydedilen gider kuralın ilk ayının, kuraldan gelen gideridir. Kural sonraki her ay için aynı kategori, tutar ve
   açıklamayla, ayın aynı gününde (ay daha kısaysa ayın son gününde) bir **öneri** üretir; bitiş
   ayından sonra öneri üretmez.
7. **Önerilen tekrarlı giderler:** seçili ay bu ay ya da daha önceki bir ay ise, o ay için henüz
   gideri olmayan ve atlanmamış her aktif kuralın önerisi listenin üstünde "Önerilen tekrarlı
   giderler" bölümünde görünür: tarih, kategori, açıklama, tutar, **Onayla** ve **Bu ay atla**
   (yalnız Sahip ve Finans). Öneriler onaylanana kadar listeye ve toplamlara girmez. **Onayla**
   tek tıkla o ayın giderini önerideki değerlerle ekler ("Tekrarlı" rozetiyle); sonradan normal
   gider gibi düzenlenebilir. **Bu ay atla** o ayın önerisini kaldırır; atlanan ay yeniden
   önerilmez (o aya elle gider eklenebilir). Gelecek aylarda öneri gösterilmez.
8. **Tekrarı yönetme:** tekrarlı bir giderin panelinde kural özeti ("Her ay · Ocak 2026'dan ·
   bitiş yok") ile **Tekrarı düzenle** (tutar, kategori, açıklama, bitiş ayı) ve **Tekrarı bitir**
   (bitiş ayı = seçili ay) vardır. Kural değişikliği yalnız henüz onaylanmamış önerilere
   uygulanır; onaylanmış giderler değişmez. Kuraldan gelen bir gider (ilk ayınki dahil) silinirse
   o ayın önerisi yeniden görünür (silmek atlamak değildir). Kural silinmez; yalnız bitirilir.
9. **Geçmiş ay düzeltmesi** (BR-12): tarihi bu aydan önce olan bir gideri eklemek, değiştirmek
   (eski ya da yeni tarihi bu aydan önceyse), silmek ya da geçmiş bir ayın önerisini onaylamak
   geçmiş ay düzeltmesidir: panel kaydetmeden önce uyarır ("Geçmiş bir ayın giderini
   değiştiriyorsunuz. Değişiklik geçmiş ay düzeltmesi olarak kaydedilir."). "Bu ay" kurumun saat
   dilimine göredir.
10. **Olay kaydı:** her gider ekleme (öneri onayı dahil), değiştirme ve silme ile her tekrar
    kuralı ekleme, değiştirme ve bitirme olay kaydına yazılır: tür, giderin ve kuralın kimliği,
    kategori, eski ve yeni tutar, eski ve yeni tarih, geçmiş ay işareti, kim, ne zaman.
    **Açıklama olay kaydına yazılmaz** (kişisel veri içerebilir; KVKK) ve loglara yazılmaz.
11. **Hep-ya-hiç ve eşzamanlılık:** gider (ya da kural) ve olayı tek işlemde yazılır; biri
    yazılamazsa hiçbiri yazılmaz. Aynı gidere eşzamanlı iki değişiklikten yalnız biri uygulanır;
    diğerine "Bu gider siz düzenlerken değişti. Değişiklik kaydedilmedi." ve "Gideri yeniden aç"
    gösterilir. Aynı önerinin eşzamanlı iki onayından yalnız biri gider ekler; diğerine "Bu öneri
    zaten onaylandı." gösterilir.
12. **Yetki ve izolasyon:** Satış ve Görüntüleyici ekranı, listeyi, özeti ve önerileri görür;
    "Gider ekle", form alanları, "Onayla", "Bu ay atla" ve kategori düğmeleri gösterilmez
    ("Giderleri yalnız şirket sahibi ve finans değiştirebilir."); sunucu bu rollerin değişiklik
    isteğini reddeder. Kullanıcı yalnız kendi kurumunun giderlerini, kategorilerini ve kurallarını
    görür ve değiştirir. Oturumsuz istek reddedilir.

## User experience
- Flow: yan menü "Giderler" → ay seçici (varsayılan bu ay) → önerilen tekrarlı giderler (varsa)
  → ay listesi ve kategori özeti → "Gider ekle" ya da satır seç (Tab + Enter) → yan panel →
  alanları doldur → "Kaydet" → panelde "Gider kaydedildi.", liste ve toplamlar yenilenir.
- States:
  - Ekran: yükleniyor (iskelet) · hata ("Giderler yüklenemedi.", "Yeniden dene") · seçili ayda
    gider ve öneri yok ("Aralık 2026 için gider yok. Gider ekleyerek başlayın.") · dolu
    (önerilerle) · salt okunur rol.
  - Panel: yeni gider · tekrarlı yeni gider (bitiş ayı) · mevcut gider · tekrarlı gider (kural
    özeti) · tekrarı düzenle · geçmiş ay uyarısı · doğrulama hatası · kaydediliyor ("Kaydediliyor…",
    alanlar ve düğmeler kapalı) · hata ("Gider kaydedilemedi. Bağlantınızı kontrol edip tekrar
    deneyin."; girilen değerler korunur) · çakışma (Req 11) · başarı ("Gider kaydedildi.") · silme
    onayı.
  - Kategoriler paneli: liste · ekleme · yeniden adlandırma · ad hatası · silinemez kategori.
- Design reference: Mockup: yayımlanmadı (insan kararı) · kaynak:
  docs/design/mockups/0019/index.html @c5b29a1 (onaylı sürüm; ship galerisi yerel, VERIFY round 1 ve 2).
- Accessibility: tablolar başlıklı (`caption`, `th scope`); satırlar klavyeyle seçilir; panel
  açılınca odak panel başlığına, Sahip ve Finans için ilk alana gider; Esc paneli kapatır, odak
  seçili satıra ya da "Gider ekle"ye döner; ay seçici düğmeleri etiketli ("Önceki ay", "Sonraki
  ay"); hata `aria-invalid` + `aria-describedby`; "Gider kaydedildi." `aria-live="polite"`;
  "Tekrarlı" rozeti ve geçmiş ay uyarısı metin taşır; kontrast ≥ 4.5:1. Giriş ekranı masaüstüdür
  (v1).

## Constraints & out of scope
- Sensitive area: Para hesapları, Yetki ve roller, Kiracı izolasyonu, Kişisel veri (KVKK),
  Hesaplanan değerler (`docs/domain.md`, hassas alan 2, 4, 1, 6, 7).
- Para: `decimal`/`numeric(18,2)`, `float` yasak. Toplamlar ve paylar sunucudan gelir; önyüz
  toplama yapmaz (yasak 7).
- Gider salt ekleme kaydı değildir (değişmez 3 kapsamında değil): düzenlenir ve silinir; izi olay
  kaydındadır. Olay kaydı salt eklemedir ve serbest metin tutmaz.
- Gider gerçekleşme değildir: gerçekleşme yalnız tahsilattan oluşur (değişmez 1); bu spec gelir
  tarafına dokunmaz.
- Performans: 500 gideri ve 50 tekrarlı kuralı olan bir ay 2 sn'nin altında gelir.
- Bu spec `docs/domain.md`'yi günceller: Gider sözlük satırı (kategori, açıklama, tekrar kuralı,
  öneri), BR-13'e öneri/atlama/kural değişikliği kuralları, BR-12'ye gider için geçmiş ay tanımı,
  olay kaydı satırına gider olayları.
- Mockup Artifacts'a yayımlanmaz; onaylı sürüm repodaki kaynağın commit'idir, ship galerisi yerel
  dosyadır (`docs/process.md` adım 2'den sapma; 0007'den beri insan kararı).
- Öz-eleştiri kararları (hilalnurtinas, önceden onay, 2026-12-12): tarih aralığı ay seçiciyle
  aynı, gelecek tarihli gider serbest (G1, G2); kategori referansla bağlı, yeniden adlandırma
  geçmişe yansır (G5); varsayılan kategoriler var olan kurumlara da (G6); kuralın ilk ayı da
  kuraldan gelen giderdir (G10); bitiş ayı en geç gelecek yılın Aralık'ı (G12); tüm roller giderleri
  görür — alan dokümanı Görüntüleyici'nin tutarları gördüğünü söyler, "Personel" kategorisindeki
  açıklama kişisel veri içerebilir: açıklama olay kaydına ve loglara girmez (G14).
- Split: Giderler ekranı (bu spec) ve karnedeki gider tarafı (spec 0020) ayrıldı — tek yetenek
  "gider tutmak"; karne tarafı bu ekranın verisini okur — hilalnurtinas, önceden onay, 2026-12-12.
- Kapsam dışı: karne gider tarafı (spec 0020); Excel içe aktarım; belge/fatura; KDV; ay kilidi;
  onay akışı; bütçe; haftalık tekrar ya da aylık dışı aralık; kategori birleştirme; mobil giriş
  düzeni.

## Acceptance criteria
- [x] AC-1 — Gider ekleme: Finans Aralık 2026'ya ₺85.000,50 "Personel" gideri ekler; liste,
  ay toplamı ve kategori özeti hemen güncellenir; listede `₺85.001`, panelde `₺85.000,50`.
- [x] AC-2 — Değer sınırları: ₺0,01 ve ₺999.999.999.999,99 kabul (`12.500,50` ve `12500,5` aynı);
  0, negatif, üç ondalıklı, sayı olmayan, boş ve üst sınır + 0,01; tarihsiz, kategorisiz ve 201
  karakterlik açıklama alan yanındaki mesajla reddedilir; reddedilen istekte gider ve olay kaydı
  değişmez.
- [x] AC-3 — Düzenleme ve silme: tarih, kategori, tutar ve açıklama değişir; tarih başka aya
  taşınınca gider o ayın listesine geçer; silme onay ister ve onayla gider kalkar; toplamlar her
  işlemde güncellenir.
- [x] AC-4 — Kategori özeti ve toplamlar: kategori başına toplam ve pay doğru, büyükten küçüğe;
  pay aşağı yuvarlanır; kuruşlu tutarların toplamı yuvarlanarak gösterilir; gideri olmayan
  kategori özette yok; toplamlar saklanmaz.
- [x] AC-5 — Kategoriler: yeni kurumda dört varsayılan kategori var; kategori eklenir ve yeniden
  adlandırılır; aynı ad (büyük/küçük harf ve "I/ı/İ/i" farkıyla da) reddedilir; gideri ya da kuralı
  olan kategori silinemez, olmayan silinir.
- [x] AC-6 — Tekrarlı gider ve öneri: 31 Ocak 2026'da eklenen "Her ay tekrarla" kira gideri Şubat
  için 28 Şubat, Mart için 31 Mart önerisi üretir; bitiş ayından sonra öneri yok; gelecek ayda öneri
  gösterilmez; öneri onaylanana kadar toplama girmez.
- [x] AC-7 — Onay ve atlama: "Onayla" önerideki değerlerle "Tekrarlı" rozetli gider ekler; "Bu ay
  atla" öneriyi kaldırır ve o ay yeniden önerilmez; kuraldan gelen gider silinince o ayın önerisi
  yeniden görünür; aynı önerinin eşzamanlı iki onayından yalnız biri gider ekler.
- [x] AC-8 — Tekrarı yönetme: kural tutarı değişince yalnız onaylanmamış öneriler yeni tutarı
  gösterir, onaylanmış giderler değişmez; "Tekrarı bitir" sonraki aylarda öneriyi durdurur.
- [x] AC-9 — Geçmiş ay ve olay kaydı: Kasım tarihli gideri Aralık'ta eklemek, değiştirmek, silmek
  ve Kasım önerisini onaylamak uyarı verir ve olay kaydına geçmiş ay işaretiyle yazılır; Aralık
  gideri işaretlenmez; tarih Aralık'tan Kasım'a taşınırsa işaretlenir; ay sınırı İstanbul saatine
  göredir; olay kaydında açıklama yoktur.
- [x] AC-10 — Hep-ya-hiç ve eşzamanlılık: olay yazılamazsa gider değişmez; aynı gidere eşzamanlı
  iki değişiklikten yalnız biri uygulanır, diğeri çakışma mesajını alır; tek olay yazılır.
- [x] AC-11 — Ekran ve panel mockup'la aynı anlamda: ekranın beş durumu, panelin on iki durumu,
  kategoriler panelinin beş durumu; ay seçici sınırları (geçen yıl Ocak – gelecek yıl Aralık);
  satırlar klavyeyle seçilir, odak ve Esc kuralları çalışır.
- [x] AC-12 — Yetki ve izolasyon: Satış ve Görüntüleyici ekranı, listeyi, özeti ve önerileri görür,
  değiştiren düğmeleri görmez, değişiklik istekleri reddedilir; başka kurumun giderleri,
  kategorileri ve kuralları görünmez ve değiştirilemez; oturumsuz istek reddedilir; "Giderler"
  menüsü tüm rollerde etkindir.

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
| Review findings: real / noise / deferred | 26 / 5 / 1 (review 1: 16/3/1 — L-5c → B-24; review 2: 4/1/0; VERIFY 1: 6/1/0; review 3, 4 ve VERIFY 2 temiz) |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 |
