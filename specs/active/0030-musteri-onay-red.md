# Spec 0030 — Müşteri onayı/reddi

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0030-plan.md`
- Self-critique: done
- Source: kullanıcı talebi "müşteri giriş paneli (tekliflerin onaylanacağı vs alan)" (hilalnurtinas, 2026-12-13);
  spec 0029'un bölme kararıyla ayrılan (B) parçası; netleştirme kararları — hilalnurtinas, 2026-12-13 (7 önerinin
  tümü kabul); öz-eleştiri kararları (7 öneri) — hilalnurtinas, 2026-12-13; hassas alan 1, 3, 4, 6

## Intent
Satış Sorumlusu teklifi müşteri bağlantısıyla iletiyor (spec 0029), ama müşterinin "evet" ya da "hayır"ı hâlâ
e-postada ya da telefonda kalıyor ve sisteme elle taşınıyor. Bu spec ile müşteri, geçerli bağlantıdaki teklif
sayfasından, hesap açmadan, teklifin o sürümünü **onaylar** ya da **reddeder**; satış kararı teklif panelinde ve Teklif
Hattı listesinde görür ve teklifi bugünkü kazanma/kaybetme akışıyla kendisi kapatır. Başarı: müşterinin kararı, hangi
sürüme, ne zaman ve kimin adıyla verildiğiyle sistemde durur; kimse onu yeniden yazmak zorunda kalmaz. Bilinçli olarak
yapılmayanlar: kararın teklif durumunu otomatik değiştirmesi, müşteri hesabı, e-posta/bildirim, revizyon talebi ya da
yazışma, e-imza ve hukuki bağlayıcılık.

## Requirements
1. **Kim, nerede:** müşteri, spec 0029'daki müşteri sayfasında teklif içeriğinin altındaki "Kararınız" bölümünden
   "Onayla" ya da "Reddet"i seçer. Karar yalnız sayfa teklif içeriğini gösterirken verilebilir: bağlantı geçerli
   (0029 Req 5), teklif GÖNDERİLDİ ve bağlı sürüm hâlâ geçerli sürüm (0029 Req 6). Diğer durumlarda 0029'un iletileri
   aynen görünür, karar bölümü görünmez; sunucu bu durumlarda karar isteğini 0029'daki iletinin karşılığıyla reddeder
   ve hiçbir şey yazmaz. Teklifin geçerlilik tarihi geçmiş olsa da karar alınır (bağlantı süresi ondan bağımsızdır,
   0029). Karar, teklif durumu ve geçerli sürüm denetimiyle tutarlı yazılır: satışın eşzamanlı bir durum geçişiyle
   (revizyon, yeni sürüm gönderimi, kapanış) yarışırsa önce tamamlanan geçerlidir; durum önce değiştiyse karar
   reddedilir ve hiçbir şey yazılmaz.
2. **Karar formu:** "Ad soyad" zorunludur (boşlukları kırpılmış 1–100 karakter); "Teklifi (TKF-…, R…, tutar KDV
   hariç) okudum." kutusu zorunludur. Redde "Gerekçe (isteğe bağlı)" alanı vardır (en çok 500 karakter, sayaçlı;
   yalnız boşluktan oluşan gerekçe boş sayılır);
   onayda gerekçe alanı yoktur. "Vazgeç" formu kapatır, hiçbir şey yazmaz. Eksik alanda gönderilmez; alanın altında
   ileti görünür ("Ad soyadınızı yazın.", "Göndermeden önce kutuyu işaretleyin."). Sunucu aynı kuralları uygular;
   ad soyadda Türkçe harfler ve noktalama kabul edilir, kontrol karakterleri (satır sonu dahil) reddedilir;
   ad ve gerekçe düz metin olarak saklanır ve gösterilir (biçimlendirme/HTML yorumlanmaz).
3. **Sürüm başına tek, değişmez karar:** bir teklifin her sürümü için en çok bir müşteri kararı vardır. Karar salt
   eklemedir: değiştirilemez, geri alınamaz, silinemez (hassas alan 3; kurum silme yolu tek istisna, invariant 3).
   Aynı sürüme ikinci karar isteği (ör. iki sekme, iki kişi aynı anda) kabul edilmez; ilk kaydedilen karar geçerlidir
   ve ikinci istekte sayfa "Bu teklif için karar zaten verilmiş." ile mevcut kararı gösterir.
4. **Karar sonrası müşteri sayfası:** teklif hâlâ GÖNDERİLDİ ve sürüm geçerliyken sayfa teklif içeriğini ve karar
   bölümü yerine sonucu gösterir: "Onayınız alındı" ya da "Reddiniz alındı", tarih-saat (kurumun saat dilimi), ad
   soyad, sürüm; redde gerekçe (varsa) "Gerekçeniz" başlığıyla; altında "Teklifi gönderen kişi sizinle iletişime
   geçecek. Kararınızı değiştirmek isterseniz ona yazın." Satış "Yeni bağlantı" oluştursa da aynı sürümün kararı
   yeni bağlantıda da görünür. Teklif sonra kapanır ya da revize edilirse 0029'un "artık açık değil" / "güncellendi"
   iletisi görünür (karar bilgisi de gösterilmez).
5. **Teklif durumu değişmez:** onay ve red teklif durumunu, tutarını, sürümlerini ve teklif hattını değiştirmez.
   Satış onaydan sonra "Kazanıldı" sihirbazını (BR-4), redden sonra "Kaybedildi" (kayıp nedeniyle, BR-2) ya da "Revize
   et"i kendisi kullanır; teklif durum kuralları (BR-1) aynen geçerlidir ve müşteri kararını şart koşmaz.
6. **İç panel — "Müşteri kararı" bölümü:** teklif panelinde, "Müşteri bağlantısı" bölümünün altında. Karar verilmiş
   her sürüm için: karar (Onayladı / Reddetti), sürüm, tarih-saat, ad soyad, redde gerekçe ("—" yoksa). Teklif
   GÖNDERİLDİ, geçerli sürüme bağlı etkin bir bağlantı var ve karar yoksa: "Bekleniyor · R<n>". Bağlantısı hiç
   oluşturulmamış ve kararı olmayan teklifte bölüm görünmez. Karar bilgisi teklif kapandıktan ya da revize edildikten
   sonra da panelde kalır. Yol gösterici metin: onayda "Teklifi kapatmak için "Kazanıldı"yı kullanın.", redde
   "Pazarlık için "Revize et", kapatmak için "Kaybedildi"yi kullanın." — yalnız teklif GÖNDERİLDİ iken ve yalnız bu
   düğmeleri gören rollere. Panelin "Geçmiş" listesinde karar "Müşteri onayladı · R<n>" ya da "Müşteri reddetti ·
   R<n>" olarak, kullanıcı adı yerine "Müşteri bağlantısı" ile görünür (müşterinin adı yazılmaz).
7. **Teklif Hattı listesi:** geçerli sürümü için müşteri kararı olan **açık** (GÖNDERİLDİ) teklifin Durum hücresinde,
   rozetin altında düz metin "Müşteri onayladı" ya da "Müşteri reddetti" görünür (rozet değil; Badge eşleme tablosunda
   karşılığı yok). Kapanmış tekliflerde görünmez.
8. **Roller:** dört rol de (Sahip, Satış, Finans, Görüntüleyici) karar bilgisini panelde ve listede görür; içeride
   kimse müşteri adına karar veremez, kararı düzenleyemez ya da silemez (böyle bir işlem yoktur).
9. **Kiracı izolasyonu:** karar isteği yalnız bağlantının kendi kurumunun, kendi teklifinin bağlı sürümüne yazılır;
   oturumsuz uç kurum, teklif ya da sürüm kimliğini istemciden almaz (bağlantıdan çözer). Karar bilgisini döndüren
   oturumlu uçlar başka kurumun teklifi için "bulunamadı" döner.
10. **Kayıt ve KVKK:** karar EventLog'a yazılır (teklif, sürüm, onay/red; ad soyad ve gerekçe yok). Ad soyad ve
    gerekçe kişisel/ticari veridir: uygulama loglarına, hata iletilerine ve EventLog'a yazılmaz; yalnız iç panelde ve
    o sürüme bağlı geçerli bağlantının müşteri sayfasında (Req 4) görünür. Ayrı bir saklama süresi yoktur: teklifle
    birlikte kurum silinene kadar kalır (ADR-0007 kurum silme yolu). Bağlantı ve özeti 0029'daki gibi hiçbir yere
    yazılmaz.
11. **Hız:** karar gönderimi < 2 sn'de sonuçlanır; müşteri sayfası 0029 Req 9 gibi < 2 sn'de açılır.

## User experience
- Flow (müşteri): bağlantı → teklif sayfası → "Kararınız" → "Onayla" / "Reddet" → form (ad soyad, okudum kutusu;
  redde isteğe bağlı gerekçe) → "Onayı gönder" / "Reddi gönder" → gönderiliyor → "Onayınız alındı" / "Reddiniz
  alındı". "Vazgeç" seçim adımına döner.
- Flow (iç): Teklif Hattı → listede "Müşteri onayladı/reddetti" → teklif paneli → "Müşteri kararı" → satış
  "Kazanıldı" / "Revize et" / "Kaybedildi" ile bugünkü akışlardan devam eder.
- States (müşteri sayfası): karar seçimi · onay formu · red formu · doğrulama hatası · gönderiliyor (düğmeler ve
  alanlar kilitli) · gönderme hatası ("Kararınız gönderilemedi. Tekrar deneyin.", girilen değerler korunur) ·
  onaylandı · reddedildi · karar zaten verilmiş · 0029 durumları (geçersiz, güncellendi, kapalı — karar bölümü yok).
- States (iç panel bölümü): karar bekleniyor · onaylandı · reddedildi (gerekçeli) · reddedildi (gerekçesiz) ·
  Görüntüleyici/Finans (bilgi görünür, yol gösterici metin yok).
- Design reference: Mockup: yayımlanmadı (insan kararı) · kaynak: docs/design/mockups/0030/index.html
  (sekmeler: `#panel-karar-bekleniyor`, `#panel-onaylandi`, `#panel-reddedildi`, `#panel-reddedildi-gerekcesiz`,
  `#panel-goruntuleyici`, `#musteri-karar`, `#musteri-onay-formu`, `#musteri-red-formu`, `#musteri-dogrulama-hata`,
  `#musteri-gonderiliyor`, `#musteri-gonderme-hata`, `#musteri-onaylandi`, `#musteri-reddedildi`,
  `#musteri-zaten-karar`, `#musteri-guncellendi`, `#musteri-kapali`, `#musteri-gecersiz`)
- Accessibility: tüm akış klavyeyle; alanlar etiketli, hatalı alan `aria-invalid` + ileti `aria-describedby`;
  gönderme hatası `role="alert"`, sonuç ve "zaten verilmiş" `role="status"`; gönderiliyor durumunda düğme
  `aria-busy`; odak forma açılınca ilk alana, sonuçta sonuç başlığına gider.
- Mobile: müşteri sayfası, form ve sonuç dahil, 390×844'te yatay kaydırmasız okunur ve kullanılır; iç panel masaüstü.

## Constraints & out of scope
- Sensitive area: kiracı izolasyonu (1: oturumsuz yazma ucu, kurum bağlantıdan çözülür; her yeni uç için "başka
  kurumun verisine erişilemez" testi), salt ekleme kayıtları (3: müşteri kararı yeni bir salt ekleme kaydıdır — üç
  katman koruma ve kurum silme kapısı, invariant 3 "Yeni bir salt ekleme kaydı aynı kapıyı almalıdır"), yetki ve
  roller (4), KVKK (6: ad soyad ve gerekçe).
- `docs/domain.md` güncellenir: ubiquitous language'a "Müşteri kararı" (`CustomerDecision`; onay · red; sürüm başına
  tek, salt ekleme; teklif durumu değildir); EventLog listesine müşteri kararı (ad ve gerekçe yok); invariant 3 ve
  hassas alan 3 listesine müşteri kararı.
- Hız sınırı yok (0029 ve B-14 ile aynı karar): yazma yalnız geçerli 256 bit bağlantıyla ve sürüm başına bir kez
  mümkün.
- Mockup Artifacts'a yayımlanmaz (0007'den beri insan kararı).
- Karne, teklif hattı toplamları ve kazanma oranı değişmez: müşteri kararı hiçbir hesaba girmez; kazanma oranı yalnız
  teklif durumundan gelir.
- Split: gerek yok — tek kullanıcı yeteneği (müşteri kararı) ve onun iç görünümü; kriter sayısı 10.
- Dışarıda: kararın teklif durumunu otomatik değiştirmesi; müşteri hesabı/girişi; e-posta, bildirim ya da karne/özet
  e-postasında karar; müşterinin revizyon talebi, yorum ya da yazışması; kararı geri alma/değiştirme; e-imza, kimlik
  doğrulama, IP/cihaz kaydı; kısmi onay (kalem bazında); kararın PDF'e eklenmesi; müşteri açılışının izlenmesi.

## Acceptance criteria
- [ ] AC-1 — Onay: geçerli bağlantıda GÖNDERİLDİ teklif için ad soyad ve okudum kutusuyla onay kaydedilir; bağlı
  sürüme yazılır; sayfa "Onayınız alındı" + tarih-saat, ad, sürümü gösterir; teklifin durumu, tutarı ve sürümleri
  değişmez; EventLog'a ad ve gerekçe olmadan olay düşer.
- [ ] AC-2 — Red: gerekçeli ve gerekçesiz red kaydedilir; sayfa "Reddiniz alındı" ve (varsa) gerekçeyi gösterir;
  teklif durumu değişmez; EventLog olayı ad ve gerekçe içermez.
- [ ] AC-3 — Doğrulama (sınırlar): boş ya da yalnız boşluk ad, 101 karakter ad, kontrol karakteri (satır sonu dahil)
  içeren ad, işaretsiz kutu, 501 karakter gerekçe
  reddedilir ve hiçbir şey yazılmaz (sunucuda da); 1 ve 100 karakter ad, 500 karakter gerekçe ve
  Türkçe harfli ad kabul edilir; yalnız boşluk gerekçe boş kaydedilir ve panelde "—" görünür; HTML
  içeren ad/gerekçe düz metin görünür.
- [ ] AC-4 — Tek karar: aynı sürüme ikinci karar (ardışık ve eşzamanlı iki istek) kabul edilmez, tek kayıt kalır;
  ikinci istekte sayfa "Bu teklif için karar zaten verilmiş." ve mevcut kararı gösterir; "Yeni bağlantı" sonrası yeni
  bağlantı aynı kararı gösterir, yeni karar alınmaz; kararla eşzamanlı bir durum geçişinde (revizyon, kapanış) önce
  tamamlanan geçerlidir ve durum önce değiştiyse karar yazılmaz.
- [ ] AC-5 — Durum kuralı: geçersiz (yok, süresi dolmuş, geri alınmış, yenilenmiş) bağlantıda, REVİZYONDA'ya geçmiş,
  yeni sürümü gönderilmiş ve kapanmış teklifte karar bölümü görünmez ve sunucu karar isteğini 0029'un iletisinin
  karşılığıyla reddeder, hiçbir şey yazmaz.
- [ ] AC-6 — Salt ekleme: müşteri kararı kaydı domain'de değiştirme metodu olmadan, kayıt anında koruyucuyla ve
  veritabanında UPDATE, DELETE, TRUNCATE'i reddeden tetikleyiciyle korunur; kurum silme yolu (ADR-0007) kurumun
  kararlarını siler, başka kurumunkine dokunmaz.
- [ ] AC-7 — İç görünüm: panelde "Müşteri kararı" bölümü karar bekleniyor / onaylandı / reddedildi (gerekçeli,
  gerekçesiz) durumlarını, kapanmış ve revize edilmiş teklifte geçmiş kararı gösterir; listede açık teklif için
  "Müşteri onayladı/reddetti" düz metni görünür, kapalıda görünmez; panel "Geçmiş"i kararı "Müşteri bağlantısı"
  aktörüyle, adsız gösterir; dört rol de görür, yol gösterici metni yalnız
  Sahip ve Satış görür.
- [ ] AC-8 — İzolasyon: bağlantı yalnız kendi kurumunun, kendi teklifinin bağlı sürümüne karar yazar; oturumsuz uç
  kurum, teklif ve sürüm kimliğini kabul etmez; karar bilgisini döndüren oturumlu uçlar başka kurumun teklifi için
  "bulunamadı" döner.
- [ ] AC-9 — KVKK ve loglar: ad soyad, gerekçe, bağlantı ve özeti uygulama loglarında, hata yanıtlarında ve
  EventLog'da yoktur.
- [ ] AC-10 — Arayüz durumları ve hız: User experience'taki her müşteri ve panel durumu mockup'la aynı anlamda
  görünür; hatalar ve sonuç duyurulur, gönderme hatasında girilen değerler korunur; müşteri sayfası form ve sonuç
  dahil 390×844'te yatay kaydırmasız; karar gönderimi < 2 sn.

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 0 |
| Fix rounds | 3 |
| Review findings: real / noise / deferred | 11 / 4 / 2 (review 1–4 + VERIFY 1–2; B-39, B-40 R-06 sınırı) |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 (henüz canlıda değil) |
