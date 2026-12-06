# Spec 0004 — Walking skeleton (giriş → kurum → boş karne)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0004-plan.md`
- Self-critique: done

## Intent
Ürünün ilk uçtan uca dilimi: bir kullanıcı e-posta ve parolasıyla girer, kendi kurumunun adını
uygulama kabuğunda görür ve karne ekranı boş haliyle açılır. Bu dilim iş özelliği taşımaz; amacı
arka uç, veritabanı ve ön yüzün birbirine bağlandığını, kiracı izolasyonunun ilk günden çalıştığını
ve doğrulama sözleşmesinin (`scripts/check`) gerçek adımlarla yeşil olduğunu kanıtlamaktır.
Başarı: tam doğrulama ve kalıntı testi bu makinede yeşil; A kurumunun kullanıcısı B kurumunun
hiçbir verisini göremez. Yapılmayan: kayıt, kullanıcı yönetimi, parola sıfırlama, iş ekranları,
gerçek karne verisi.

## Requirements
1. Kayıtlı bir kullanıcı e-posta ve parolasıyla giriş yapabilir; başarılı girişten sonra karne
   ekranına yönlenir.
2. Hatalı e-posta veya parola ile giriş yapılamaz; kullanıcıya hangi alanın yanlış olduğunu
   söylemeyen tek bir hata mesajı gösterilir. Sunucuya ulaşılamadığında ya da sunucu hata
   verdiğinde parola hatası değil, ayrı bir "giriş yapılamıyor" mesajı gösterilir.
3. Girişli kullanıcı uygulama kabuğunun üst çubuğunda kendi kurumunun adını ve kendi adını/rolünü
   görür.
4. Kullanıcının kurumu yalnız oturumundan belirlenir; istekte başka bir kurum belirtilse bile
   kullanıcı yalnız kendi kurumunun verisine erişir.
5. Oturumu olmayan ya da oturumunun süresi dolmuş biri kurum bilgisine erişemez; ön yüz onu giriş
   ekranına yönlendirir.
6. Karne ekranı, henüz veri olmadığında boş durumunu gösterir: dört kahraman kart "—" değeriyle ve
   "Henüz veri yok" açıklamasıyla.
7. Karne ve giriş ekranlarının yükleniyor ve hata durumları mockup'taki gibidir.
8. Karne ekranı telefonda (390×844) yatay kaymadan okunur: yan menü üst şeride döner, kahraman
   kartlar 2×2 dizilir.
9. Geliştirme ve test için iki örnek kurum ve her birinde bir kullanıcı vardır (uydurma veri).
   Örnek kullanıcıların parolaları repoda değil, geliştirici sırlarından ya da ortam
   değişkeninden gelir; testler kendi kullanıcılarını üretir.
10. Doğrulama sözleşmesi gerçek adımlarla çalışır: derleme, biçim/lint, birim, mimari, ön yüz
    bileşen testleri (hızlı profil) ve entegrasyon testleri (tam profil); iki profil de geride süreç
    ve veri bırakmaz.

## User experience
- Flow: giriş ekranı → e-posta + parola → "Giriş yap" → karne (boş) · oturumsuz erişim → giriş.
- States:
  - Giriş: form · hata ("E-posta ya da parola hatalı. Tekrar deneyin.") · sunucu hatası ("Şu an
    giriş yapılamıyor. Bağlantınızı kontrol edip tekrar deneyin.") · yükleniyor (alanlar ve düğme
    pasif, "Giriş yapılıyor…").
  - Karne: boş (dört kahraman kart "—", "Henüz veri yok") · yükleniyor (iskelet kartlar) · hata
    ("Karne yüklenemedi", "Yeniden dene").
  - Yetki yok: bu dilimde rol ayrımı yok; oturumsuz erişim giriş ekranına döner (Req 5).
- Design reference: Mockup: https://claude.ai/artifact/1jyWnoSch79yU4q3odkvAN · kaynak: docs/design/mockups/0004/index.html
- Accessibility: klavye ile tüm alanlar ve düğmeler sırayla; alan etiketleri bağlı; hata mesajı
  `role="alert"`; metin kontrastı ≥ 4.5:1 (tasarım sistemi).
- Google/Microsoft ile giriş düğmeleri bu dilimde **gösterilmez** (çalışmayan kontrol yok); kendi
  spec'inde gelir.

## Constraints & out of scope
- Sensitive area: Kiracı izolasyonu, Yetki ve roller (`docs/domain.md`, hassas alan 1 ve 4).
- Mimari, kurallar ve güvenlik: `docs/architecture.md`, `docs/conventions.md`, `docs/security.md`
  (nArchitecture uyarlaması ADR-0001, .NET 10, PostgreSQL 17, React 19).
- Kapsam dışı: çıkış (logout) düğmesi, yanıt süresi üzerinden kullanıcı tespiti (B-14), kayıt, kullanıcı/rol yönetimi, parola sıfırlama, Google/Microsoft girişi, giriş hız
  sınırı ve OTP (sonraki güvenlik spec'i), iş ekranları, Excel aktarımı, e-posta özeti, CI (remote yok).
- 0002'den taşınan kriter: paralel iki doğrulama çalıştırması (AC-10).

## Acceptance criteria
- [ ] AC-1 — Doğru e-posta ve parola ile giriş yapan kullanıcı karne ekranına gelir ve üst çubukta
  kendi kurumunun adını görür.
- [ ] AC-2 — Hatalı parola veya kayıtlı olmayan e-posta ile giriş reddedilir; iki durumda da aynı
  hata mesajı gösterilir ve oturum açılmaz.
- [ ] AC-3 — A kurumunun kullanıcısı kurum bilgisini istediğinde yalnız A'nın bilgisini alır; B'nin
  kimliği sorgu parametresi, başlık ya da gövdeyle verilse bile üç durumda da B'nin bilgisi dönmez.
- [ ] AC-4 — Oturumsuz ya da süresi dolmuş oturumla kurum bilgisi isteği reddedilir; ön yüz bu
  kullanıcıyı giriş ekranına yönlendirir.
- [ ] AC-5 — Karne boş durumu, yükleniyor ve hata durumları mockup'la (kontrol listesi) uyumludur.
- [ ] AC-6 — Giriş ekranının form, hata, sunucu hatası ve yükleniyor durumları mockup'la (kontrol
  listesi) uyumludur; ağ/sunucu hatasında parola hatası mesajı gösterilmez.
- [ ] AC-7 — 390×844'te karne sayfası yatay kaymaz; yan menü üst şerit, kahraman kartlar 2×2.
- [ ] AC-8 — Parolalar PBKDF2 ile saklanır; repoda gizli bilgi (connection string parolası, JWT
  anahtarı, örnek kullanıcı parolası) yoktur.
- [ ] AC-9 — `scripts/check` tam profilde yeşil; hızlı ve tam profil residue testi temiz; her
  profilin süresi en az 3 çalıştırmanın medyanıyla raporlanır.
- [ ] AC-10 — İki tam doğrulama aynı anda çalıştırıldığında ikisi de yeşildir ve residue testi temizdir.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed
- [ ] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 2 (A-3 giriş sunucu hatası durumu, A-5 mockup üst çubuğu) |
| Fix rounds | 3 |
| Review findings: real / noise / deferred | 13 / 2 / 1 (B-16) |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 (henüz yayında değil) |
