# Spec 0024 — Kullanıcı yönetimi

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0024-plan.md`
- Self-critique: done
- Source: `docs/security.md` AuthN / AuthZ ("sahip … + kullanıcı yönetimi"), `docs/domain.md` Kullanıcı / Rol (sabit
  dört rol), spec 0004 kapsam dışı listesi (kullanıcı/rol yönetimi); hassas alan 1, 3, 6
- Design: Mockup: yayımlanmadı (insan kararı) · kaynak: docs/design/mockups/0024/index.html (bu taslağın commit'i)

## Intent
Bugün bir kurumda yalnız tohumla açılmış sahip vardır; satış ve finans çalışanları sisteme giremez. Şirket sahibi
Ayarlar ekranından ekibini kendisi yönetebilsin: yeni kişiyi rolüyle davet etsin, rolünü değiştirsin, ayrılan
kişinin erişimini kapatsın. Değişiklik hemen etkili olsun: rolü düşürülen ya da erişimi kapatılan kişi eski
token'ıyla bir dakika bile yazamamalı.

E-posta altyapısı henüz yok (haftalık özet spec'iyle gelir). Bu yüzden davet, sahibin kopyalayıp kişiye kendi
kanalından ilettiği **tek kullanımlık bir bağlantıdır**; kişi bağlantıyı açıp parolasını belirler ve girer.

Başarı ölçütleri:
- Sahip bir satış çalışanını iki dakikada davet eder; çalışan bağlantıyla parolasını belirleyip girer ve Teklif
  Hattı'nda çalışır.
- Erişimi kapatılan ya da rolü düşürülen kişinin bir sonraki isteği reddedilir (token süresini beklemeden).
- Kurumda her an en az bir etkin sahip vardır.

Bilinçli olarak yapılmayanlar: davet e-postası (e-posta altyapısıyla), parola sıfırlama ve parola değiştirme
(ayrı spec), Google/Microsoft ile giriş (ayrı spec), kullanıcıyı kalıcı silme (geçmiş kayıtlar ona bağlı), iki
adımlı doğrulama, kurum adını değiştirme, sorumlu teklifleri başkasına devretme.

## Requirements
1. **Giriş noktası:** kenar çubuğundaki "Ayarlar" etkinleşir ve `/ayarlar/kullanicilar` ekranını açar. Ekranı yalnız
   Sahip görür; diğer roller Ayarlar'ı pasif görür ve sunucu bu rollerin kullanıcı yönetimi isteklerini reddeder
   (403). Kullanıcı yönetimi uçları kurum kimliğini yalnız token'dan alır.
2. **Liste:** kurumun kullanıcıları ve bekleyen davetler tek tabloda: Ad, E-posta, Rol, Durum (Etkin · Davet
   bekliyor · Erişim kapalı) — onaylı mockup'taki dört sütun (plan A-3). Sıra: etkinler, bekleyen davetler, erişimi kapalılar; her grupta ada göre.
   Oturumdaki kişi "(siz)" ile işaretlenir.
3. **Davet:** "Kullanıcı davet et" sağ panelde Ad (1–200), E-posta, Rol (Sahip · Satış · Finans · Görüntüleyici)
   ister. Kayıtta sistem tek kullanımlık bir davet bağlantısı üretir ve panel bunu "Bağlantıyı kopyala" ile
   gösterir; bağlantı yalnız bu yanıtta görünür (sunucu bağlantının yalnız özetini saklar). Bağlantı 7 gün
   geçerlidir.
   - E-posta biçimi geçersizse: "Geçerli bir e-posta yazın."
   - E-posta sistemde bir kullanıcıya ya da bekleyen bir davete aitse: "Bu e-posta kullanılamıyor." (hangi
     kurumda olduğu söylenmez).
4. **Daveti kabul:** `/davet/<bağlantı>` oturumsuz açılır; kurum adı, davet edilen ad ve e-posta görünür; kişi
   parolasını iki kez yazar (en az 12 karakter, en çok 128). Kabulde kullanıcı davetteki rolle oluşur, bağlantı
   tükenir ve kişi giriş yapmış olarak Karne'ye gelir. Süresi dolmuş, geri alınmış ya da kullanılmış bağlantı:
   "Bu davet bağlantısı geçerli değil. Davet edenden yeni bağlantı isteyin." (hangisi olduğu söylenmez).
5. **Daveti yönetme:** bekleyen davet için "Yeni bağlantı" (eskisi geçersizleşir, süre yeniden 7 gün) ve "Daveti
   geri al".
6. **Rol değiştirme:** etkin kullanıcının satırında rol seçilir ve kaydedilir; değişiklik o kişinin bir sonraki
   isteğinde etkilidir (Req 8).
7. **Erişimi kapatma / açma:** "Erişimi kapat" onay ister ("<Ad> artık giriş yapamaz. Kayıtları ve geçmişi
   korunur."); kişi giriş yapamaz, sorumlu seçiminde görünmez, mevcut kayıtlarda adı görünmeye devam eder.
   "Erişimi aç" kişiyi önceki rolüyle geri getirir.
8. **Hemen etki:** her kimliği doğrulanmış istek, token'ın taşıdığı oturum sürümünü kullanıcının güncel sürümüyle
   karşılaştırır; rol değiştiğinde ya da erişim kapandığında sürüm artar ve eski token'la gelen istek 401 alır
   ("Oturumunuz sona erdi. Yeniden giriş yapın."). Önyüz kişiyi giriş ekranına götürür.
9. **Sahip koruması:** kurumda her an en az bir etkin sahip kalır. Sahip kendi rolünü değiştiremez ve kendi
   erişimini kapatamaz ("Kendi rolünüzü ya da erişiminizi değiştiremezsiniz; başka bir sahip değiştirebilir.").
   Son etkin sahibin rolünü düşüren ya da erişimini kapatan istek reddedilir.
10. **Olay kaydı:** kullanıcı davet edildi, davet yenilendi, davet geri alındı, davet kabul edildi, rol değişti
    (eski → yeni), erişim kapatıldı, erişim açıldı. Olaylar kullanıcı kimliği taşır; e-posta, ad ve bağlantı
    yazılmaz (KVKK).
11. **İyimser kilit:** iki sahip aynı kullanıcıyı aynı anda değiştirirse ikinci kayıt "Bu kullanıcı başka biri
    tarafından değiştirildi. Liste yenilendi." ile reddedilir.

## Business rules
- Roller sabit dört değerdir (`docs/domain.md`); yeni rol eklenmez.
- E-posta sistem genelinde tektir (ADR-0006); bekleyen davetler de sayılır.
- Davet bağlantısı en az 256 bit rastgele değerdir; sunucuda yalnız SHA-256 özeti saklanır; bağlantı loglanmaz.
- Erişimi kapalı kullanıcı giriş yapamaz; giriş iletisi yanlış parolayla aynıdır (hesap varlığı sızdırılmaz).

## User experience
- Flow: Ayarlar → Kullanıcılar listesi → "Kullanıcı davet et" → panel (Ad, E-posta, Rol) → "Davet et" → panelde
  bağlantı + "Bağlantıyı kopyala" + "Bağlantı yalnız şimdi görünür; 7 gün geçerlidir." Satır seçilince panel: rol
  seçimi + "Kaydet", "Erişimi kapat"/"Erişimi aç"; bekleyen davette "Yeni bağlantı", "Daveti geri al".
- Davet sayfası: kurum adı, "<Ad>, Şirket Karnesi'ne davet edildiniz", e-posta (salt okunur), Parola, Parola
  (tekrar), "Hesabı oluştur".
- States: liste (yükleniyor · hata · dolu · yalnız siz) · davet paneli (boş · doğrulama hatası · kaydediliyor ·
  bağlantı hazır · e-posta kullanılamıyor) · kullanıcı paneli (etkin · kendiniz · son sahip · erişim kapalı ·
  çakışma) · bekleyen davet paneli · davet sayfası (form · hata · geçersiz bağlantı · gönderiliyor) · rol dışı
  (Ayarlar pasif) · oturum sona erdi (giriş ekranında ileti).
- Design: docs/design/mockups/0024/index.html (1440×900, 390×844).

## Constraints
- Kullanıcı tablosuna yalnız Organizations / Identity modülü yazar.
- Parola hash'i mevcut `PasswordHasher` (ADR-0001); yeni paket yok.
- Hız: oturum sürümü denetimi isteğe en çok bir birincil anahtar sorgusu ekler; liste ≤ 10 kullanıcı için anlık.

## Öz-eleştiri kararları (hilalnurtinas, önceden onay, 2026-12-12)
- **Davet bağlantısı, e-posta değil:** e-posta altyapısı yok; sahip bağlantıyı kendi kanalından iletir. E-posta
  altyapısı geldiğinde (haftalık özet) davet e-postası ek olarak gelir. Bağlantı yalnız oluşturma yanıtında görünür,
  sunucuda özeti tutulur (sızan bir veritabanı yedeği bağlantı vermez).
- **Hemen etki için oturum sürümü:** 15 dakikalık token'ı beklemek rol düşürmede kabul edilemez (spec 0022'de
  aktarımda güncel rol denetimi bu yüzden eklendi). Kullanıcıya sürüm sayacı; token taşır; her istekte bir
  birincil anahtar sorgusu (≤ 10 kullanıcı, ihmal edilebilir). Alternatif (kısa token + yenileme) parola
  akışlarıyla ayrı spec.
- **Silme yok, erişimi kapatma var:** olaylar, teklif sorumluları ve geri almalar kullanıcıya bağlı; kalıcı silme
  kurum silme yolunda (B-19) ele alınır.
- **Kendini değiştirme yasak:** son sahip korumasının en basit, kilitlenmeyi önleyen biçimi; ikinci sahip
  gerektiğinde değiştirir.
- **"Bu e-posta kullanılamıyor."** başka kurumdaki hesabı ima eder ama hangi kurum olduğunu söylemez; e-posta
  sistem genelinde tek olduğu için (ADR-0006) tamamen gizlemek mümkün değil — bilinçli kabul.
- **Parola en az 12 karakter**, karmaşıklık kuralı yok (NIST 800-63B); sızmış parola listesi denetimi kapsam dışı.
- Mockup Artifacts'a yayımlanmaz (0007'den beri insan kararı).

## Acceptance criteria
- [ ] AC-1 — Davet: Sahip ad, e-posta ve rolle davet eder; yanıt bağlantıyı bir kez verir, veritabanında yalnız
  özeti vardır; liste "Davet bekliyor" gösterir; geçersiz e-posta ve kullanılmış e-posta (başka kurumdaki dahil)
  doğru iletiyle reddedilir.
- [ ] AC-2 — Kabul: bağlantı oturumsuz açılır, kurum ve ad görünür; 12 karakterden kısa ya da eşleşmeyen parola
  reddedilir; kabulde kullanıcı davetteki rolle oluşur, giriş yapmış olarak döner ve bağlantı ikinci kez
  kullanılamaz; süresi dolmuş, geri alınmış ve yenilenmiş (eski) bağlantı aynı iletiyle reddedilir.
- [ ] AC-3 — Rol: Sahip bir Satış kullanıcısını Finans yapar; o kişinin eski token'ıyla gelen bir sonraki istek 401
  alır; yeni girişte Finans yetkileriyle çalışır.
- [ ] AC-4 — Erişimi kapatma/açma: kapalı kullanıcının eski token'ı 401 alır, girişi "E-posta ya da parola hatalı."
  ile reddedilir, sorumlu listesinde görünmez, mevcut teklifinde adı görünür; açıldığında aynı rolle girer.
- [ ] AC-5 — Sahip koruması: kendi rolünü ya da erişimini değiştirme reddedilir; iki sahipten biri diğerini
  düşürebilir; son etkin sahibi düşürmek/kapatmak reddedilir (eşzamanlı iki istekte de en az bir sahip kalır).
- [ ] AC-6 — Yetki ve izolasyon: Satış, Finans, Görüntüleyici ve oturumsuz istekler kullanıcı yönetimi uçlarında
  403/401; başka kurumun kullanıcısı ya da daveti kimlikle değiştirilemez (404) ve listede görünmez.
- [ ] AC-7 — Olay kaydı ve KVKK: Req 10'daki her işlem bir olay yazar; olaylarda, loglarda ve hata iletilerinde
  e-posta, ad, parola ve bağlantı geçmez.
- [ ] AC-8 — Çakışma: aynı kullanıcıya eski sürümle gelen ikinci değişiklik 409 ve ileti alır.
- [ ] AC-9 — Ekran mockup'la aynı anlamda (1440×900 ve 390×844; `docs/process.md` yapısal kontrol listesi): liste,
  paneller ve davet sayfasının tüm durumları; oturum sona erdi iletisi.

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
