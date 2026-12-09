# Spec 0012 — Tahsilat kaydı

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0012-plan.md`
- Self-critique: done

## Intent
Finans sorumlusu ve şirket sahibi, gelir planındaki bir satırın parası geldiğinde onu **tahsil
edildi** olarak işlemek istiyor (tutar, tahsilat tarihi, isteğe bağlı not). Eksik ödemede satır
ikiye bölünür: tahsil edilen kısım TAHSİL EDİLDİ olur, kalan kısım aynı dönemde yeni bir BEKLİYOR
satıra geçer; işin satır toplamı değişmez (BR-8, BR-6). Dönemi geçmiş ama tahsil edilmemiş satır
**GECİKTİ** görünür; bu durum hesaplanır, saklanmaz (BR-7). Böylece bir ayın **gerçekleşmesi** —
o ay tahsil edilen tutar — ilk kez zincirden kendiliğinden çıkar (BR-9); karne ve hedefler
sonraki spec'lerde aynı hesaba dayanır.

Başarı ölçütleri:
- Finans "neyi tahsil etmem gerek" sorusunu tek listede, gecikenler öne çıkmış hâlde görür.
- Tahsilat, bölme ve olay kaydı hep-ya-hiç yazılır; işin satır toplamı her an sözleşme tutarıdır.
- Gerçekleşme elle girilemez; yalnız tahsilattan oluşur.

Bilinçli olarak yapılmayanlar: tahsilatı geri alma (hemen sonraki spec), karne kartları ve hedef
karşılaştırması, yeni dağıtım şablonları, teklifsiz iş, fatura.

## Requirements
1. **İş ve Gelir Planı ekranı** açılır: yan menüdeki "İş ve Gelir Planı" artık "yakında" değildir
   ve tüm rollere açıktır. Ekran kurumun tüm işlerinin gelir planı satırlarını tek tabloda
   listeler: iş no ve müşteri, dönem, tutar, durum, tahsilat tarihi. Tutar kuruşsuz tam tutardır
   (`₺416.667`, BR-15); dönem "Kasım 2026" biçimindedir.
2. **Satır durumu** (BR-7) üç görünümden biridir:
   - **BEKLİYOR** — tahsil edilmemiş, dönemi bu ay ya da ileride.
   - **GECİKTİ · N g** — tahsil edilmemiş ve dönemi kurumun saat dilimine göre geçmiş (dönem < bu
     ay). N, dönemin son gününden bugüne geçen gün sayısıdır: 2026-11 dönemli satır 1 Aralık'ta
     "GECİKTİ · 1 g", 9 Aralık'ta "GECİKTİ · 9 g". GECİKTİ saklanmaz; her gösterimde yeniden
     hesaplanır ve gün dönünce kendiliğinden değişir.
   - **TAHSİL EDİLDİ** — tahsilatı kaydedilmiş.
   Rozet renkleri `Badge/README.md` eşleme tablosundandır.
3. **Süzgeç ve sıra:** durum süzgeci dört seçenektir: **Açık** (BEKLİYOR ve GECİKTİ; varsayılan) ·
   **GECİKTİ** · **TAHSİL EDİLDİ** · **Tümü**. Arama iş no ve müşteri unvanında, Türkçe karaktere
   duyarsız çalışır. Sıra: dönem artan, eşitlikte iş no artan, aynı işte satırın oluşma sırası.
   Liste 50'lik sayfalanır. Başlık altındaki sayı kurumun tüm satırlarıdır; sayfalamadaki sayı
   süzgeç ve aramayla eşleşen satırlardır.
4. **Özet kartlar** (ekranın üstünde, süzgeç ve aramadan bağımsız, tüm kurum):
   - **Bu ay tahsil edilen** — bu ayın gerçekleşmesi (Req 10).
   - **Geciken tahsilat** — GECİKTİ satırların toplam tutarı ve satır sayısı.
   - **Bekleyen** — dönemi bu ay ya da ileride olan BEKLİYOR satırların toplam tutarı ve sayısı.
5. **Satır paneli:** bir satır seçilince yan panel açılır: iş no, müşteri, kaynak teklif no,
   dönem, tutar (sembollü, kuruşlu: `₺416.666,83`), durum; TAHSİL EDİLDİ satırda tahsilat
   tarihi, tahsil edilen tutar, not, kaydeden ve kayıt zamanı. Panelin **Geçmiş** bölümü satırın
   olaylarını gösterir ("Tahsil edildi · ₺250.000,00", "Bölündü · kalan ₺166.666,83 yeni satıra").
   Kısmi tahsilattan doğan satırın Geçmiş'i aynı "Satır bölündü" olayını kendi açısından gösterir:
   "Bölünerek oluştu · ₺166.666,83 (Kasım 2026 satırından)".
6. **Tahsilat kaydı:** Sahip veya Finans, BEKLİYOR ya da GECİKTİ bir satırda "Tahsil edildi"
   düğmesiyle **Tahsilat kaydet** diyaloğunu açar ve girer:
   - **Tahsil edilen tutar** (zorunlu): varsayılan satır tutarının tamamı; kuruşlu, sembolsüz
     girilir (`1.250.000,50`, spec 0006 Req 3 biçimi). En az 0,01, en çok satır tutarı; en çok 2
     ondalık.
   - **Tahsilat tarihi** (zorunlu): varsayılan kurumun saat dilimine göre bugün; bugünden ileri
     ve işin kazanma tarihinden önce olamaz. Bugün ve kazanma tarihi kabul edilir. Satırın
     döneminden önceki bir tarih kabul edilir (erken ödeme).
   - **Not** (isteğe bağlı): en çok 500 karakter.
7. **Onay adımı:** kaydetmeden önce diyalog sonucu açıkça yazar: "Gerçekleşmeye ₺250.000,00
   yazılacak (Aralık 2026)."; kısmi tahsilatta ayrıca "Kalan ₺166.666,83, Kasım 2026 döneminde
   yeni bir BEKLİYOR satıra geçer."; tahsilat tarihi geçmiş bir aydaysa ayrıca "Tahsilat geçmiş
   bir aya (Kasım 2026) yazılıyor; o ayın gerçekleşmesi değişir." ve her durumda "Tahsilat
   kaydedildikten sonra geri alınamaz." Kullanıcı "Tahsilatı kaydet" ya da "Geri" (girdiler
   korunur) seçer.
8. **Tam tahsilat** (tutar = satır tutarı): satır TAHSİL EDİLDİ olur; tarih, tutar, not, kaydeden
   ve kayıt zamanı saklanır.
9. **Kısmi tahsilat** (tutar < satır tutarı; BR-8): satırın tutarı tahsil edilen tutara iner ve
   satır TAHSİL EDİLDİ olur; kalan tutar (satır tutarı − tahsil edilen) **aynı dönemde** yeni bir
   BEKLİYOR satır olarak yazılır. İşin satır toplamı değişmez (BR-6, değişmez 2). Kalan satır da
   sonradan tam ya da kısmi tahsil edilebilir; bölme tekrarlanabilir. Dönemi geçmişse kalan satır
   hemen GECİKTİ görünür. Bir işin tüm satırları tahsil edilse de iş AKTİF kalır (iş durum
   geçişleri BR-5 kapsam dışı).
10. **Gerçekleşme** (BR-9, nakit esası): bir ayın gerçekleşmesi, tahsilat tarihi o ayda olan
    tahsilatların tutarları toplamıdır — satırın dönemine değil, tahsilat tarihinin ayına yazılır.
    Elle gerçekleşme girişi yoktur; hiçbir ekran onu doğrudan yazamaz.
11. **Hep-ya-hiç:** satırın tahsil edilmesi, kısmi tahsilatta kalan satırın yazılması ve olay
    kayıtları tek işlemde yazılır; biri yazılamazsa hiçbiri yazılmaz. Diyalog iptal edilir ya da
    kapatılırsa hiçbir şey yazılmaz.
12. **Olay kaydı:** her tahsilatta "Tahsil edildi" olayı yazılır: işlemi yapan, işlem zamanı ve
    ek bilgi (iş no, dönem, tahsil edilen tutar, tahsilat tarihi, tam/kısmi). Kısmi tahsilatta
    ayrıca "Satır bölündü" olayı yazılır (kalan tutar, yeni satırın dönemi; BR-8). Tahsilat tarihi
    bu aydan önceki bir aydaysa "Tahsil edildi" olayı **geçmiş ay düzeltmesi** olarak işaretlenir
    (BR-12); karnedeki "geçmiş ay değişti" işareti karne spec'inindir.
13. **Eşzamanlılık:** iki kullanıcı aynı satırı aynı anda tahsil ederse yalnız biri uygulanır;
    diğerine satırın değiştiği söylenir ("Bu satır siz işlem yaparken değişti.", "Satırı yeniden
    aç") ve hiçbir şey yazılmaz (0007 deseni).
14. **Teklif paneli:** kazanılmış teklifin İş bölümündeki plan satırları (spec 0011 Req 13) aynı
    üç durumu gösterir (BEKLİYOR · GECİKTİ · N g · TAHSİL EDİLDİ) ve bölünmüş satırları ayrı
    satırlar olarak listeler; panelde tahsilat düğmesi yoktur.
15. **Yetki:** Satış ve Görüntüleyici ekranı, kartları ve paneli görür; "Tahsil edildi" düğmesi
    gösterilmez, sunucu bu rollerin tahsilat isteğini reddeder.
16. **Kiracı izolasyonu:** kullanıcı yalnız kendi kurumunun satırlarını görür ve tahsil eder;
    başka kurumun satır kimliği verilse de o satır yok sayılır (varlığı sızdırılmaz). Kartlar
    yalnız kendi kurumunu toplar. Oturumsuz ya da süresi dolmuş oturumla istek yapılamaz.

## User experience
- Flow:
  - Liste: yan menü "İş ve Gelir Planı" → özet kartlar, arama, durum süzgeci (varsayılan Açık),
    satır tablosu, sayfalama.
  - Tahsilat: satır seç → yan panel → "Tahsil edildi" → **Tahsilat kaydet** diyaloğu:
    1. **Tahsilat:** satır özeti (iş no, müşteri, dönem, satır tutarı), tahsil edilen tutar,
       tahsilat tarihi, not; kısmi tutarda alan altında "Kalan ₺X aynı dönemde yeni satıra geçer."
       → "Devam".
    2. **Onay:** Req 7'deki metinler → "Tahsilatı kaydet" ya da "Geri" (adım 1'e döner, girdiler
       korunur).
  - Sonuç: diyalog kapanır, "Tahsilat kaydedildi." durum mesajı; panel TAHSİL EDİLDİ ayrıntısını
    ve Geçmiş'i gösterir; liste ve özet kartlar yenilenir (kısmi tahsilatta kalan satır listede
    görünür).
- States:
  - Ekran: yükleniyor (iskelet) · hata ("Gelir planı yüklenemedi", "Yeniden dene") · boş, hiç iş
    yok ("Henüz gelir planı yok", "Kazanılan teklifler burada gelir planı satırlarıyla görünür.",
    "Teklif Hattı'na git") · süzgeçte sonuç yok ("Bu durumda satır yok", "Süzgeci temizle") ·
    dolu (Açık süzgeci, GECİKTİ satırlar kırmızı rozetli).
  - Satır paneli: BEKLİYOR (+ "Tahsil edildi") · GECİKTİ (+ "Tahsil edildi") · TAHSİL EDİLDİ
    (ayrıntı + Geçmiş, düğme yok) · bölünerek oluşmuş satır (Geçmiş'te "Bölünerek oluştu") ·
    salt okunur rol (düğme yok).
  - Diyalog adım 1: tam tutar · kısmi tutar (kalan bilgisi) · doğrulama hatası (alan yanında:
    "Tutar 0'dan büyük olmalı.", "Tahsil edilen tutar satır tutarını (₺416.666,83) aşamaz.",
    "Tutar en fazla iki ondalık basamak olabilir.", "Tahsilat tarihi bugünden ileri olamaz.",
    "Tahsilat tarihi işin kazanma tarihinden (05.11.2026) önce olamaz.", "Not en fazla 500
    karakter olabilir.").
  - Diyalog adım 2: tam tahsilat onayı · kısmi ve geçmiş ay onayı · kaydediliyor
    ("Kaydediliyor…", düğmeler kapalı) · hata ("Tahsilat kaydedilemedi. Bağlantınızı kontrol edip
    tekrar deneyin."; girdiler korunur) · çakışma (Req 13).
  - Teklif paneli İş bölümü: BEKLİYOR, GECİKTİ ve TAHSİL EDİLDİ rozetli, bölünmüş satırlı plan.
- Design reference: Mockup: yayımlanmadı (insan kararı) · kaynak: docs/design/mockups/0012/index.html @599898d
- Accessibility: tablo başlıklı (`caption`, `th scope`), satırlar klavyeyle seçilir (Tab +
  Enter); diyalog odak tuzaklı (`role="dialog"`, `aria-modal`, Esc kapatır, odak "Tahsil edildi"
  düğmesine döner); adım başlığı "Adım 1/2" metniyle okunur ve adım değişince odak başlığa gider;
  kalan tutar bilgisi ve "Tahsilat kaydedildi." `aria-live="polite"`; rozetler metin taşır
  (renk tek başına anlam taşımaz); kontrast ≥ 4.5:1. Giriş ekranı masaüstüdür (v1).

## Constraints & out of scope
- Sensitive area: Para hesapları, Salt ekleme kayıtları, Yetki ve roller, Kiracı izolasyonu,
  Hesaplanan değerler (`docs/domain.md`, hassas alan 1, 2, 3, 4, 7).
- Para: `decimal`/`numeric(18,2)`, `float` yasak, `AwayFromZero` (`docs/conventions.md`); bölmede
  yuvarlama yoktur — kalan = satır tutarı − tahsil edilen, kuruşuyla.
- GECİKTİ, gecikme gün sayısı, gerçekleşme ve özet kart toplamları hesaplanır; saklanmaz, ayrı
  tabloda tutulmaz (değişmez 4). "Bugün" ve "bu ay" kurumun saat dilimine göredir (v1: sabit
  Europe/Istanbul).
- Performans: 5.000 satırlı bir kurumda liste ve özet kartlar 2 sn'nin altında gelir (karne
  hedefiyle aynı ölçek, `docs/domain.md`).
- Bu spec `docs/domain.md`'yi günceller: BR-7'ye gecikme gün sayısının tanımı (dönemin son
  gününden bugüne); BR-8'e kısmi tutar sınırı (0,01 ≤ tutar < satır tutarı; eşitse tam tahsilat)
  ve tahsilat tarihinin aralığı (kazanma tarihi ≤ tarih ≤ bugün); BR-9'a "satırın dönemine değil
  tahsilat tarihinin ayına" netliği.
- Supersedes: spec 0011 Req 13'ün "plan satırları … BEKLİYOR rozeti" kısmı — satır artık üç
  durumu gösterir (Req 14); 0011'in geri kalanı aynen geçerli. Yan menüde "İş ve Gelir Planı"
  "yakında" listesinden çıkar.
- Mockup Artifacts'a yayımlanmaz; onaylı sürüm repodaki kaynağın commit'idir, ship galerisi yerel
  dosyadır (`docs/process.md` adım 2'den sapma; 0007'den beri insan kararı, bu spec'te S7).
- Size: 16 gereksinim; tek kullanıcı yeteneği (satırı tahsil etmek). Liste ekranı tahsilatın
  giriş noktasıdır, ayrılamaz; tahsilat, bölme ve olay kaydı aynı işlemde doğrulanmalıdır.
- Kapsam dışı: tahsilatı geri alma ve düzeltme (sonraki spec — S4); karne kartları ("Geciken
  tahsilat" kahraman kartı dahil), hedef karşılaştırması ve "geçmiş ay değişti" işareti; tüm
  satırları tahsil edilen işin kendiliğinden TAMAMLANDI olması; aylık
  tekrarlı ve elle şablon; teklifsiz iş; iş durum geçişleri (BR-5); gelir planının düzenlenmesi;
  fatura; toplu tahsilat; tahsilatın birden çok satıra dağıtılması; Excel dışa aktarım; mobil
  giriş düzeni.

## Acceptance criteria
- [ ] AC-1 — Tam tahsilat: Sahip ve Finans BEKLİYOR ve GECİKTİ satırı tam tutarla tahsil eder;
  satır TAHSİL EDİLDİ olur, tarih, tutar, not, kaydeden ve kayıt zamanı saklanır; işin satır
  toplamı değişmez.
- [ ] AC-2 — Kısmi tahsilat: ₺416.666,83'lük satırda ₺250.000,00 → satır ₺250.000,00 TAHSİL
  EDİLDİ ve aynı dönemde ₺166.666,83 BEKLİYOR yeni satır; kalan satır yeniden kısmi tahsil
  edilebilir; ₺0,02'lik satırda ₺0,01 kabul; yeni satırın Geçmiş'i "Bölünerek oluştu" gösterir;
  tüm satırları tahsil edilen iş AKTİF kalır; her durumda işin satır toplamı sözleşme tutarına
  eşittir (sınır ve rastgele tutarlarla).
- [ ] AC-3 — Tutar sınırları: 0,01 ve satır tutarı kabul; 0, negatif, satır tutarı + 0,01 ve 3
  ondalıklı tutar alan yanındaki mesajla reddedilir; reddedilen istekte satır, iş ve olay kaydı
  değişmez.
- [ ] AC-4 — Tarih sınırları: bugün, kazanma tarihi ve satırın döneminden önceki bir gün kabul;
  yarın ve kazanma tarihinden bir gün önce reddedilir; 501 karakterli not reddedilir, 500 kabul.
- [ ] AC-5 — GECİKTİ hesaplanır: bu ayın satırı BEKLİYOR; geçen ayın satırı ayın 1'inde
  "GECİKTİ · 1 g", 9'unda "GECİKTİ · 9 g"; ay sonu–ay başı geçişi kurumun saat dilimine göre
  (İstanbul'da 1 Aralık 00:30 = gecikmiş, UTC'de hâlâ 30 Kasım); GECİKTİ hiçbir yerde saklanmaz;
  kısmi tahsilattan kalan geçmiş dönem satırı hemen GECİKTİ görünür.
- [ ] AC-6 — Gerçekleşme: Kasım dönemli satırın Aralık tarihli tahsilatı Aralık gerçekleşmesine,
  Ocak dönemli satırın Aralık tarihli erken tahsilatı Aralık'a yazılır; "Bu ay tahsil edilen"
  kartı bu ayın tahsilatlarının toplamıdır; elle gerçekleşme yazan bir yol yoktur.
- [ ] AC-7 — Özet kartlar: Geciken tahsilat = GECİKTİ satır toplamı ve sayısı, Bekleyen = bu ay
  ve ileri dönemli BEKLİYOR satır toplamı ve sayısı; süzgeç ve aramadan etkilenmez; tahsilattan
  sonra yenilenir.
- [ ] AC-8 — Liste: Açık süzgeci varsayılan; GECİKTİ ve TAHSİL EDİLDİ süzgeçleri yalnız o
  satırları gösterir; sıra dönem → iş no → oluşma sırası; arama iş no ve müşteride Türkçe
  karaktere duyarsız; 51. satır ikinci sayfada; başlık sayısı tüm satırları, sayfalama sayısı
  eşleşenleri gösterir; 5.000 satırlı kurumda liste ve kartlar < 2 sn; boş, süzgeçte sonuç yok, yükleniyor ve hata
  durumları mockup'la aynı anlamda.
- [ ] AC-9 — Hep-ya-hiç ve olay kaydı: satır güncellemesi, kalan satır ya da olaylardan biri
  yazılamazsa hiçbiri yazılmaz; diyalog iptalinde hiçbir şey yazılmaz; "Tahsil edildi" ve (kısmide)
  "Satır bölündü" olayları ek bilgileriyle yazılır; geçmiş ay tarihli tahsilat geçmiş ay
  düzeltmesi olarak işaretlenir; olay kaydı güncellenemez ve silinemez.
- [ ] AC-10 — Eşzamanlılık: aynı satıra eşzamanlı iki tahsilattan yalnız biri uygulanır, diğeri
  çakışma alır; tahsil edilmiş satıra ikinci tahsilat reddedilir; satır toplamı değişmez.
- [ ] AC-11 — Diyalog ve paneller mockup'la aynı anlamda: adım 1 (tam, kısmi, doğrulama hatası),
  adım 2 (tam onay, kısmi + geçmiş ay onayı, kaydediliyor, hata — girdiler korunur, çakışma),
  satır paneli beş durumu, teklif panelindeki İş bölümü üç rozeti ve bölünmüş satırları;
  klavyeyle baştan sona tamamlanır, odak tuzağı ve Esc çalışır.
- [ ] AC-12 — Yetki ve izolasyon: Satış ve Görüntüleyici "Tahsil edildi" düğmesini görmez,
  sunucu isteklerini reddeder; tüm roller ekranı görür; başka kurumun satırında tahsilat
  "bulunamadı" ile reddedilir ve hiçbir şey yazılmaz; kartlar ve liste başka kurumun satırını
  içermez; oturumsuz istek reddedilir.

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | |
| Fix rounds | |
| Review findings: real / noise / deferred | |
| Regressions introduced | |
| Bugs escaped to production | |
