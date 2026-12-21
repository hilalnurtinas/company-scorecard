# Security

> Bootstrap 2026-12-06. Her plan ve review'da ajanların uyduğu temel kurallar.

## Secrets
- Secrets never enter the repo, specs, prompts, or chat. `.env` is gitignored; provide `.env.example`.
- Agents never print secret values, even when debugging.
- Yerelde `dotnet user-secrets` (WebAPI), sunucuda ortam değişkenleri. `appsettings*.json` içinde
  connection string parolası, JWT imza anahtarı, OAuth secret, SMTP parolası yoktur.

## Input & output
- Her uç noktada FluentValidation; doğrulamadan geçmeyen istek handler'a ulaşmaz.
- **Excel içe aktarım** (hassas alan 5): en fazla 5 MB ve 10.000 satır; yalnız `.xlsx`
  (makrolu dosya reddedilir); `=`, `+`, `-`, `@` ile başlayan hücreler metin olarak işlenir
  (formül enjeksiyonu); tüm satırlar doğrulanmadan hiçbir şey yazılmaz (hep-ya-hiç); hata raporu
  satır/hücre adresiyle döner.
- Dışa aktarılan CSV/Excel hücrelerinde aynı formül önekleri kaçışlanır.
- `ProblemDetails` yanıtlarında stack trace, SQL, iç tip adı yok (`docs/conventions.md`).
- **KVKK:** kullanıcı e-postaları ve müşteri iletişim bilgileri kişisel veridir; Serilog'da
  maskelenir, loglara yazılmaz. Bir kurum silindiğinde tüm verisi silinebilir olmalı. Haftalık
  özet e-postası (spec 0038) yalnız kurumun etkin ve özeti açık kullanıcısına gider (varsayılan: yalnız Sahip);
  e-postada tek alıcı vardır. Gönderim kaydı ve loglar e-posta adresi, ad ve içerik tutmaz.
- **Haftalık özet kapatma bağlantısı** (spec 0038): saklanmayan HMAC-SHA256 token (kullanıcı, kurum, verilme zamanı;
  anahtar `WeeklySummary__TokenKey` ortamdan, yoksa uygulama başlamaz), 30 gün, sabit zamanlı karşılaştırma; adreste
  fragment'tadır (`/ozet-kapat#…`). Açmak tercihi değiştirmez, yalnız POST kapatır; yalnız özet tercihini kapatabilir.
- **Teklif PDF'i** (spec 0027, ADR-0009): belge sistem dışına çıkar; müşterinin iletişim bilgileri ve sorumlu
  kullanıcının adı/e-postası belgeye yazılmaz. Belge üretimi loglamaz; unvan, konu, not ve tutar log ve hata
  iletisine girmez. Belge saklanmaz, her indirmede kiracı filtresi altında yeniden üretilir.
- **Müşteri teklif bağlantısı** (spec 0029, ADR-0010): en az 256 bit rastgele; sunucuda yalnız SHA-256 özeti; 30 gün;
  adresin `#` kısmında taşınır ve istek gövdesinde gönderilir (erişim logu ve `Referer` görmez); bağlantı ve içerik
  loglanmaz. Oturumsuz uçlar salt okunurdur (tek istisna müşteri kararı, aşağıda); kurum yalnız bağlantı özetinden, içerik kurumun filtreli bağlamıyla
  okunur. Müşteri sayfası iletişim bilgisi, sorumlu, durum göstermez; açılış kaydedilmez.
- **Müşteri kararı** (spec 0030, ADR-0010 güncellemesi): tek oturumsuz yazma. Kurum yine yalnız bağlantı özetinden
  bulunur; yazma bağlantının kurumuna bağlı ayrı bağlamla, kiracı filtresi altında yapılır. Ad soyad ve gerekçe
  kişisel/ticari veridir: yalnız karar kaydında durur; EventLog'a, uygulama loglarına ve hata iletilerine yazılmaz;
  yalnız iç panelde ve o sürümün geçerli bağlantısının müşteri sayfasında görünür. Kayıt salt eklemedir; kurum
  silinene kadar kalır (ADR-0007).
- Web: HTTPS zorunlu + HSTS; CSP; CORS yalnız kendi önyüz kökenine açık.

## AuthN / AuthZ
- Giriş: e-posta + parola, Google, Microsoft (nArchitecture altyapısı). SSO v2.
- Parola hash'i: ASP.NET Core Identity `PasswordHasher` (PBKDF2) — ADR-0001.
- Erişim token'ı JWT, 15 dk, yalnız bellekte. Yenileme token'ı (spec 0039, ADR-0014) 256 bit rastgele, döndürülür
  (rotation), yalnız `HttpOnly; Secure; SameSite=Strict; Path=/api/auth` cookie'de; sunucuda yalnız SHA-256 özeti;
  12 sa hareketsizlik, girişten en çok 7 gün. Bir önceki token 30 sn içinde yeniden gelirse tolerans (yeni token yok),
  sonra gelirse zincirin tamamı iptal (çalınma belirtisi). Yenileme `sv` ve erişimi denetler; rol değişikliği ve
  erişim kapatma açık zincirleri iptal eder. `refresh`/`logout` yalnız POST ve `Origin` = `Auth__AllowedOrigin`
  (Development dışında zorunlu). localStorage ve sessionStorage'a token yazılmaz.
- **Oturum sürümü** (spec 0024): token kullanıcının oturum sürümünü (`sv`) taşır; kimliği doğrulanmış her istekte
  güncel sürüm ve erişim birincil anahtarla okunur. Rol değişince ya da erişim kapanınca sürüm artar ve eski token
  401 `auth.session_expired` alır — rol düşürme token süresini beklemez. Erişimi kapalı kullanıcının girişi yanlış
  parolayla aynı iletiyi alır.
- **Kullanıcı daveti** (spec 0024, ADR-0008): tek kullanımlık bağlantı 256 bit rastgele, 7 gün; sunucuda yalnız
  SHA-256 özeti. Bağlantı yalnız oluşturma/yenileme yanıtında görünür, adreste fragment'tadır (`/davet#…`, sunucuya
  gitmez) ve uçlara gövdeyle gelir (yol ve sorgu loglanır). Kabul yazımı davetin kurumuna bağlı bağlamla yapılır.
  Sahip kendi rolünü ve erişimini değiştiremez; kurumda en az bir etkin sahip kalır (eşzamanlı yarış kurumun sahip
  sürümüyle yakalanır).
- Giriş ve token yenileme uçlarında hız sınırı (rate limit). E-posta OTP ile iki adımlı doğrulama
  isteğe bağlı.
- **Varsayılan reddet:** her komut/sorgu `ISecuredRequest` ile rol bildirir; bildirmeyen yalnız
  açıkça anonim işaretlenmiş uçlardır (giriş, kayıt). Rol kontrolü sunucuda; önyüzde gizlemek
  yetki değildir.
- Roller: sahip (her şey + hedef + kullanıcı yönetimi) · satış (müşteri, teklif) · finans (iş,
  gelir planı, tahsilat, gider) · görüntüleyici (yalnız okuma; her yazma 403).
- NArchitecture `AuthorizationBehavior` `Admin` rolüne her isteği açar (rol listesine bakmaz): bu
  adla (büyük/küçük harf fark etmez) bir rol ADR olmadan eklenemez; birim testler rol adlarını ve
  token'ı denetler.
- **Kiracı izolasyonu** (hassas alan 1): kurum kimliği yalnız JWT claim'inden; istekteki kurum
  kimliği yok sayılır; `IgnoreQueryFilters()` ve ham SQL yalnız ADR ile (girişte ADR-0006, davet kabulünde
  ADR-0008, müşteri teklif bağlantısında ADR-0010, zamanlanmış sistem eyleminin kurum dizininde ADR-0012, yenileme token'ı kaydında ADR-0014; mimari test
  beş dosyayı sabitler). Her uç nokta için
  kurumlar arası erişim testi zorunlu (`docs/testing.md`).

## Dependencies
- Yeni paket plan aşamasında gerekçelendirilir: amaç, lisans, bakım durumu (son sürüm/commit),
  bilinen zafiyet. Plan onayı paket onayıdır.
- **Ticari lisanslı sürüm eklenmez.** MediatR ve AutoMapper eklenmez (ADR-0005); FluentAssertions
  yerine Shouldly. Bunlardan birini değiştirmek ADR ister.
- Bilinen zafiyeti olan paket bırakılmaz: `dotnet list package --vulnerable --include-transitive`
  ve `pnpm audit --prod` tam profilde `scripts/check` içinde çalışır.
- Paket sürümleri merkezi ve sabit (`Directory.Packages.props`, `pnpm-lock.yaml`).

## Review lens
Security is a mandatory dimension of every independent review (see `prompts/review.md`), not a
separate afterthought phase.
