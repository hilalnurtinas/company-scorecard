# Spec 0037 — İş paneli

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0037-plan.md`
- Self-critique: done

## Intent
Finans sorumlusu ve şirket sahibi bir işi bütün olarak görmek ve kapatmak (tamamla, iptal et, sonlandır) için bugün
Teklif Hattı'na gidip kazanılmış teklifin panelindeki İş bölümünü açmak zorunda. Teklifsiz (doğrudan sözleşme) işin
teklifi olmadığından bu işler hiç tamamlanamıyor, iptal edilemiyor ve sonlandırılamıyor (spec 0036 "Geçici boşluk").
Bu spec, İş ve Gelir Planı ekranında gelir planı satırından açılan bir **iş paneli** ekler: işin özeti, kaynağı,
gelir planı ve iş düzeyindeki geçmişi tek yerde görünür; Sahip ve Finans, 0031 ve 0034'teki kurallar ve diyaloglarla,
kaynağı ne olursa olsun her işi buradan kapatır. Başarı: her iş — teklifli ya da teklifsiz — İş ve Gelir Planı'ndan
okunur ve kapatılır; kurallar, metinler ve sonuçlar teklif panelindekiyle aynıdır. Bilinçli olarak yapılmayanlar:
ayrı bir iş listesi ekranı, işi düzenleme ya da silme, yeni bir geçiş türü, iş panelinden tahsilat.

## Requirements
1. **Giriş noktası.** Gelir planı satır panelinde, "Müşteri"nin üstünde **"İş"** alanı işin numarasını ve
   **"İşi göster"** bağlantısını gösterir (ör. "İŞ-006 · İşi göster"). Bağlantı tüm rollere görünür. Tıklanınca
   sağdaki panel o işin **iş paneline** dönüşür; liste, süzgeç, arama ve sayfa değişmez, listede satırın seçimi
   korunur. Listedeki satıra tıklamak bugünkü gibi satır panelini açar; iş paneline yalnız "İşi göster" ile
   geçilir (öz-eleştiri G1). Teklif panelindeki İş bölümü (0011, 0031, 0034) değişmez ve orada da çalışmaya devam
   eder.
2. **Adres ve gezinme.** İş panelinin kendi adresi vardır: oturum sürerken adres açılır ya da sayfa yenilenirse aynı
   iş paneli açılır (oturum bugün yalnız bellekte; yenilemede oturumun korunması B-43 — R-08, 2026-12-19). Satır panelinden açıldıysa panelin başında **"← Satıra dön"** bağlantısı her zaman iş panelini açan
   satırın paneline geri götürür; geri yığını tutulmaz — tablodan başka bir satıra geçilmişse iş paneline yine "İşi
   göster" ile dönülür (öz-eleştiri G3); adresle doğrudan açıldıysa bu bağlantı yoktur. "×" ve Esc (diyalog açık değilken) paneli kapatır,
   liste açık kalır.
3. **Özet.** Panel başlığı iş numarasıdır; yanında iş durumu rozeti (AKTİF · TAMAMLANDI · İPTAL, Badge README).
   Altında, sırayla:
   - **Müşteri:** müşteri unvanı.
   - **Kaynak:** teklifli işte **"Teklif"** alanı teklif numarasını gösterir ve Teklif Hattı'nda o teklifin
     paneline bağlantıdır; teklifsiz işte "Teklif" alanı **"Doğrudan sözleşme"** gösterir ve altında **"Konu"**
     görünür (spec 0036 Req 10 ile aynı).
   - **Tarih:** teklifli işte "Kazanma tarihi", teklifsiz işte "Sözleşme tarihi".
   - **Sözleşme tutarı, Dağıtım, Sonlandırma, Tamamlanma / İptal ve Gerekçe:** teklif panelindeki İş bölümüyle
     aynı etiket, biçim ve koşullarla (spec 0031 Req 10, 0033 Req 8, 0034 Req 8; süresiz işte "Sözleşme tutarı
     (planlanan)" ve "Süresiz; plan her ay bir ay uzar.").
   - **Tahsil edilen:** "₺105.000,00 · 1 satır". **Açık:** tahsil edilmemiş satırların toplamı ve sayısı
     ("₺525.000,00 · 5 satır"); İPTAL işte bu alanın adı **"İptal edilen"**, TAMAMLANDI işte gösterilmez. Değer
     sıfır olsa da alan gösterilir ("₺0,00 · 0 satır"; öz-eleştiri G5).
     Toplamlar ve sayılar sunucudan gelir; önyüz hesaplamaz (değişmez 4).
4. **Gelir planı tablosu.** İşin bütün satırları dönem sırasıyla (aynı dönemde bölünmüş satırlar oluşma sırasıyla),
   sayfalamasız: dönem ("Kasım 2026 2026-11", spec 0035), tutar (kuruşlu), durum rozeti (BEKLİYOR · GECİKTİ · N g ·
   TAHSİL EDİLDİ · İPTAL; spec 0012, 0031) ve "Toplam" satırında sözleşme tutarı. Her satırın dönemi o satırın
   **satır paneline** bağlantıdır; satır paneli açılınca listede o satır seçilir (süzgece uymasa da panel açılır,
   0036 G3 gibi). İş panelinde tahsilat ve tahsilatı geri alma düğmesi yoktur; bunlar satır panelinde kalır.
5. **Geçişler.** Sahip ve Finans, AKTİF işte teklif panelindeki düğmeleri aynı koşullarla görür — teklifli ya da
   teklifsiz her iş için:
   - **"İşi tamamla"** (spec 0031 Req 3–4): tahsil bekleyen satır varken pasif, "Tüm satırlar tahsil edilince
     tamamlanabilir · N satır tahsil bekliyor" açıklamasıyla; süresiz ve sonlandırılmamış işte yoktur (0033, 0034).
   - **"İşi iptal et"** (spec 0031 Req 5): gerekçe zorunlu, en çok 500 karakter.
   - **"Sonlandır"** (spec 0034 Req 2–4): yalnız süresiz ve henüz sonlandırılmamış AKTİF işte.
   Diyaloglar, metinleri, doğrulamaları, kaydediliyor / hata / çakışma durumları ve sunucu kuralları teklif
   panelindekinin aynısıdır; teklifsiz işin diyalog özetinde müşteri unvanı işin müşterisidir. Kapalı (TAMAMLANDI,
   İPTAL) işte düğme yoktur.
6. **Geçişin sonucu.** Başarılı geçişte diyalog kapanır; panelin başında "İş tamamlandı." / "İş iptal edildi." /
   "İş sonlandırıldı." durum mesajı görünür ve duyurulur; panel sunucunun döndürdüğü işle yenilenir (rozet, kapanış
   ya da sonlandırma bilgisi, satır rozetleri, Tahsil edilen / Açık); Geçmiş'e olay eklenir; liste ve özet kartlar
   (Geciken tahsilat, Bekleyen) yenilenir, süzgeç ve arama korunur; açan satır artık süzgece uymasa da iş paneli
   açık kalır (öz-eleştiri G2). Olay kaydı, satırlara etkisi, hesaplanan
   değerler ve "geçmiş ay değişti" işareti spec 0031 Req 6–7, 11 ve 0034 Req 5–7'deki gibidir; bu spec yeni bir
   olay türü ya da kural eklemez.
7. **Geçmiş.** Panelin sonunda **"Geçmiş"**, işin kendi olaylarını eskiden yeniye, yapan kullanıcı ve zamanla
   gösterir: teklifli işte **"Teklif kazanıldı · TKF-2026-021"**, teklifsiz işte **"İş açıldı · doğrudan
   sözleşme"**; ardından varsa **"Sonlandırıldı · son ay Mart 2027"**, **"İş tamamlandı"**, **"İş iptal
   edildi"**. Tahsilat, bölme ve tahsilatı geri alma olayları burada gösterilmez (satır panelinin Geçmiş'inde
   kalır). İptal gerekçesi olayda yoktur, özetteki "Gerekçe" alanında görünür (0031 Req 11).
8. **Roller.** Paneli dört rol de açar ve okur. Satış ve Görüntüleyici geçiş düğmelerini görmez; sunucu bu
   rollerin teklifli ya da teklifsiz işteki geçiş isteğini reddeder ve hiçbir şey yazmaz (0031 Req 2, 0034).
9. **Kiracı izolasyonu.** Kullanıcı yalnız kendi kurumunun işini açar. Var olmayan ya da başka kurumun iş kimliğiyle
   açılan adres işi yok sayar (varlığı sızdırılmaz): panel kapanır, liste açık kalır — satır panelindeki gibi
   (spec 0012 Req 16). Oturumsuz ya da süresi dolmuş oturumla iş okunamaz. Kurum kimliği yalnız oturumdan gelir.
10. **Eşzamanlılık.** Panel açıkken iş başka bir oturumda değişirse (geçiş, tahsilat, sonlandırma, süresiz planın
    aylık uzatması) geçiş 0031 Req 13 ve 0034'teki çakışma iletisini alır, hiçbir şey yazılmaz; "İşi yeniden aç"
    paneli sunucudaki son hâliyle yeniden yükler. Panel kendiliğinden yenilenmez.
11. **Yükleme ve hata.** Panel yüklenirken başlık, alan ve tablo iskeleti görünür; yüklenemezse "İş yüklenemedi" ·
    "Sunucuya ulaşılamadı. Verileriniz güvende." ve "Yeniden dene" görünür, liste açık kalır.

## User experience
- Flow: İş ve Gelir Planı → satır → satır paneli "İş: İŞ-006 · İşi göster" → **iş paneli** (özet, gelir planı,
  Geçmiş) → (Sahip/Finans) "İşi tamamla" / "İşi iptal et" / "Sonlandır" → 0031/0034 diyaloğu → onay → panelde
  durum mesajı, yeni rozet ve Geçmiş; liste ve kartlar yenilenir. İş panelinde bir dönem → o satırın satır paneli.
  "← Satıra dön" açan satıra, "×" ya da Esc listeye döner. Teklifli işte "Teklif: TKF-…" → Teklif Hattı'nda teklif
  paneli.
- States:
  - Satır paneli: "İş · İşi göster" bağlantısıyla (bütün roller).
  - İş paneli: yükleniyor (iskelet) · hata ("Yeniden dene") · bulunamadı (panel kapanır, liste açık) · teklifli
    AKTİF, bekleyen satır var (Sahip/Finans; "İşi tamamla" pasif ve açıklamalı, "İşi iptal et" etkin) · teklifsiz
    AKTİF, tüm satırlar tahsil edildi (iki düğme etkin) · teklifsiz süresiz AKTİF ("Sonlandır", "İşi iptal et") ·
    salt okunur rol (Satış, Görüntüleyici; düğme yok) · TAMAMLANDI (başarı mesajıyla) · İPTAL (gerekçe, İPTAL satır
    rozetleri).
  - Diyaloglar iş panelinin üstünde: tamamlama onayı · çakışma ("İş değişti", "İşi yeniden aç"). İptal ve
    sonlandırma diyaloglarının bütün durumları ile tamamlama diyaloğunun kaydediliyor ve hata durumları teklif
    panelindekiyle birebir aynıdır (mockup 0031 `#tamamla-*`, `#iptal-*`; mockup 0034 `#sonlandir-*`).
- Design reference: Mockup: yayımlanmadı (insan kararı) · kaynak: docs/design/mockups/0037/index.html (bu taslağın
  commit'i). Sekmeler: `#satir-paneli-is-baglantisi`, `#is-paneli-yukleniyor`, `#is-paneli-hata`,
  `#is-paneli-teklifli-aktif`, `#is-paneli-dogrudan-tamamlanabilir`, `#is-paneli-suresiz`,
  `#is-paneli-salt-okunur-rol`, `#is-paneli-tamamla-onay`, `#is-paneli-tamamlandi`, `#is-paneli-iptal`,
  `#is-paneli-cakisma`. Değişmeyen diyalog durumları için docs/design/mockups/0031/index.html ve
  docs/design/mockups/0034/index.html.
- Accessibility: iş paneli `aside` "İş ayrıntısı" etiketiyle; açılınca odak panel başlığına (iş no) gider;
  "← Satıra dön" ile odak satır panelinin başlığına, "×"/Esc ile listedeki seçili satıra döner; dönem bağlantıları
  ve "Teklif" bağlantısı klavyeyle ulaşılır, erişilebilir adları dönemi ya da teklif numarasını içerir; diyaloglar
  0031/0034'teki gibi odak tuzaklıdır ve kapanınca odak açan düğmeye, başarıda panel başlığına döner; durum mesajı
  `aria-live="polite"`; pasif "İşi tamamla" açıklamasına `aria-describedby` ile bağlıdır; rozetler metin taşır;
  kontrast ≥ 4.5:1. Giriş ekranı masaüstüdür (v1).

## Constraints & out of scope
- Sensitive area: Kiracı izolasyonu, Yetki ve roller, Hesaplanan değerler (`docs/domain.md`, hassas alan 1, 4, 7).
  Salt ekleme kayıtları ve para hesapları bu spec'te yeni bir yazma yolu almaz: geçişler mevcut sunucu kurallarıyla
  yazılır, tutarlar sunucudan gelir.
- Yeni iş kuralı yoktur: BR-5, BR-6, BR-7, BR-14 ve 0031/0033/0034'ün kuralları aynen uygulanır; teklif panelindeki
  İş bölümü ile iş paneli aynı kuralı iki yerde ayrı hesaplamaz (tek kaynak).
- Yeni olay türü yoktur; panelin açılması olay kaydına yazılmaz.
- Performans: iş paneli v1 hacminde (kurum başına ≤ 2.000 teklif/yıl; süresiz ve bölünmüş satırlarla ~40 satırlık
  iş) 2 sn içinde açılır (öz-eleştiri G4; karne hedefiyle aynı çıta).
- Bu spec `docs/domain.md`'yi günceller: v1 kapsamı satırına iş paneli (İş ve Gelir Planı ekranında; spec 0037);
  BR-5'e "geçişler teklif panelindeki İş bölümünden ve İş ve Gelir Planı'ndaki iş panelinden yapılır; teklifsiz iş
  de tamamlanır, iptal edilir, sonlandırılır". Spec 0036'nın "Geçici boşluk" maddesi bu spec'le kapanır.
- Mockup Artifacts'a yayımlanmaz; onaylı sürüm repodaki kaynağın commit'idir, ship galerisi yerel dosyadır
  (`docs/process.md` adım 2'den sapma; 0007'den beri insan kararı).
- R-08 (hilalnurtinas, 2026-12-19; VERIFY round 1 F-1): Req 2 ve AC-3'teki yenileme maddesi "oturum sürerken" ile
  daraltıldı — oturum bugün yalnız bellekte tutulduğundan yenileme girişe düşer (0037 öncesi; `docs/security.md`
  yenileme token'ı ile çelişik). Yenilemede oturumun korunması ve girişten sonra istenen adrese dönüş B-43'tür.
- Size: tek kullanıcı yeteneği (işi İş ve Gelir Planı'ndan görmek ve kapatmak; geçişler mevcut), 11 gereksinim,
  11 kabul kriteri.
- Kapsam dışı: ayrı iş listesi ekranı ve iş araması; iş panelinden tahsilat ya da tahsilatı geri alma; işi
  düzenleme, silme, yeniden açma; toplu geçiş; iş panelinin teklif panelinin yerini alması; karnede işe bağlantı;
  mobil giriş düzeni; panelin kendiliğinden yenilenmesi.

## Öz-eleştiri kararları (hilalnurtinas, 2026-12-19)
- **G1 — Tek giriş yolu:** liste satırı satır panelini açar; iş paneline satır panelindeki "İşi göster" ile geçilir
  (Req 1); mevcut liste davranışı değişmez.
- **G2 — Geçişten sonra panel açık:** açan satır süzgeçten düşse de iş paneli açık kalır, liste yenilenir (Req 6;
  0036 G3 ile tutarlı).
- **G3 — "← Satıra dön" yığınsız:** her zaman iş panelini açan satıra döner (Req 2).
- **G4 — Performans:** iş paneli 2 sn içinde açılır (Constraints).
- **G5 — Sıfır değerler:** "Tahsil edilen" ve "Açık" sıfırken de gösterilir; TAMAMLANDI işte "Açık" yoktur (Req 3).

## Acceptance criteria
- [ ] AC-1 — Finans, İŞ-006'nın (Şimşek Elektrik Taahhüt, TKF-2026-021, 6 × ₺105.000,00, Ekim 2026–Mart 2027,
  Ekim TAHSİL EDİLDİ, bugün 19.12.2026) Kasım 2026 satır panelinde "İŞ-006 · İşi göster"e tıklar → iş paneli açılır:
  AKTİF, Müşteri, "Teklif: TKF-2026-021", Kazanma tarihi, Sözleşme tutarı ₺630.000,00, "6 eşit aylık taksit",
  Tahsil edilen "₺105.000,00 · 1 satır", Açık "₺525.000,00 · 5 satır", 6 satırlı tablo (Kasım "GECİKTİ · 19 g") ve
  Toplam ₺630.000,00; liste, süzgeç ve arama değişmez; bağlantı dört rolde de görünür.
- [ ] AC-2 — Teklifsiz işte (İŞ-005) "Teklif: Doğrudan sözleşme", "Konu" ve "Sözleşme tarihi" görünür; teklifli
  işte "TKF-2026-021" bağlantısı Teklif Hattı'nda o teklifin panelini açar; süresiz işte "Sözleşme tutarı
  (planlanan)" ve süresiz dağıtım etiketi, sonlandırılmışta "Sonlandırma" görünür; İPTAL işte "Açık" yerine
  "İptal edilen", TAMAMLANDI işte alan yoktur; tahsilatı olmayan işte "Tahsil edilen ₺0,00 · 0 satır" görünür.
- [ ] AC-3 — Tablodaki bir dönem → o satırın satır paneli açılır ve listede o satır seçilir (süzgece uymasa da);
  satır panelinden açılan iş panelinde "← Satıra dön" açan satıra döner, adresle açılan panelde bağlantı yoktur;
  tablodan başka satıra geçildikten sonra da "İşi göster" → "← Satıra dön" iş panelini açan son satıra döner;
  oturum sürerken sayfa yenilenince aynı iş paneli açılır (R-08: yenilemede oturum B-43); iş panelinde "Tahsil edildi" ve "Tahsilatı geri al" yoktur; 40 satırlık
  iş paneli 2 sn içinde açılır.
- [ ] AC-4 — Finans, tüm satırları tahsil edilmiş teklifsiz İŞ-005'i iş panelinden tamamlar → iş TAMAMLANDI,
  "Tamamlanma: 19.12.2026 · Derya Akın", "İş tamamlandı." duyurulur, Geçmiş'e "İş tamamlandı" eklenir, olay kaydı
  0031 Req 11'deki gibi yazılır; aynı işlem teklifli işte de aynı sonucu verir.
- [ ] AC-5 — Sahip, teklifsiz bir işi gerekçeyle iptal eder → İPTAL, gerekçe görünür, tahsil edilmemiş satırlar
  İPTAL rozetli; listede ve özet kartlarda (Geciken tahsilat, Bekleyen) bu satırlar düşer, süzgeç ve arama korunur;
  karnede geciken tahsilat ve projeksiyon 0031 Req 7'deki gibi değişir; gerekçesiz ve 501 karakterli gerekçe
  reddedilir; "Açık" süzgeci etkinken iptalden sonra iş paneli açık kalır.
- [ ] AC-6 — Finans, teklifsiz süresiz bir işi iş panelinden sonlandırır → 0034'teki satır silme, yeni sözleşme
  tutarı ve "Sonlandırıldı · son ay …" olayı aynen oluşur; satır toplamı her an sözleşme tutarına eşittir (BR-6).
- [ ] AC-7 — Düğme koşulları: bekleyen satırlı işte "İşi tamamla" pasif ve açıklamalı; süresiz ve sonlandırılmamış
  işte "İşi tamamla" yok, "Sonlandır" var; sonlandırılmış süresiz işte "Sonlandır" yok; TAMAMLANDI ve İPTAL işte
  hiç düğme yok.
- [ ] AC-8 — Roller: Satış ve Görüntüleyici paneli okur, geçiş düğmesi görmez; bu rollerin teklifsiz işteki
  tamamla, iptal ve sonlandır istekleri sunucuda reddedilir ve hiçbir şey yazılmaz.
- [ ] AC-9 — İzolasyon: B kurumunun iş kimliğiyle açılan adres ve var olmayan kimlik aynı biçimde "bulunamadı"
  sayılır (yanıt ayırt edilemez), panel kapanır, liste açık kalır; oturumsuz okuma reddedilir; A kurumunun işi B
  kurumunun hiçbir iş paneli yanıtında görünmez.
- [ ] AC-10 — Geçmiş: teklifli işte "Teklif kazanıldı · TKF-2026-021", teklifsiz işte "İş açıldı · doğrudan
  sözleşme", ardından sonlandırma, tamamlama ve iptal olayları eskiden yeniye, kullanıcı ve zamanla; tahsilat, bölme
  ve geri alma olayları yoktur. Panel açıkken iş başka oturumda değişirse geçiş çakışma iletisini alır, hiçbir şey
  yazılmaz, "İşi yeniden aç" son hâli yükler.
- [ ] AC-11 — Ekran durumları mockup 0037'deki sekmelerle aynı anlamdadır (yükleniyor, hata ve "Yeniden dene",
  başarı mesajları); odak açılışta panel başlığına, "← Satıra dön"de satır paneli başlığına, kapatmada listedeki
  satıra gider; akış baştan sona klavyeyle tamamlanır; teklif panelindeki İş bölümü davranışı değişmez (0031, 0034
  testleri yeşil).

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 1 (onaydan önce taslak d696458 ve öz-eleştiri de2366a; onaydan sonra R-08: Req 2 ve AC-3 yenileme maddesi "oturum sürerken", b945377) |
| Fix rounds | 3 (review 1 → fix-1; review 2 → fix-2; VERIFY 1 → fix-3; review 3, 4 ve VERIFY 2 temiz) |
| Review findings: real / noise / deferred | 6 / 7 / 0 (real: review 1 F-1, F-3; review 2 F-1; VERIFY 1 F-1 (R-08), F-2, F-5 — noise: review 1 F-2; VERIFY 1 F-3, F-4, I; VERIFY 2 I-1, I-2, I-3; oturum kalıcılığı R-08 ile B-43) |
| Regressions introduced | 0 |
| Bugs escaped to production | — (ship anında bilinmiyor) |
