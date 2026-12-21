# Spec 0039 — Yenilemede ve süre dolumunda oturumun korunması

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0039-plan.md`
- Self-critique: done

## Intent
Kullanıcı — özellikle karneyi gün içinde açıp kapatan GM ve gün boyu çalışan Finans — bugün sayfayı yenilediğinde, bir
derin bağlantıyı (iş paneli, özet e-postasındaki "Karneyi aç") açtığında ya da 15 dakika geçtiğinde giriş ekranına
düşüyor: oturum yalnız bellekte tutuluyor ve yenileme token'ı yok (B-43). Bu spec, `docs/security.md`'nin tarif ettiği
oturumu gerçekleştirir: kısa ömürlü erişim token'ı bellekte kalır, her kullanımda yenilenen uzun ömürlü bir yenileme
token'ı `HttpOnly; Secure; SameSite=Strict` cookie'de durur; uygulama açılışta ve süre dolmadan oturumu sessizce
yeniler, girişten sonra kullanıcı istediği adrese döner. Başarı: bir iş günü tek giriş yeter; yenileme ve derin
bağlantılar çalışır; çalınmış bir yenileme token'ının yeniden kullanımı fark edilip o oturum kapatılır; rol değişikliği
ve erişim kapatma (spec 0024) yenilemede de geçerlidir. Bilinçli olarak yapılmayanlar: "beni hatırla", oturum/cihaz
listesi, "tüm cihazlardan çık", iki adımlı doğrulama, SSO.

## Requirements
1. **Token'lar.** Erişim token'ı (JWT, 15 dk) yanıt gövdesinde döner ve yalnız bellekte tutulur (localStorage ve
   sessionStorage'a yazılmaz). Yenileme token'ı en az 256 bit rastgele değerdir; yalnız `HttpOnly; Secure;
   SameSite=Strict` cookie'de, yalnız oturum uçlarının yoluna sınırlı olarak taşınır; yanıt gövdesinde ya da URL'de
   görünmez. Sunucu yalnız SHA-256 özetini saklar.
2. **Ömür.** Yenileme token'ı 12 saat kullanılmazsa geçersizdir; her durumda **girişten en çok 7 gün** sonra
   geçersizdir (zincir boyunca mutlak sınır taşınır). Süresi dolan oturumda kullanıcı yeniden girer.
3. **Giriş.** E-posta + parola girişi (spec 0004) erişim token'ını gövdede, yenileme token'ını cookie'de döndürür ve yeni
   bir oturum zinciri başlatır. Hatalı girişin davranışı ve iletileri değişmez.
4. **Sessiz yenileme.** İstemci şu anlarda yeniler: (a) uygulama açılışında — bellekte oturum yoksa; (b) erişim
   token'ının süresi dolmadan önce (dolumdan en geç 1 dk önce); (c) kimliği doğrulanmış bir uçtan gelen istek 401 aldığında
   bir kez yenileyip isteği bir kez tekrarlar — giriş, yenileme, çıkış ve oturumsuz uçlar (davet, müşteri bağlantısı ve
   benzerleri) bunun dışındadır (öz-eleştiri G4). Yenileme başarılıysa kullanıcı hiçbir şey fark etmez. Başarısızsa oturum düşer, giriş ekranı açılır ve
   "Oturumunuz sona erdi. Yeniden giriş yapın." görünür (spec 0024 iletisi). Açılışta yenileme sürerken uygulama
   "Oturum açılıyor…" gösterir; giriş ekranı ya da korunan ekran yanıp sönmez.
5. **Döndürme ve çalınma tespiti.** Her başarılı yenileme eski token'ı kullanılmış sayar ve yeni bir token verir (aynı
   zincir). Kullanılmış bir token yeniden gelirse: son 30 saniye içinde döndürülmüşse (aynı tarayıcının eşzamanlı
   sekmeleri) istek "geçersiz" sayılmadan **zincirin güncel durumuyla** yanıtlanır ve yeni token üretilmez; 30
   saniyeden eskiyse **zincirin tamamı iptal edilir** (çalınma belirtisi) ve istek reddedilir. Aynı tarayıcıdaki
   sekmeler yenilemeyi sırayla yapar (sekmeler arası kilit); bir sekmenin yenilediği oturum diğer sekmelerde de geçerli
   olur.
6. **Rol ve erişim (spec 0024).** Yenileme, kullanıcının güncel oturum sürümünü (`sv`) ve erişim durumunu denetler.
   Rolü değişmiş ya da erişimi kapatılmış kullanıcının yenilemesi reddedilir; rol değişikliği ya da erişim kapatma
   anında o kullanıcının bütün açık zincirleri iptal edilir. Yeni erişim token'ı her zaman güncel rol ve `sv` ile
   üretilir.
7. **Çıkış.** "Çıkış" sunucuda o zinciri iptal eder ve cookie'yi siler; ardından giriş ekranı "Çıkış yapıldı." gösterir.
   Sunucuya ulaşılamasa da istemci belleği ve oturumu temizler. Bir sekmede çıkış aynı tarayıcıdaki diğer sekmeleri de
   giriş ekranına düşürür (G5). Çıkıştan sonra geri tuşu ya da yenileme korunan ekranı
   açmaz.
8. **Derin bağlantı.** Oturumsuz kişi korunan bir adrese giderse girişten sonra o adrese döner (yol, sorgu ve fragment
   korunur). Yalnız uygulama içi ve `/` ile başlayan yollar kabul edilir; `//`, şema, başka alan ya da `/login`
   kendisi reddedilir ve kişi karneye gider.
9. **Kiracı ve yetki.** Yenileme ucu kurum ve kullanıcıyı yalnız token kaydından alır; istekte kurum ya da kullanıcı
   alanı yoktur. Kurum kimliği yeni erişim token'ına kayıttan yazılır. Kurum silindiğinde zincirler de silinir (ADR-0007).
10. **Hız sınırı ve CSRF.** Yenileme ve çıkış uçları giriş ucuyla aynı hız sınırına tabidir (`docs/security.md`). Bu uçlar
    yalnız POST kabul eder ve uygulamanın kendi kökünden gelmeyen (`Origin` uyuşmayan) isteği reddeder; cookie
    `SameSite=Strict`'tir. İzinli kök ortam yapılandırmasıdır (`Auth__AllowedOrigin`; geliştirmede
    `http://localhost:5173`); Development dışında tanımlı değilse uygulama başlamaz (G3).
11. **KVKK ve kayıt.** Zincir kaydı kullanıcı, kurum, zincir kimliği, token özeti, oluşturma, son kullanım, mutlak bitiş,
    döndürülme ve iptal zamanlarını tutar; IP, tarayıcı bilgisi ve e-posta tutulmaz. Token, özeti ve cookie değeri
    loglara, hata yanıtlarına ve olay kaydına yazılmaz. Giriş, yenileme ve çıkış olay kaydına (EventLog) yazılmaz;
    çalınma belirtisiyle zincir iptali yalnız kimliklerle uyarı olarak loglanır.

## User experience
- Flow: (a) Girişli kullanıcı sayfayı yeniler → kısa "Oturum açılıyor…" → aynı ekran. (b) 15 dk'yı aşan kullanım → fark
  edilmez. (c) Oturumsuz kişi `/is-ve-gelir-plani/isler/…` açar → giriş → aynı iş paneli. (d) "Çıkış" → giriş ekranı
  "Çıkış yapıldı.". (e) Süresi dolmuş, iptal edilmiş ya da çalınma belirtisi gösteren zincir → giriş ekranı "Oturumunuz
  sona erdi. Yeniden giriş yapın.".
- States: açılış (oturum açılıyor) · giriş (olağan, spec 0004/0026 görünümü değişmez) · giriş — oturum sona erdi · giriş —
  çıkış yapıldı.
- Design reference: Mockup: yayımlanmadı (insan kararı) · kaynak: docs/design/mockups/0039/index.html (bu taslağın
  commit'i). Sekmeler: `#acilis-oturum-aciliyor`, `#giris-oturum-sona-erdi`, `#giris-cikis-yapildi`. Olağan giriş:
  docs/design/mockups/0026/index.html#giris.
- Accessibility: açılış göstergesi `role="status"` + `aria-live="polite"` ve metin taşır; iletiler `role="status"`;
  odak giriş ekranında e-posta alanına gider; kontrast ≥ 4.5:1.

## Constraints & out of scope
- Sensitive area: Yetki ve roller, Kişisel veri (KVKK), Kiracı izolasyonu (`docs/domain.md`, hassas alan 4, 6, 1).
- `docs/security.md`'nin "Yenileme token'ı döndürülür (rotation), `HttpOnly; Secure; SameSite=Strict` cookie'de"
  kuralı bu spec'le gerçekleşir; "Giriş ve token yenileme uçlarında hız sınırı" yenileme ucunu kapsar.
- Geliştirme ortamında `Secure` cookie `http://localhost`'ta tarayıcılarca kabul edilir; başka bir HTTP adresinde
  çalışmaz (yalnız HTTPS ya da localhost).
- Bu spec `docs/domain.md`'yi (sözlük: "Oturum zinciri") ve `docs/security.md`'yi (ömür, tolerans, çalınma tespiti, CSRF)
  günceller.
- Mockup Artifacts'a yayımlanmaz; onaylı sürüm repodaki kaynağın commit'idir, ship galerisi yerel dosyadır
  (`docs/process.md` adım 2'den sapma; 0007'den beri insan kararı).
- Bağımlılık (G1): spec 0038 (PR #50) `App.tsx`, `router.ts`, `docs/security.md` ve ADR numaralarında bu spec'le kesişir;
  BUILD, PR #50 merge edilip `main` bu dala alındıktan sonra başlar.
- Karar kaydı (G2): döndürme, 30 sn tolerans, zincir iptali ve cookie kapsamı ADR-0014'e yazılır.
- Size: tek kullanıcı yeteneği (oturumun sürmesi), 11 gereksinim, 11 kabul kriteri.
- Kapsam dışı: "beni hatırla"; oturum/cihaz listesi ve "tüm cihazlardan çık"; Google/Microsoft girişi (v1'de yalnız
  e-posta + parola uygulanmış; geldiğinde aynı zinciri kullanır); iki adımlı doğrulama; davet kabulünden sonra otomatik
  giriş; mobil uygulama.

## Öz-eleştiri kararları (hilalnurtinas, 2026-12-21)
- **G1 — 0038'e bağımlılık:** BUILD, PR #50 merge edilip `main` alındıktan sonra başlar (Constraints).
- **G2 — ADR-0014:** yenileme token'ı tasarımı karar kaydına yazılır (Constraints).
- **G3 — İzinli kök:** `Auth__AllowedOrigin`, Development dışında zorunlu (Req 10).
- **G4 — 401 tekrarı:** yalnız kimliği doğrulanmış uçlarda (Req 4).
- **G5 — Çoklu sekmede çıkış:** bütün sekmeler girişe düşer (Req 7).

## Acceptance criteria
- [ ] AC-1 — Giriş erişim token'ını gövdede, yenileme token'ını yalnız `HttpOnly; Secure; SameSite=Strict` ve oturum
  yoluna sınırlı cookie'de döndürür; gövde, URL, localStorage ve sessionStorage'da yenileme token'ı yoktur; sunucuda
  yalnız SHA-256 özeti saklanır.
- [ ] AC-2 — Girişli kullanıcı sayfayı yenilediğinde ve bir derin adresi doğrudan açtığında (oturum varken) aynı ekran
  açılır; açılışta "Oturum açılıyor…" görünür, giriş ekranı görünmez.
- [ ] AC-3 — Erişim token'ı 15 dk'da dolar; istemci dolmadan yeniler ve 16. dakikadaki istek başarılıdır; 401 alan
  istek bir kez yenilenip bir kez tekrarlanır (sonsuz döngü yok); giriş ve oturumsuz uçların 401'i yenileme tetiklemez.
- [ ] AC-4 — Ömür sınırları: 11 sa 59 dk kullanılmamış token yenilenir, 12 sa 1 dk kullanılmamış reddedilir; sürekli
  kullanılan zincir girişten 7 gün sonra reddedilir.
- [ ] AC-5 — Döndürme: başarılı yenileme yeni token verir; eski token 30 sn içinde yeniden gelirse zincir iptal edilmez
  ve istek reddedilmez; 31. saniyede gelirse zincirin tamamı iptal edilir, istek ve zincirin güncel token'ı reddedilir,
  olay yalnız kimliklerle loglanır; iki sekmenin eşzamanlı yenilemesi kullanıcıyı oturumdan atmaz.
- [ ] AC-6 — Rol ve erişim: Sahip bir Satış kullanıcısının rolünü değiştirdiğinde ya da erişimini kapattığında o
  kullanıcının yenilemesi reddedilir ve giriş ekranı "Oturumunuz sona erdi." gösterir; yeni erişim token'ı her zaman
  güncel rol ve `sv` taşır.
- [ ] AC-7 — Çıkış: zincir sunucuda iptal edilir ve cookie silinir; aynı token'la yenileme reddedilir; giriş ekranı
  "Çıkış yapıldı." gösterir; geri tuşu korunan ekranı açmaz; sunucuya ulaşılamasa da istemci oturumu temizler; ikinci
  sekme de giriş ekranına düşer.
- [ ] AC-8 — Derin bağlantı: oturumsuz `/is-ve-gelir-plani/isler/<id>` → giriş → aynı adres (sorgu ve fragment dahil);
  `//kotu.example`, `https://kotu.example`, `/login` ve `javascript:` dönüş hedefi olarak reddedilir ve kişi karneye
  gider.
- [ ] AC-9 — Kiracı ve CSRF: yenileme yanıtındaki kurum ve kullanıcı yalnız kayıttan gelir (istek gövdesindeki kurum
  alanı yok sayılır); A kurumunun token'ı yalnız A için erişim token'ı üretir; GET ve yabancı `Origin` ile yenileme ve
  çıkış reddedilir; hız sınırı aşılınca 429; `Auth__AllowedOrigin` tanımsızken uygulama Development dışında başlamaz.
- [ ] AC-10 — KVKK: zincir kaydında IP, tarayıcı bilgisi ve e-posta sütunu yok; token, özeti ve cookie değeri hiçbir log
  satırında, hata yanıtında ve olay kaydında yok; kurum silinince zincirler silinir.
- [ ] AC-11 — Ekran durumları mockup 0039'daki sekmelerle aynı anlamdadır; olağan giriş ekranı 0026'daki gibi kalır;
  odak giriş ekranında e-posta alanındadır.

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
