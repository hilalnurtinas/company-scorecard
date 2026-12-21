# Spec 0038 — Haftalık karne e-posta özeti

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0038-plan.md`
- Self-critique: done

## Intent
Şirket sahibi "hedefin neresindeyiz" sorusunun cevabını uygulamayı açmadan, her pazartesi sabahı e-posta kutusunda
görmek istiyor (v1 kapsamı: "e-posta özeti (haftalık karne)"; başarı ölçütü: GM karneyi haftada ≥2 kez açıyor). Bu
spec, karnenin dört kahraman sayısını, geçen haftanın hareketini ve en eski geciken tahsilatları kısa bir e-postayla
yalnız kendi kurumunun yetkili ve özeti açmış kullanıcılarına gönderir; her kullanıcı kendi tercihini Ayarlar'dan ya
da e-postadaki bağlantıdan yönetir. Rakamlar karneyle aynı hesaptan gelir; özet ayrı bir doğruluk kaynağı değildir.
Başarı: Sahip her pazartesi 08:00'de, karnede gördüğüyle aynı rakamları taşıyan tek bir e-posta alır; hiçbir kurumun
verisi başka bir kuruma ya da özeti kapatmış, erişimi kapalı bir kişiye gitmez. Bilinçli olarak yapılmayanlar: genel
bildirim sistemi, davet e-postası (ayrı spec), zamanı ya da içeriği ayarlanabilen raporlar, PDF eki, mobil push.

## Requirements
1. **Zamanlama.** Özet her **pazartesi 08:00**'de, kurumun saat dilimine göre hazırlanır ve gönderilir. v1'de saat,
   gün ve sıklık değiştirilemez. Sunucu 08:00'de çalışmıyorsa gönderim aynı gün 12:00'ye kadar telafi edilir; 12:00'den
   sonra o hafta atlanır (öz-eleştiri G3). "Geçen hafta" bir önceki pazartesi 00:00 – pazar 23:59'dur (kurum takvimi).
2. **Alıcılar.** Kurumun **etkin** (erişimi açık, daveti kabul edilmiş) ve özeti **açık** olan kullanıcıları. Varsayılan:
   Sahip rolündeki kullanıcıda açık; Satış, Finans ve Görüntüleyicide kapalı. Varsayılan, kullanıcı tercihini hiç
   değiştirmediyse geçerlidir; rol değişikliği kullanıcının açıkça seçtiği tercihi değiştirmez. Erişimi kapatılmış ya da
   daveti bekleyen kişiye özet gitmez. Her alıcı yalnız kendi kurumunun özetini alır; bir e-postada tek alıcı vardır
   (başka alıcının adresi görünmez).
3. **Boş kurum.** Kurumda hiç teklif, iş, hedef ve gider yoksa o hafta özet gönderilmez.
4. **İçerik — üst bilgi.** Konu: "Haftalık karne · <kurum adı> · 21 Aralık 2026". Gövdenin başında kurum adı, "Haftalık
   karne özeti", tarih ve "Tüm tutarlar KDV hariç"; 08:00 dışında hazırlanan e-postada (yeniden deneme, telafi)
   "21 Aralık 2026 09:00 itibarıyla" — rakamlar hazırlama anında yeniden hesaplanır, içerik saklanmaz (G4).
5. **İçerik — dört kahraman sayı** (BR-17; karneyle aynı hesap, gönderim anındaki değerler):
   - **Bu ay hedef → gerçekleşme:** "₺4.500.000 → ₺3.280.000 · %72" (oran aşağı yuvarlanır); bu ay hedef yoksa
     "Bu ay için hedef yok" ve yalnız gerçekleşme.
   - **Açık teklif hattı:** toplam ve "<N> teklif".
   - **Bu ay gelir − gider:** net (negatif olabilir), altında "gelir ₺… · gider ₺…".
   - **Geciken tahsilat:** toplam ve "<N> satır · en eskisi <G> gün"; yoksa "Geciken tahsilat yok".
6. **İçerik — geçen hafta.** "Geçen hafta (14–20 Aralık)": tahsil edilen toplam ve tahsilat sayısı (tahsilat tarihi o
   haftada olan; nakit esası, BR-9), kazanılan teklif sayısı ve toplamı, açılan teklifsiz iş sayısı. Hareket yoksa
   "Geçen hafta tahsilat ya da yeni iş yok."
7. **İçerik — geciken satırlar.** En eski (gecikme günü en büyük) en çok **5** geciken satır: iş no, müşteri unvanı,
   dönem, tutar, "GECİKTİ · <G> g" (BR-7; iptal edilmiş işin satırı girmez — spec 0031). 5'ten fazlaysa "ve <N> satır
   daha". Yoksa bölüm gösterilmez.
8. **İçerik — ayın ilk haftası.** Pazartesi ayın 1–7. günündeyse dört sayının üstünde "Geçen ayın kapanışı (Kasım
   2026): hedef ₺… → gerçekleşme ₺… · %…" satırı görünür (hedef yoksa yalnız gerçekleşme).
9. **İçerik — alt bilgi.** "Karneyi aç" bağlantısı (uygulamanın karne adresi; giriş gerekir), "Bu e-postayı Şirket
   Karnesi'nde haftalık özeti açık olduğu için aldınız." ve "Bu özeti almak istemiyorum" bağlantısı (Req 11). E-posta
   HTML ve düz metin olarak iki biçimde gönderilir; ikisi aynı bilgileri taşır. Tutarlar kuruşsuz, bin ayraçlı (BR-15).
10. **Tercih — Ayarlar.** Kenar çubuğundaki "Ayarlar" **dört role de** açılır. Ayarlar'da iki sekme vardır:
    "Kullanıcılar" (yalnız Sahip; spec 0024 değişmez) ve **"E-posta özeti"** (dört rol). Sahip olmayan rol Ayarlar'da
    doğrudan "E-posta özeti"ni görür; "Kullanıcılar" sekmesi ona görünmez ve adresi yine reddedilir. "E-posta özeti"
    sekmesinde tek bir anahtar: **"Haftalık karne özetini e-postayla al"**, altında "Her pazartesi 08:00 · <e-posta
    adresi>". Anahtar değişince tercih hemen kaydedilir ("Kaydedildi." duyurulur); kayıt sürerken anahtar kapalıdır;
    hata olursa anahtar eski konumuna döner ve "Tercih kaydedilemedi. Tekrar deneyin." görünür. Kullanıcı yalnız kendi
    tercihini görür ve değiştirir; Sahip başkasının tercihini değiştiremez.
11. **Tercih — e-postadan kapatma.** "Bu özeti almak istemiyorum" bağlantısı giriş gerektirmeyen bir sayfa açar:
    "<kurum adı> haftalık karne özeti", "<maskeli e-posta> adresine gelen haftalık özeti kapatmak üzeresiniz." ve
    **"Özeti kapat"** düğmesi. Bağlantıyı açmak tercihi **değiştirmez**; yalnız düğme kapatır (e-posta tarayıcılarının
    bağlantıyı önceden açması özeti kapatmamalı). Sonra "Haftalık özet kapatıldı. Yeniden açmak için Ayarlar › E-posta
    özeti." görünür. Bağlantı kullanıcıya ve kuruma özeldir, tahmin edilemez, 30 gün geçerlidir ve yalnız özet
    tercihini kapatabilir; geçersiz ya da süresi dolmuş bağlantıda "Bu bağlantı geçersiz ya da süresi dolmuş.
    Özeti Ayarlar › E-posta özeti'nden kapatabilirsiniz." görünür ve hiçbir şey değişmez. Zaten kapalıysa düğme yine
    "kapatıldı" sonucunu gösterir (iki kez kapatma hata değildir).
12. **Gönderim kaydı ve yeniden deneme.** Her (kurum, hafta, alıcı) için en çok bir başarılı gönderim olur: aynı hafta
    için ikinci kez hazırlama (yeniden başlatma, iki sunucu) aynı kişiye ikinci e-posta göndermez. Başarısız gönderim
    aynı gün 12:00'ye kadar saat başı en çok 3 kez yeniden denenir (her denemede içerik o anki değerlerle
    yeniden hesaplanır, Req 4); sonra o alıcı için o hafta "başarısız" kalır.
    Kayıt kurum, hafta, kullanıcı kimliği, deneme sayısı, sonuç ve zamanı tutar; **e-posta adresi, ad ve içerik
    tutulmaz** ve loglara yazılmaz (KVKK). Gönderim olay kaydına (EventLog) yazılmaz; tercih değişikliği de yazılmaz.
13. **Kiracı ve yetki.** Özetin her rakamı yalnız alıcının kurumundan hesaplanır; hesap kullanıcı oturumu olmadan,
    sistem eylemi olarak ve kurum kimliği açıkça verilerek yapılır (ADR-0011 süresiz uzatma deseni). Tercih uçları
    kurum ve kullanıcı kimliğini yalnız oturumdan alır; e-postadan kapatma bağlantısı kurum ve kullanıcıyı yalnız
    bağlantının kendisinden çözer (spec 0029 deseni).

## User experience
- Flow (alıcı): pazartesi 08:00 → e-posta "Haftalık karne · Boreas Mühendislik A.Ş. · 21 Aralık 2026" → dört sayı,
  geçen hafta, geciken satırlar → "Karneyi aç" (giriş → Karne) ya da "Bu özeti almak istemiyorum" → kapatma sayfası
  → "Özeti kapat" → "Haftalık özet kapatıldı."
- Flow (tercih): kenar çubuğu "Ayarlar" → "E-posta özeti" sekmesi → anahtar → "Kaydedildi."
- States:
  - E-posta: olağan hafta · ayın ilk haftası (geçen ay kapanışı) · geciken tahsilat yok + bu ay hedef yok · geçen
    hafta hareket yok.
  - Ayarlar › E-posta özeti: açık · kapalı · kaydediliyor · hata · Sahip (iki sekme) · Sahip olmayan rol (yalnız
    E-posta özeti).
  - Kapatma sayfası: onay ("Özeti kapat") · kapatıldı · geçersiz ya da süresi dolmuş bağlantı.
- Design reference: Mockup: yayımlanmadı (insan kararı) · kaynak: docs/design/mockups/0038/index.html (bu taslağın
  commit'i). Sekmeler: `#eposta-olagan`, `#eposta-ay-basi`, `#eposta-hedefsiz-gecikmesiz`, `#ayarlar-sahip`,
  `#ayarlar-finans-kapali`, `#ayarlar-kaydediliyor`, `#ayarlar-hata`, `#kapatma-onay`, `#kapatma-tamam`,
  `#kapatma-gecersiz`.
- Accessibility: e-posta tablo düzeninde de okunur (tablolar düzen için `role="presentation"`), metin ≥ 14 px,
  kontrast ≥ 4.5:1, düz metin sürümü; anahtar `role="switch"` + `aria-checked`, etiketiyle bağlı; "Kaydedildi." ve hata
  `aria-live="polite"`; sekmeler `role="tablist"`; kapatma sayfası klavyeyle tamamlanır, odak başlıkta açılır.

## Constraints & out of scope
- Sensitive area: Kişisel veri (KVKK), Kiracı izolasyonu, Yetki ve roller, Hesaplanan değerler (`docs/domain.md`,
  hassas alan 6, 1, 4, 7).
- Hesap tek kaynaktan: dört sayı karne sorgusunun kendisinden gelir; özet için ikinci bir hesap ya da özet tablosu
  yazılmaz (değişmez 4).
- Gönderim altyapısı bu spec'le gelir (SMTP; sırlar ortam değişkeninde, `docs/security.md`); geliştirme ve testte
  gerçek posta gönderilmez (yerel test posta kutusu). Gönderen adı ve adresi ile "Karneyi aç" adresi kurum ayarı
  değil, ortam yapılandırmasıdır (G5).
- Supersedes: spec 0024 Req 1'in "Ayarlar'ı yalnız Sahip görür; diğer roller pasif görür" kuralı — Ayarlar dört role
  açılır, "Kullanıcılar" sekmesi ve uçları yalnız Sahip'e kalır.
- Bu spec `docs/domain.md`'yi günceller: sözlüğe "Haftalık özet" ve "Özet tercihi"; hassas alan 6'ya alıcı kuralı.
  `docs/architecture.md` Notifications satırı gönderim kaydıyla doldurulur.
- Mockup Artifacts'a yayımlanmaz; onaylı sürüm repodaki kaynağın commit'idir, ship galerisi yerel dosyadır
  (`docs/process.md` adım 2'den sapma; 0007'den beri insan kararı).
- Size: iki kullanıcı yeteneği (özeti almak; tercihi yönetmek), 13 gereksinim, 12 kabul kriteri. Split: proposed 0038
  gönderim + 0039 tercih; kept as one — hilalnurtinas, 2026-12-19, alıcı kuralı (varsayılan + tercih) ve her
  e-postadaki kapatma bağlantısı gönderimden ayrılamaz (G2).
- Kapsam dışı: davet e-postası; diğer bildirimler; gönderim saatini, gününü ya da içeriğini ayarlamak; Sahip'in
  başkasının tercihini yönetmesi; gönderim geçmişi ekranı; PDF ya da ek; çok dilli e-posta; okundu takibi (izleme
  pikseli yok); B-43 (yenilemede oturum).

## Öz-eleştiri kararları (hilalnurtinas, 2026-12-19)
- **G1 — Ayarlar dört role açılır:** Sahip olmayan roller yalnız "E-posta özeti" sekmesini görür; "Kullanıcılar" ve
  uçları Sahip'e kalır (Req 10; 0024 Req 1'in yerine geçer).
- **G2 — Tek spec:** bölme önerildi, tek spec olarak tutuldu (Constraints, Size).
- **G3 — Kaçırılan gönderim:** aynı gün 12:00'ye kadar telafi, sonra o hafta atlanır (Req 1).
- **G4 — Yeniden hesap:** yeniden deneme ve telafide rakamlar o anki değerlerdir, e-posta hazırlama saatini yazar
  (Req 4, 12); içerik saklanmaz.
- **G5 — Ortam yapılandırması:** gönderen ve "Karneyi aç" adresi ortamdan; geliştirmede yerel test posta kutusu
  (Constraints).

## Acceptance criteria
- [ ] AC-1 — Pazartesi 21.12.2026 08:00'de (Europe/Istanbul) Boreas'ın Sahibi tek bir e-posta alır: konu "Haftalık
  karne · Boreas Mühendislik A.Ş. · 21 Aralık 2026"; dört sayı aynı anda okunan karne yanıtıyla birebir aynı; geçen
  hafta 14–20 Aralık tahsilatları ve kazanılan teklifleri; HTML ve düz metin aynı bilgiler.
- [ ] AC-2 — Saat ve hafta sınırları: kurum saatine göre pazartesi 07:59'da hazırlanmaz, 08:00'de hazırlanır; pazar
  23:59'da tarihli tahsilat geçen haftaya, pazartesi 00:00'daki bu haftaya girer; saat dilimi farklı iki kurum kendi
  08:00'inde alır; 08:00'de kapalı olan sunucu 11:30'da açılınca o gün gönderir ("11:30 itibarıyla"), 12:01'de
  açılırsa o hafta göndermez.
- [ ] AC-3 — Alıcılar: varsayılanla yalnız Sahip alır; özeti açan Finans alır, kapatan Sahip almaz; erişimi kapatılmış
  kullanıcı ve bekleyen davet almaz; Sahip → Satış rol değişikliği açıkça seçilmiş tercihi değiştirmez; her e-postada
  tek alıcı.
- [ ] AC-4 — Boş kurum özet almaz; tek bir gideri olan kurum alır.
- [ ] AC-5 — Geciken satırlar: en eski 5 satır gecikme gününe göre, 7 geciken satırda "ve 2 satır daha"; iptal
  edilmiş işin satırı yok; geciken yoksa bölüm yok ve kart "Geciken tahsilat yok"; bu ay hedef yoksa "Bu ay için
  hedef yok".
- [ ] AC-6 — Ayın ilk haftası: 07.12.2026 pazartesisi (ayın 7'si) özetinde "Geçen ayın kapanışı (Kasım 2026)" var;
  14.12.2026'da yok; Ocak'ın ilk pazartesisinde Aralık kapanışı.
- [ ] AC-7 — Tek gönderim ve yeniden deneme: aynı hafta için iki kez tetiklenen hazırlama (eşzamanlı dahil) aynı
  kişiye tek e-posta gönderir; posta sunucusu ilk denemede hata verirse 09:00'da yeniden denenir ve başarılı olur;
  3 başarısız denemeden sonra o hafta için başka deneme yok; başarısız alıcı diğer alıcıları durdurmaz.
- [ ] AC-8 — KVKK: gönderim kaydında e-posta adresi, ad ve içerik yok; uygulama logları gönderim sırasında e-posta
  adresi ve tutar içermez; e-posta gövdesinde başka kullanıcının adı ya da adresi yok.
- [ ] AC-9 — Kiracı: iki kurum aynı anda özet aldığında her e-postadaki her rakam, müşteri unvanı ve iş no yalnız
  kendi kurumundandır (B kurumunun geciken satırı A'nın özetine girmez).
- [ ] AC-10 — Ayarlar: dört rol "Ayarlar"ı açar; Sahip "Kullanıcılar" ve "E-posta özeti"ni, diğer roller yalnız "E-posta
  özeti"ni görür ve Kullanıcılar adresi/uçları onlara yine kapalıdır (0024 testleri yeşil); anahtar açılıp kapatılınca
  tercih kalıcıdır ("Kaydedildi."); hata durumunda anahtar geri döner ve hata metni görünür; tercih ucu başka
  kullanıcının tercihini değiştiremez, oturumsuz istek reddedilir.
- [ ] AC-11 — E-postadan kapatma: bağlantıyı açmak tercihi değiştirmez; "Özeti kapat" kapatır ve sonraki pazartesi o
  kişiye özet gitmez; iki kez kapatma hata vermez; değiştirilmiş, başka kullanıcıya ait ya da 30 günden eski bağlantı
  "geçersiz" sayfasını gösterir ve hiçbir şey değiştirmez; sayfada adres maskelidir.
- [ ] AC-12 — Ekran durumları mockup 0038'deki sekmelerle aynı anlamdadır (e-posta istemcisi görünümü dahil); Ayarlar
  anahtarı ve kapatma sayfası klavyeyle tamamlanır.

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 0 onaydan sonra (taslak ve mockup 3e13ba9, öz-eleştiri a8c9c1e onaydan önce) |
| Fix rounds | 3 (review 1 → fix-1 kod; VERIFY 1 → fix-2 test; review 3 → fix-3 yalnız belge; review 2, VERIFY 2 temiz) |
| Review findings: real / noise / deferred | 10 / 0 / 0 (review 1: M-1, L-1, L-2, L-3, I-1, I-2; VERIFY 1: F-1, F-2, F-3; review 3: I-1) |
| Regressions introduced | 0 |
| Bugs escaped to production | — (ship anında bilinmiyor) |
