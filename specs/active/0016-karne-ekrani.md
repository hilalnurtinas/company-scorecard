# Spec 0016 — Karne ekranı

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0016-plan.md`
- Self-critique: done

## Intent
Şirket sahibi uygulamayı açtığında "hedefin neresindeyiz" sorusunu tek ekranda, Excel'siz
cevaplamak istiyor (BR-17, v1 başarı ölçütü). Karne açılış ekranıdır: dört kahraman sayı — bu ayın
hedef→gerçekleşmesi (ilerleme çubuklu), açık teklif hattı, bu ay gelir−gider ve geciken tahsilat —,
altında son 6 ayın hedef/gerçekleşme grafiği ve ileri 3 ayın projeksiyonu. Her değer zincirden
hesaplanır; hiçbiri elle girilmez ve saklanmaz (değişmez 1, 4). Karne telefonda da okunur.

Başarı ölçütleri:
- GM karneyi açtığında bu ayın hedefe göre durumunu, açık hattı ve geciken tahsilatı ilk ekranda
  görür; telefonda yatay kaydırmadan okur.
- Geçmiş bir ay sonradan düzeltildiyse grafikte görünür (BR-12).
- Karne < 2 sn'de açılır.

Bilinçli olarak yapılmayanlar: gider girişi ve gider tarafı (Giderler spec'i; kart o gelene kadar
gideri "—" gösterir), gider projeksiyonu (BR-13), haftalık e-posta özeti, senaryo simülasyonu,
karnede herhangi bir değişiklik.

## Requirements
1. **Açılış ekranı.** Oturum açan kullanıcı karneye (`/`) gelir; yan menüde "Karne" seçilidir.
   Karne dört rolün hepsine açıktır ve salt okunurdur: hiçbir rolde bir değeri değiştiren bir alan
   ya da düğme yoktur. Başlık altında "<Ay YYYY> · Tüm tutarlar KDV hariç" yazar ("Aralık 2026").
   "Bu ay" ve ay sınırları kurumun saat dilimine göredir.
2. **Hedef → gerçekleşme kartı** (kahraman, ilerleme çubuklu) **bu ay** içindir:
   - Değer, bu ayın gerçekleşmesidir: tahsilat tarihi bu ayda olan geçerli (geri alınmamış; spec
     0013) tahsilatların toplamı (BR-9, nakit esası).
   - Bu ayın hedefi varsa: altında "/ <hedef> hedef", ilerleme çubuğu ve "%<oran> · kalan <tutar>".
     Oran = gerçekleşme ÷ hedef × 100, **aşağı** yuvarlanmış tam sayıdır (%99,6 → %99; %100 yalnız
     hedef tutunca). Kalan = hedef − gerçekleşme. Gerçekleşme hedefi geçtiyse "%<oran> · hedef
     <fark> aşıldı" yazar; çubuk %100'de durur.
   - Bu ayın hedefi yoksa: "Bu ay için hedef yok" ve "Hedeflere git" bağlantısı (Hedefler ekranı,
     bu yıl); çubuk ve oran gösterilmez.
   - Hedef ay hedefidir (spec 0015); elle çeyrek hedefi bu kartı etkilemez.
3. **Açık teklif hattı kartı:** GÖNDERİLDİ ve REVİZYONDA tekliflerin geçerli sürüm tutarlarının
   toplamı ve altında "<N> teklif · ort. <X> gün" — Teklif Hattı özetiyle (spec 0007 Req 9) aynı
   sayılar. Açık teklif yoksa "₺0" ve "Açık teklif yok".
4. **Bu ay gelir − gider kartı:** gider verisi bu sürümde yoktur; değer "—" gösterir, altında
   "Gelir <bu ayın gerçekleşmesi>" ve "Gider, Giderler ekranı açılınca hesaplanır." yazar. Gider 0
   sayılmaz (yanlış bir kâr rakamı gösterilmez). Gelir, Req 2'deki gerçekleşmenin aynısıdır.
5. **Geciken tahsilat kartı:** GECİKTİ satırların (BEKLİYOR ve dönemi geçmiş; BR-7) toplamı ve
   "<N> satır gecikti"; tutar tehlike rengindedir ve "Gelir planında gör" bağlantısı İş ve Gelir
   Planı ekranını açar. Geciken satır yoksa "₺0", "Geciken tahsilat yok", bağlantı ve tehlike rengi
   yok. Sayılar İş ve Gelir Planı özetiyle (spec 0012 Req 4) aynıdır.
6. **Kahraman kartlarda tutar biçimi:** tr-TR kısaltma, sembol önde (`₺135 B`, `₺4,5 Mn`, `₺612 B`;
   `docs/process.md` kontrol listesi madde 5); kısaltılmayan küçük tutarlar olduğu gibi (`₺0`,
   `₺850`). Yüzde "%30" biçimindedir.
7. **Son 6 ay grafiği:** bu ay dahil son 6 takvim ayı (Aralık 2026'da Temmuz–Aralık 2026), soldan
   sağa eskiden yeniye; her ay için hedef çubuğu ve gerçekleşme çubuğu (renkler tasarım sistemi:
   hedef `target`, gerçekleşme `brand`), altta açıklama. Hedefi olmayan ayda hedef çubuğu yoktur;
   gerçekleşme 0 olan ay boş çubukla görünür. Bu ay vurgulanır. Grafik, aynı değerleri tam
   tutarla (kuruşsuz, `₺450.000`) veren bir metin tablosuyla erişilebilirdir.
8. **"Geçmiş ay değişti" işareti** (BR-12): grafikteki bir ay için geçmiş ay düzeltmesi olarak
   işaretlenmiş en az bir olay varsa ayın altında "Geçmiş ay değişti" etiketi ve grafiğin altında
   "<Ay>: geçmiş ay düzeltmesi yapıldı (tahsilat ya da hedef). Ayrıntı olay kaydında." notu çıkar.
   Sayılan olaylar: geçmiş aya tarihlenen tahsilat, tahsilatı geri alma ve ay hedefi değişikliği;
   ay, tahsilatta tahsilat tarihinin ayı, hedefte hedefin dönemidir (spec 0012, 0013, 0015).
   Elle çeyrek hedefi değişikliği ay işaretini koymaz.
9. **İleri 3 ay projeksiyonu** (BR-14): bu aydan sonraki 3 ay (Aralık 2026'da Ocak–Mart 2027),
   tablo: **Dönem**, **Hedef** (ay hedefi; yoksa "—"), **Planlı gelir** (dönemi o ay olan BEKLİYOR
   gelir planı satırlarının toplamı; yoksa ₺0), **Fark** (planlı gelir − hedef: "₺80.000 eksik",
   "₺20.000 fazla", eşitse "Hedefe eşit"; hedef yoksa "—"). Tutarlar tam, kuruşsuz. Tablonun altında:
   "Planlı gelir: dönemi o ay olan, henüz tahsil edilmemiş gelir planı satırları. Gider
   projeksiyonu Giderler ekranıyla gelir."
10. **Toplamlar ve yuvarlama** (BR-15, hassas alan 2, 7): toplamlar kuruşlu tutarlar üzerinden
    hesaplanır, gösterimde `AwayFromZero` ile kuruşsuza yuvarlanır; kalan, fark ve oran kuruşlu
    toplamlardan hesaplanır. Hiçbir karne değeri saklanmaz ya da ayrı tabloda tutulmaz (değişmez 4);
    önyüz hesap yapmaz (yasak 7) — değerler, oran ve farklar sunucudan gelir.
11. **Boş karne:** kurumun hiç teklifi, işi ve hedefi yoksa kartlar sıfır/boş değerleriyle durur ve
    altında "Karne henüz boş — Teklifler, işler, tahsilatlar ve hedefler girildikçe karne
    kendiliğinden dolar." gösterilir; grafik ve projeksiyon boş değerlerle çizilir.
12. **Yükleniyor ve hata:** veri gelirken kartlar, grafik ve projeksiyon iskelet gösterir. Karne
    yüklenemezse "Karne yüklenemedi", "Sunucuya ulaşılamadı. Verileriniz güvende." ve "Yeniden
    dene" (teknik ayrıntı yok); "Yeniden dene" yeniden yükler. Karne kısmi gösterilmez: ya tümü ya
    hata.
13. **Mobil** (390×844): yan menü üst şerittir, dört kahraman kart 2×2, grafik ve projeksiyon alt
    alta; sayfa yatay kaydırma gerektirmez.
14. **Yetki ve izolasyon:** kullanıcı yalnız kendi kurumunun tekliflerini, satırlarını, tahsilatlarını,
    hedeflerini ve olaylarını karnede görür; oturumsuz istek reddedilir ve giriş ekranına gider.

## User experience
- Flow: giriş → karne (`/`) açılır → dört kart, grafik, projeksiyon okunur → isteğe bağlı "Hedeflere
  git" (Hedefler) ya da "Gelir planında gör" (İş ve Gelir Planı). Yan menüden her an "Karne"ye dönülür.
- States: dolu · bu ay hedef yok · hedef aşıldı · geciken tahsilat yok · boş (yeni kurum) ·
  yükleniyor (iskelet) · hata ("Karne yüklenemedi", "Yeniden dene") · mobil 390×844. Yetki yok
  durumu yoktur (dört rol de görür; fark yalnız üst çubuktaki kullanıcı adıdır).
- Design reference: Mockup: yayımlanmadı (insan kararı) · kaynak:
  docs/design/mockups/0016/index.html @441e93c. Sekmeler:
  `#karne-dolu`, `#karne-mobil` (390×844 önizleme), `#karne-hedef-yok`, `#karne-hedef-asildi`
  (geciken tahsilat yok dahil), `#karne-bos`, `#karne-yukleniyor`, `#karne-hata`. Mockup tarihi
  11.12.2026; veriler uydurmadır.
- Accessibility: her kart adlı bir bölgedir (`role="region"`, kart başlığı ad); ilerleme çubuğu
  `progressbar` ve değer taşır; grafik `figure` + başlık ve aynı değerleri veren metin tablosu
  (ekran okuyucu); "Geçmiş ay değişti" metin taşır (renk tek başına anlam taşımaz); projeksiyon
  tablosu `caption` ve `th scope` ile; bağlantılar klavyeyle erişilir; yüklenirken `aria-busy`, hata
  `role="alert"`; kontrast ≥ 4.5:1 (koyu kahraman kart dahil).

## Constraints & out of scope
- Sensitive area: Hesaplanan değerler, Para hesapları, Kiracı izolasyonu, Yetki ve roller
  (`docs/domain.md`, hassas alan 7, 2, 1, 4).
- Para: `decimal`/`numeric(18,2)`, `float` yasak; yuvarlama `AwayFromZero` (oran: aşağı, Req 2).
- Karne bir varlık değildir; tablo, önbellek, saklanan toplam yok (değişmez 4; önbellek ADR ister).
- Gerçekleşme yalnız tahsilattan okunur; bu spec gerçekleşmeyi yazan bir yol açmaz (değişmez 1;
  `NoEndpointWritesActual` taramasından geçer). Karne hiçbir şey yazmaz.
- Tanım birliği: açık hat (spec 0007), bu ayın gerçekleşmesi ve geciken tahsilat (spec 0012), ay
  hedefi ve gerçekleşme (spec 0015) ilgili ekranlardaki sayılarla aynıdır; ayrı bir hesap tanımı
  açılmaz.
- Performans: kurum başına 2.000 teklif, 5.000 tahsil edilmiş ve 2.000 bekleyen satır, 24 ay hedef
  ve 10.000 olayla karne verisi 2 sn'nin altında gelir.
- Bu spec `docs/domain.md` BR-17'yi netleştirir: kahraman kart bu ay içindir; gelir nakit esasıdır;
  gider tarafı Giderler spec'ine kadar "—"; projeksiyon v1'de hedef ve planlı gelirdir; "geçmiş ay
  değişti" işaretinin kaynakları (Req 8).
- Mockup Artifacts'a yayımlanmaz; onaylı sürüm repodaki kaynağın commit'idir, ship galerisi yerel
  dosyadır (`docs/process.md` adım 2'den sapma; 0007'den beri insan kararı).
- Size: 14 gereksinim, 11 kabul kriteri; tek kullanıcı yeteneği (karneyi okumak). Netleştirmede tek
  spec olarak tutuldu (hilalnurtinas, 2026-12-11): kartlar, grafik ve projeksiyon aynı ekranı
  oluşturur, aynı ölçütlerle (mobil, < 2 sn) doğrulanır. Bölme önerisi: 0016a kartlar / 0016b
  grafik + projeksiyon.
- Kapsam dışı: gider girişi ve gider tarafı, gider projeksiyonu (BR-13); haftalık e-posta özeti;
  karneden değişiklik; dönem seçici (karne hep bu ayı gösterir); otomatik yenileme (karne açılışta
  ve "Yeniden dene"de yüklenir); "Gelir planında gör"de hazır GECİKTİ süzgeci; çeyrek/yıl kartı;
  gelir dışı metrikler (B-1); senaryo simülasyonu.

## Acceptance criteria
- [ ] AC-1 — Hedef kartı: Aralık hedefi ₺450.000, Aralık'ta tahsil edilen ₺135.000 iken kart `₺135 B`,
  "/ ₺450 B hedef", %30 çubuk ve "%30 · kalan ₺315 B" gösterir; Kasım'a ait satırın Aralık'ta tahsili
  Aralık'a, geri alınmış tahsilat hiçbir aya sayılmaz; ₺448.200 → %99 (aşağı), ₺450.000 → %100,
  ₺504.000 → "%112 · hedef ₺54 B aşıldı" ve çubuk %100.
- [ ] AC-2 — Hedef yok: Aralık hedefi yokken kart gerçekleşmeyi, "Bu ay için hedef yok" ve "Hedeflere
  git" bağlantısını gösterir, çubuk ve oran yoktur; elle 4. çeyrek hedefi kartı değiştirmez.
- [ ] AC-3 — Açık hat ve geciken tahsilat: kartlar Teklif Hattı ve İş ve Gelir Planı özetleriyle aynı
  toplam, adet ve ortalama yaşı gösterir; TASLAK, KAZANILDI, KAYBEDİLDİ, VAZGEÇİLDİ hatta girmez;
  dönemi bu ay olan BEKLİYOR satır gecikmiş sayılmaz; sıfır durumunda "Açık teklif yok" / "Geciken
  tahsilat yok", bağlantı ve tehlike rengi yok.
- [ ] AC-4 — Gelir − gider: kart değer olarak "—", "Gelir <bu ayın gerçekleşmesi>" ve gider notunu
  gösterir; hiçbir durumda gelir − 0 bir sonuç olarak gösterilmez.
- [ ] AC-5 — Grafik: Aralık 2026'da Temmuz–Aralık 2026 ayları eskiden yeniye, hedef ve gerçekleşme
  değerleriyle (Hedefler ekranıyla aynı) çizilir; hedefsiz ay hedef çubuğu taşımaz; metin tablosu aynı
  değerleri tam tutarla verir; 1 Ocak 2027 00:30 İstanbul'da pencere Ağustos 2026–Ocak 2027'dir.
- [ ] AC-6 — Geçmiş ay işareti: Aralık'ta Kasım tarihli bir tahsilat, bir tahsilatı geri alma ya da
  Kasım ay hedefi değişikliği Kasım'a etiketi ve notu koyar; Aralık'ın kendi tahsilatı ve elle 4.
  çeyrek hedefi değişikliği koymaz; işaretsiz aylarda etiket yoktur.
- [ ] AC-7 — Projeksiyon: Aralık 2026'da Ocak–Mart 2027; planlı gelir yalnız o dönemin BEKLİYOR
  satırlarıdır (tahsil edilmiş ve gecikmiş satırlar girmez); fark "eksik", "fazla", "Hedefe eşit" ve
  hedefsiz ayda "—" doğru yazılır; kuruşlu satır toplamı kuruşsuz `AwayFromZero` gösterilir.
- [ ] AC-8 — Boş, yükleniyor, hata: yeni kurumda boş durum metni ve sıfır kartlar; yüklenirken
  iskelet ve `aria-busy`; sunucu hatası ve ağ hatasında teknik ayrıntısız hata durumu, "Yeniden dene"
  yükler ve dolu karneye geçer; karne kısmi gösterilmez.
- [ ] AC-9 — Ekran mockup'la aynı anlamda (masaüstü 1440×900, yedi sekme; `docs/process.md`
  yapısal kontrol listesi); kahraman kartlarda kısaltma (`₺4,5 Mn`), tabloda tam tutar.
- [ ] AC-10 — Mobil 390×844: üst şerit menü, kartlar 2×2, grafik ve projeksiyon alt alta, dört
  kahraman sayı ve sayfa yatay kaydırmasız okunur.
- [ ] AC-11 — Yetki, izolasyon, salt okunurluk ve hız: dört rol karneyi aynı değerlerle görür ve
  hiçbirinde değiştiren bir öğe yoktur; başka kurumun teklif, satır, tahsilat, hedef ve olayları hiçbir
  karne değerine girmez; oturumsuz istek reddedilir; karne hiçbir kayıt yazmaz; Constraints'teki
  hacimde yanıt < 2 sn.

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 0 (taslak @441e93c onaylandı; R-08 yok) |
| Fix rounds | 1 (review round 1 M-1) |
| Review findings: real / noise / deferred | 1 / 3 / 1 (review: M-1 real, I-1 noise; VERIFY: F-2, F-3 noise, F-1 → B-21) |
| Regressions introduced | 0 |
| Bugs escaped to production | — (henüz canlıda değil) |
