# ADR 0012 — Zamanlanmış sistem eylemi ve kurum başına sistem kiracı kapsamı

- Status: Accepted (hilalnurtinas, plan 0038 onayıyla, 2026-12-19)
- Date: 2026-12-19

## Context
Spec 0038 haftalık karne özetini her pazartesi 08:00'de (kurum saati) gönderir. Gönderimi bir kullanıcı isteği
tetiklemez: oturum, dolayısıyla JWT'den gelen bir kurum yoktur (yasak 6). Projede zamanlanmış iş altyapısı yoktur
(ADR-0011 bunu "Revisit triggers" altında not etti). Kiracı filtresi (`ScorecardDbContext`) kurum kimliğini
`ITenantContext`'ten okur; kurum tablosu da filtrelidir, yani hangi kurumların var olduğunu oturumsuz bilmek
kurumlar arası bir okumadır. ADR-0006, 0008 ve 0010 her kurumlar arası aramanın yeni ADR istediğini söyler.

## Decision
1. **Zamanlayıcı:** WebAPI sürecinde tek bir `BackgroundService` (`WeeklySummaryScheduler`) dakikada bir
   Notifications'ın `RunWeeklySummaries(now)` sistem komutunu çalıştırır. Saat `TimeProvider`'dan gelir; testte
   zamanlayıcı kapalıdır ve komut doğrudan çağrılır. Birden çok süreçte çalışma, gönderim kaydının benzersiz
   anahtarıyla güvenlidir (spec 0038 Req 12).
2. **Dördüncü dar filtre istisnası:** Persistence'ta **tek dosyada, tek çağrıyla** `IOrganizationDirectory`
   (`OrganizationDirectory.cs`) `IgnoreQueryFilters()` ile yalnız kurum kimliği ve saat dilimini listeler; ad,
   kullanıcı ya da iş verisi döndürmez. Mimari test izinli dosyaları ve çağrı sayılarını sabitler.
3. **Sistem kiracı kapsamı:** Her kurum için yeni bir DI kapsamı açılır; `ISystemTenantScope` o kapsamda
   `ITenantContext`'i yalnız o kuruma (kullanıcısız) bağlar. Kapsam içindeki bütün okumalar ve yazmalar (karne,
   alıcılar, tercih, gönderim kaydı, ADR-0011 uzatması) normal kiracı filtresi altındadır. HTTP isteklerinde
   `ITenantContext` değişmeden JWT'den gelir; sistem kapsamı HTTP isteğinde açılamaz.

## Consequences
- Oturumsuz bir eylem kurum verisini yalnız o kurumun filtresi altında görür; kurumlar arası okuma tek, sayılı ve
  dar bir dosyadadır. Review bu dosyayı her turda işaretler.
- Uygulama süreci kapalıyken zamanlanmış iş çalışmaz; spec 0038 bunu 12:00'ye kadar telafi penceresiyle sınırlar.
- Dakikalık tetik her kurum için ucuz bir "bu saatte yapılacak iş var mı" kontrolüdür (hedef: ≤ birkaç yüz kurum).
- Gelecekteki zamanlanmış işler aynı kapsamı ve zamanlayıcı desenini kullanır; ADR-0011 bu ADR'le birlikte
  okunur (uzatma okumada kalır, özet önce kurum için uzatmayı tetikler).
- Kurum saat dilimi (`organizations.time_zone_id`) bugün yalnız özetin haftasını ve gönderim penceresini belirler;
  karne ve süresiz plan uzatması (ADR-0011) `OrganizationClock` ile İstanbul saatini kullanır. Yerel pazartesi
  08:00'in İstanbul'da başka bir tarihe düştüğü bir dilimde özetteki "bu ay" ve gecikme günleri karneden ayrışabilir.
  v1'de erişilemez (saat dilimini değiştiren arayüz yok, bütün kurumlar İstanbul); saat dilimi yapılandırılabilir
  olduğunda karne ve uzatma da `organizations.time_zone_id`'ye taşınır (review 0038 L-2).
- Gönderim en az bir kez (at-least-once) garantisidir, tam bir kez değil: SMTP ile veritabanı aynı transaction'ı
  paylaşmaz. E-posta gittikten sonra sonucun kaydı yazılamazsa hata yalnız kurum, kullanıcı kimliği, deneme ve hata
  türüyle loglanır ve kalan alıcılara devam edilir; süreç gönderim ile kayıt arasında ölürse ya da kayıt yazılamazsa
  kayıt "gönderiliyor"da kalır ve 15 dakika sonra (`StaleSendingAfter`) yeniden alınınca aynı kişiye ikinci bir
  e-posta gidebilir (review 0038 L-3).

## Alternatives considered
- **Tek kapsamda `IgnoreQueryFilters` ile toplu okuma:** her sorgu istisna olur; kiracı sızıntısı riski sorgu
  sayısıyla büyür. Reddedildi.
- **Harici zamanlayıcı (cron + HTTP çağrısı, Hangfire/Quartz):** yeni işletim bileşeni ya da paket; tetik ucu için
  ayrı kimlik doğrulama gerekir. Hedef ölçekte gereksiz. Reddedildi.
- **Kurum başına ayrı `DbContext` (0029'daki `SharedQuoteReader` gibi) elle açmak:** karne okuma modeli DI ile
  gelir; elle kurulan bağlam okuma modelinin ikinci bir kopyasını gerektirirdi. Reddedildi.

## Revisit triggers
- Kurum sayısının dakikalık tetiği pahalı kılması (ölçülmüş).
- Birden çok zamanlanmış işin ortak bir kuyruk/kayıt ihtiyacı.
- Çok süreçli dağıtımda kayıt anahtarının yetmediği bir yarış.
