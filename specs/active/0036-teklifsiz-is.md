# Spec 0036 — Teklifsiz doğrudan sözleşme ile iş açma

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0036-plan.md`
- Self-critique: done

## Intent
Her iş tekliften doğmuyor: yenilenen bakım sözleşmeleri, pilot öncesinden süren sözleşmeler, telefonda
kapanan işler. Bugün bunları sisteme sokmanın tek yolu sahte bir teklif açıp kazanmak; bu, Teklif Hattı'nı
ve kazanma oranını bozuyor, kullanıcıya çift iş yaptırıyor. Bu spec Sahip, Satış ve Finans'ın İş ve Gelir
Planı ekranından, teklif olmadan, doğrudan bir sözleşmeden **iş** açmasını sağlar (BR-4 son cümlesi): iş
`İŞ-NNN` numarasını kurumun iş sayacından alır, gelir planı kazanma sihirbazındaki beş dağıtım şablonuyla
üretilir; sonrasında tahsilat, GECİKTİ, karne ve hedef zinciri bugünkü gibi akar.

Başarı ölçütleri: iş, satırlar ve olay kaydı tek işlemde hep-ya-hiç yazılır; satır toplamı her an sözleşme
tutarına eşittir (BR-6); teklifsiz iş kazanma oranını ve Teklif Hattı'nı değiştirmez.

Bilinçli olarak yapılmayanlar: işin ayrıntısını ve geçişlerini (tamamla, iptal, sonlandır) İş ve Gelir
Planı'nda gösteren **iş paneli** (ayrı spec 0037 — bu spec'in hemen ardından); Excel'den iş aktarımı;
açılmış işi düzenleme ya da silme; açılıştan önceki tahsilatları toplu girme.

## Requirements
1. **Giriş noktası.** İş ve Gelir Planı ekranının başlığında **"Yeni iş"** düğmesi vardır; yalnız Sahip,
   Satış ve Finans görür. Görüntüleyici görmez. Kurumda hiç gelir planı satırı yokken boş durum metni
   "Kazanılan teklifler ve doğrudan sözleşmeler burada gelir planı satırlarıyla görünür." olur; yetkili
   rolde "Yeni iş" ve "Teklif Hattı'na git" birlikte, Görüntüleyicide yalnız "Teklif Hattı'na git" görünür.
2. **Sihirbaz.** "Yeni iş" iki adımlı **"Yeni iş · doğrudan sözleşme"** sihirbazını açar. Adım 1 sözleşme
   bilgilerini, adım 2 gelir planını alır; "Devam", "Geri", "İptal" ve girdilerin korunması kazanma
   sihirbazındaki gibidir (spec 0011, 0032 Req 8). İptal ya da kapatmada hiçbir şey yazılmaz.
3. **Adım 1 — alanlar.** Hepsi zorunludur:
   - **Müşteri:** kurumun mevcut müşteri kartlarından aranarak seçilir (teklif formundaki müşteri seçicisi;
     sihirbazdan yeni müşteri açılmaz). Seçilmezse "Müşteri seçin.". Aramada sonuç yoksa seçici "Müşteri
     bulunamadı. Önce Teklif Hattı › Müşteriler'den ekleyin." gösterir (öz-eleştiri G2).
   - **Konu:** kırpılır, ardışık boşluklar teke iner; 1–200 karakter (teklif konusuyla aynı kural ve
     mesajlar).
   - **Sözleşme tarihi:** varsayılan kurumun saat dilimine göre bugün; bugünden ileri olamaz ("Sözleşme
     tarihi bugünden ileri olamaz."); bugünden 24 ay öncesinden eski olamaz ("Sözleşme tarihi en fazla 24
     ay geriye gidebilir."). Alt sınır, bugünün tarihinden 24 takvim ayı geri gidilerek bulunur; ayda o gün
     yoksa ayın son günüdür (29.02.2028 → 28.02.2026). Bugün ve alt sınır kabul edilir.
   - **Tutar (₺, KDV hariç):** teklif tutarıyla aynı kurallar ve mesajlar (en az ₺0,01, en çok 2 ondalık,
     en çok ₺999.999.999.999,99; form biçimi tr-TR `45.000,00`). Alanın altında "Sözleşme tutarı 2. adımda
     şablona göre gösterilir; aylık tekrarlıda bu tutar aylık bedeldir." yazar.
   Hatalı alanla "Devam" adım 2'ye geçmez; mesajlar alanların yanındadır.
4. **Sözleşme tarihi = kazanma tarihinin rolü.** Bu işte sözleşme tarihi, tekliften açılan işteki kazanma
   tarihinin yerini her kuralda tutar: başlangıç dönemi ve elle satır dönemleri sözleşme ayına göre
   sınırlanır (Req 5); tahsilat tarihi sözleşme tarihi ile bugün arasındadır (BR-8); iş kaydında ve
   görünümde "Sözleşme tarihi" olarak görünür.
5. **Adım 2 — dağıtım.** Beş şablon (tek seferlik · eşit aylık taksit · aylık tekrarlı bitişli · aylık
   tekrarlı süresiz · elle), varsayılanı, önizlemesi, sınırları ve mesajları kazanma sihirbazındakiyle
   aynıdır (spec 0011 Req 4–6, 0032 Req 1–9, 0033 Req 1–3); yalnız "kazanma ayı" yerine **"sözleşme ayı"**
   denir ("Başlangıç dönemi sözleşme ayından önce olamaz.", "Dönem sözleşme ayından en fazla 23 ay ileri
   olabilir." …). Adım 1'de girilen tutar teklifin geçerli tutarının yerini tutar: tek seferlik, eşit
   taksit ve elle şablonda sözleşme tutarıdır; aylık tekrarlıda **aylık bedeldir** ve bilgi kutusu "Aylık
   bedel ₺45.000,00 — girilen tutar. Sözleşme tutarı = aylık bedel × ay sayısı." der (süresizde 0033'teki
   süresiz metniyle). Sözleşme tarihi geçmiş bir aydaysa başlangıç dönemi de geçmiş ay olabilir; bu satırlar
   geçmiş ay düzeltmesi sayılmaz, gerçekleşmeyi değiştirmez, tahsil edilmemişse GECİKTİ hesaplanır (0011
   Req 5 ile aynı). Süresiz şablonda ilk plan başlangıç döneminden bu ay + 11'e kadar her ayı kapsar; 24 ay
   geride başlayan süresiz işte bu 36 satıra kadar çıkar ve geçmiş satırlar GECİKTİ görünür. Açılıştan önceki
   tahsilatlar satır satır, geçmiş tarihle girilir ve geçmiş ay düzeltmesi olarak işaretlenir (BR-9, BR-12);
   toplu giriş yoktur (öz-eleştiri G4).
6. **Kayıt.** Adım 2'de "İş aç" (onay metni: "Yeni bir iş açılır ve gelir planı yazılır. Açılan iş
   silinemez."; iş numarası kayıttan önce gösterilmez) tek işlemde yazar: kurumun iş sayacından yeni iş
   (`İŞ-NNN`, BR-16; tekliften açılan işlerle aynı sayaç), durum AKTİF, müşteri, konu, sözleşme tarihi,
   sözleşme tutarı, şablon ve parametreleri, kaynak teklif yok; BEKLİYOR satırlar; olay kaydı (Req 9).
   Biri yazılamazsa hiçbiri yazılmaz. Eşzamanlı iki açılış iki ayrı numara alır; numara atlanmaz ve
   tekrarlanmaz. Satır toplamı sözleşme tutarına eşit olmayan plan hiçbir yoldan yazılmaz (BR-6). Sunucu aynı
   bilgilerle gelen iki isteği ayırt etmez (aynı müşteriyle iki aynı sözleşme meşrudur); çift gönderimi istemci
   önler: kayıt sürerken "İş aç" ve diğer düğmeler kapalıdır (öz-eleştiri G1).
7. **Sunucu doğrulaması.** Req 3 ve 5'teki her kural sunucuda da uygulanır; istemciyi atlayan istek (müşteri
   yok, başka kurumun müşterisi, 201 karakter konu, yarın ya da 24 aydan eski tarih, ₺0,00 ya da 3 ondalıklı
   tutar, kurala aykırı şablon parametreleri) reddedilir ve hiçbir şey yazılmaz.
8. **Sonuç.** Kayıttan sonra sihirbaz kapanır; liste (arama ve süzgeç korunarak) ve özet kartlar yenilenir;
   yeni işin ilk satırının (dönem sırasıyla) paneli açılır ve ekran okuyucuya "İŞ-NNN açıldı."
   duyurulur. Etkin süzgeç ve arama değişmez; yeni satır süzgece uymasa da panel açılır (öz-eleştiri G3).
   Panelin düğmeleri rolün bugünkü yetkisine göredir: Satış'ın açtığı işin panelinde "Tahsil edildi"
   görünmez (tahsilatı Sahip ve Finans girer, BR-8; öz-eleştiri G5). Kaydediliyor ("Kaydediliyor…", düğmeler kapalı) ve hata ("İş açılamadı. Bağlantınızı kontrol
   edip tekrar deneyin."; girdiler korunur, sihirbaz açık kalır) durumları kazanma sihirbazındaki gibidir.
9. **Olay kaydı.** Yeni **"İş açıldı (doğrudan sözleşme)"** olayı: iş no, şablon, satır sayısı (aylık
   tekrarlıda ay sayısı; süresizde ilk plandaki satır sayısı), yapan kullanıcı ve zaman. Konu, tutar ve
   müşteri olaya yazılmaz. Olay kaydı salt eklemedir (invariant 3). Açılış "geçmiş ay değişti" işareti
   üretmez.
10. **Görünüm.** Teklifsiz işin satırları İş ve Gelir Planı listesinde diğer satırlar gibi görünür (iş no
    ve müşteri; arama iş no ya da müşteriyle). Satır panelinde "Teklif" alanı **"Doğrudan sözleşme"**
    gösterir; ek olarak "Konu" ve "Sözleşme tarihi" görünür; Geçmiş'te "İş açıldı · doğrudan sözleşme"
    (kullanıcı ve zamanla). Tekliften açılan işlerin satır paneli değişmez.
11. **Zincir.** Teklifsiz işin satırlarında tahsilat (kısmi bölme dahil), tahsilatı geri alma, GECİKTİ,
    süresiz planın aylık uzatması, karne gerçekleşmesi, geciken tahsilat ve projeksiyon tekliften açılan
    işlerin satırlarındaki gibi çalışır. Teklifsiz iş **kazanma oranına ve Teklif Hattı'na girmez**; hiçbir
    teklif kaydı oluşmaz ya da değişmez.
12. **Yetki ve kiracı.** Yalnız Sahip, Satış ve Finans açar; Görüntüleyicinin isteği sunucuda reddedilir.
    Başka kurumun müşterisiyle istek "bulunamadı" ile reddedilir ve hiçbir şey yazılmaz; oturumsuz istek
    reddedilir. Kurum kimliği yalnız oturumdan gelir.

## User experience
- Flow: İş ve Gelir Planı → "Yeni iş" → **Yeni iş · doğrudan sözleşme** adım 1 (müşteri, konu, sözleşme
  tarihi, tutar) → "Devam" → adım 2 (şablon, parametreler, önizleme; "İş aç") → sihirbaz kapanır, liste
  yenilenir, yeni işin ilk satırının paneli açılır ("Teklif: Doğrudan sözleşme").
- States:
  - Liste: "Yeni iş" düğmeli başlık (Sahip/Satış/Finans) · salt okunur rol (düğme yok) · boş durum (yeni
    metin; yetkili rolde "Yeni iş" + "Teklif Hattı'na git").
  - Sihirbaz adım 1: dolu · doğrulama hatası (müşteri seçilmedi, konu boş, tarih ileri, tutar ₺0,00).
  - Sihirbaz adım 2: eşit taksit önizleme · aylık tekrarlı (bilgi kutusu "girilen tutar") · kaydediliyor ·
    hata. Süresiz, elle ve doğrulama hataları 0032/0033 mockup'larındaki gibidir ("kazanma ayı" →
    "sözleşme ayı").
  - Sonuç: liste + yeni işin satır paneli ("Doğrudan sözleşme", konu, sözleşme tarihi, Geçmiş).
- Design reference: Mockup: yayımlanmadı (insan kararı) · kaynak: docs/design/mockups/0036/index.html
  @4e9561e (sekmeler: `#gelir-plani-yeni-is`, `#gelir-plani-salt-okunur`, `#gelir-plani-bos`, `#yeni-is-adim1`,
  `#yeni-is-adim1-hata`, `#yeni-is-esit-taksit`, `#yeni-is-aylik-tekrarli`, `#yeni-is-kaydediliyor`,
  `#yeni-is-hata`, `#gelir-plani-dogrudan-is`); değişmeyen sihirbaz durumları için
  docs/design/mockups/0032/index.html ve docs/design/mockups/0033/index.html.
- Accessibility: sihirbaz odak tuzaklı diyalog (`role="dialog"`, `aria-modal`, Esc kapatır, odak "Yeni iş"
  düğmesine döner; kayıttan sonra açılan panelin başlığına gider); adım başlığı "Adım 1/2" ile okunur;
  müşteri seçici combobox'tır (teklif formundaki gibi); alan hataları `aria-invalid` + `aria-describedby`;
  "İŞ-NNN açıldı." `aria-live="polite"`; şablon radyo grubu `fieldset`/`legend`; kontrast ≥ 4.5:1.

## Constraints & out of scope
- Sensitive area: Kiracı izolasyonu, Para hesapları, Salt ekleme kayıtları, Yetki ve roller
  (`docs/domain.md`, hassas alan 1, 2, 3, 4).
- Para: `decimal`/`numeric(18,2)`, `float` yasak, `AwayFromZero`; dağıtım hesabı kazanmadakiyle aynı yoldan
  (iki ayrı hesap yazılmaz); en büyük tutar × 24 ay saklanabilir (0032 AC-3 ile aynı).
- Bu spec `docs/domain.md`'yi günceller: İş terimi (kaynak teklif isteğe bağlı; konu ve sözleşme tarihi),
  BR-4 son cümlesi (açan roller, sözleşme tarihinin kazanma tarihinin rolü, 24 ay alt sınır), BR-8 (tahsilat
  tarihinin alt sınırı: kazanma ya da sözleşme tarihi), olay kaydı satırı (yeni olay).
- **Geçici boşluk:** iş paneli (0037) ship edilene kadar teklifsiz iş tamamlanamaz, iptal edilemez ve
  sonlandırılamaz — geçişler bugün yalnız teklif panelindeki İş bölümündedir. 0037 bu spec'in hemen ardından
  gelir; 0037'nin ANALYZE'ı bu spec ship edilince başlar (öz-eleştiri G6). Split: önerilen 0036 (açma) + 0037 (iş paneli); ikiye bölündü — S1 kararı, hilalnurtinas,
  2026-12-17.
- Kapsam dışı: iş paneli ve teklifsiz işin geçişleri (0037); konu ile arama; sihirbazdan müşteri açma;
  Excel'den iş aktarımı; açılmış işin müşterisini, konusunu, tutarını, tarihini ya da planını değiştirmek;
  işi silmek; teklifsiz işi sonradan bir teklife bağlamak; demo verisine teklifsiz iş eklemek.
- Mockup Artifacts'a yayımlanmaz; onaylı sürüm repodaki kaynağın commit'idir, ship galerisi yerel dosyadır
  (`docs/process.md` adım 2'den sapma; 0007'den beri insan kararı).
- Size: tek kullanıcı yeteneği (teklifsiz iş açmak), 12 gereksinim, 11 kabul kriteri.

## Acceptance criteria
- [ ] AC-1 — Finans, Kartal Makine Ltd. için "Kompresör bakım sözleşmesi 2027", sözleşme tarihi 15.12.2026,
  tutar ₺360.000,00, 4 eşit taksit, başlangıç 2027-01 ile iş açar → yeni AKTİF iş sıradaki `İŞ-NNN`,
  sözleşme tutarı ₺360.000,00, 2027-01 … 2027-04 arası 4 BEKLİYOR ₺90.000,00 satır, kaynak teklif yok;
  hiçbir teklif oluşmaz ya da değişmez; Sahip ve Satış da aynı sonucu alır.
- [ ] AC-2 — Şablonlar: tek seferlik, eşit taksit (kuruş farkı son taksitte), aylık tekrarlı bitişli
  (₺45.000,00 × 12 = ₺540.000,00), süresiz (ilk plan bu ay + 11'e kadar) ve elle (toplam tam eşit) 0011,
  0032 ve 0033'ün örnekleriyle aynı satırları üretir; her durumda satır toplamı sözleşme tutarına eşittir;
  24 ay × ₺999.999.999.999,99 saklanır.
- [ ] AC-3 — Sözleşme tarihi sınırları (bugün 17.12.2026): bugün ve 17.12.2024 kabul; 18.12.2026 ve
  16.12.2024 reddedilir; 29.02.2028 için alt sınır 28.02.2026'dır (birim). Başlangıç dönemi sözleşme ayı ve
  +12 ay kabul, −1 ay ve +13 ay reddedilir; elle dönem sözleşme ayı ve +23 kabul, −1 ve +24 reddedilir;
  mesajlar "sözleşme ayı" der.
- [ ] AC-4 — Adım 1 doğrulaması (istemci ve sunucu): müşterisiz, boş ve 201 karakterli konu, 200 karakter
  sınırı kabul; müşteri aramasında sonuç yokken "Müşteri bulunamadı. Önce Teklif Hattı › Müşteriler'den
  ekleyin." görünür; tutar ₺0,01 kabul, boş, ₺0,00, negatif, 3 ondalıklı ve üst sınırın üstü reddedilir; her red
  alanın yanında, "Devam" adım 2'ye geçmez; sunucuyu doğrudan çağıran geçersiz istek reddedilir ve hiçbir
  şey yazılmaz.
- [ ] AC-5 — Hep-ya-hiç ve sayaç: iş, satır ya da olay kaydından biri yazılamazsa iş, satır, olay ve sayaç
  değişmez; eşzamanlı iki açılış iki farklı ardışık numara alır; tekliften kazanma ile teklifsiz açılış aynı
  sayacı paylaşır, numara tekrarlanmaz.
- [ ] AC-6 — Olay kaydı: "İş açıldı (doğrudan sözleşme)" iş no, şablon ve satır sayısını (aylık tekrarlıda
  ay sayısı) taşır, konu, tutar ve müşteri içermez; güncellenemez ve silinemez; geçmiş sözleşme ayında açılış
  karnede "geçmiş ay değişti" işareti üretmez.
- [ ] AC-7 — Görünüm: satır panelinde "Teklif: Doğrudan sözleşme", "Konu", "Sözleşme tarihi" ve Geçmiş'te
  "İş açıldı · doğrudan sözleşme"; tekliften açılan işin satır paneli değişmez; liste araması iş no ve
  müşteriyle teklifsiz işi bulur; kayıttan sonra liste ve kartlar yenilenir, yeni işin ilk satırının paneli
  açılır ve "İŞ-NNN açıldı." duyurulur — süzgeç TAHSİL EDİLDİ iken de süzgeç değişmeden; Satış'ın açtığı
  işin panelinde "Tahsil edildi" yoktur; "İş aç" kayıt sürerken kapalıdır (ikinci tıklama ikinci iş açmaz).
- [ ] AC-8 — Zincir: teklifsiz işin satırında kısmi tahsilat satırı böler ve toplam sözleşme tutarına eşit
  kalır; tahsilat tarihi sözleşme tarihi ve bugün kabul, sözleşme tarihinden bir gün önce reddedilir;
  dönemi geçmiş BEKLİYOR satır GECİKTİ hesaplanır; karne gerçekleşmesi ve projeksiyonu bu satırları içerir;
  kazanma oranı ve açık teklif hattı açılıştan önceki ve sonraki değerde aynıdır.
- [ ] AC-9 — Yetki ve kiracı: Görüntüleyici "Yeni iş" düğmesini görmez ve isteği sunucuda reddedilir;
  başka kurumun müşterisiyle istek "bulunamadı" ile reddedilir ve hiçbir şey yazılmaz; oturumsuz istek
  reddedilir; A kurumunun teklifsiz işi B kurumunun listesinde ve satır panelinde görünmez.
- [ ] AC-10 — Sihirbaz davranışı: "Geri" ve şablon değiştirmede girdiler korunur; iptal ya da Esc'te hiçbir
  şey yazılmaz ve odak "Yeni iş" düğmesine döner; kaydediliyor ve hata durumları mockup'taki metinle; hata
  sonrası girdiler korunur ve yeniden denenir.
- [ ] AC-11 — Ekran durumları mockup 0036'daki sekmelerle aynı anlamdadır; boş durum yetkili rolde "Yeni iş"
  ve "Teklif Hattı'na git", Görüntüleyicide yalnız "Teklif Hattı'na git" gösterir; sihirbaz klavyeyle baştan
  sona doldurulup kaydedilir.

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 1 (taslak ve mockup 4e9561e; öz-eleştiri kararları ve mockup sürümü 6ed644a onaydan önce; onaydan sonra değişiklik yok) |
| Fix rounds | 3 (review 1 → fix-1; VERIFY 1 → fix-2; review 3 → fix-3; review 2 ve 4 temiz) |
| Review findings: real / noise / deferred | 8 / 4 / 0 (real: review 1 L-1, L-2, I-2, I-3, I-5; VERIFY 1 V-3, V-4; review 3 L-1 — hepsi Low/Info; noise: review 1 I-1, I-4; VERIFY 1 V-1, V-2) |
| Regressions introduced | 0 (fix-2'nin yer tutucu değişikliği önizleme yenilenirken özet satırında boş tutar bıraktı; review round 3 L-1 olarak yakalandı, fix-3'te düzeldi) |
| Bugs escaped to production | — (ship anında bilinmiyor) |
