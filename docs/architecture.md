# Architecture

> Bootstrap 2026-12-06. Kararlaştırılan mimari — hedef değil, kural. Ajanlar plan yapmadan önce okur.

## System overview
Şirket Karnesi, çok kiracılı bir SaaS olarak tek bir **modüler monolit** backend (.NET 10,
ASP.NET Core Web API) ve ayrı bir **React 19 SPA** önyüzden oluşur; veri PostgreSQL 17'dedir.
Backend, **nArchitecture'ın Clean Architecture katmanlarının uyarlamasıdır** (Domain ·
Application · Persistence · Infrastructure · WebAPI; CQRS/Mediator (`NArchitecture.Core.Mediator`, ADR-0005), `*BusinessRules`,
`ISecuredRequest`) — .NET 10, Npgsql, çok kiracılılık ve PBKDF2 sapmalarıyla:
[ADR-0001](decisions/0001-narchitecture-uyarlamasi.md). Monolit: hedef segment (kurum başına ≤10
kullanıcı) ayrı servislerin işletim maliyetini taşımaz.

```
Domain  ←  Application  ←  Persistence      (EF Core 10 + Npgsql)
                        ←  Infrastructure   (mail, Excel, PDF, saat, …)
                        ←  WebAPI           (birleştirme kökü, HTTP)
web/ (React SPA)  ──HTTP + OpenAPI──>  WebAPI
```

Yerleşim: backend `src/` (katman başına bir proje), testler `tests/`, önyüz `web/`.
Her alan modülü `Application/Features/<Modül>/` altında komutlar, sorgular, `*BusinessRules`
ve doğrulayıcılarla durur.

## Modules / components and ownership

| Module | Single responsibility | Owns |
|---|---|---|
| Organizations / Identity | Kurum, kullanıcı, rol, giriş (e-posta+parola, Google, Microsoft), token; kullanıcı yönetimi (davet bağlantısı, rol, erişimi kapatma; spec 0024) ve oturum sürümü (her istekte güncel rol/erişim) | Organization, User, UserInvitation, rol atamaları |
| Customers | Hafif müşteri kartı | Customer |
| Quotes | Teklif, revizyon zinciri, durum geçişleri, kayıp nedeni; sürüm başına teklif PDF'i (saklanmaz, çizim `IQuoteDocumentRenderer` ile Infrastructure'da; spec 0027, ADR-0009); müşteri teklif bağlantısı ve oturumsuz salt okunur teklif sayfası (spec 0029, ADR-0010); müşteri onayı/reddi — sürüm başına tek, salt ekleme karar, tek oturumsuz yazma (spec 0030) | Quote, QuoteRevision, QuoteShareLink, CustomerDecision |
| Jobs | İş, dağıtım şablonları, gelir planı satırları; iş durum geçişleri (tamamla, iptal et; spec 0031) | Job (kapanış bilgisi, iptal gerekçesi dahil), RevenueLine (plan); `jobs` ve `revenue_lines` tetikleyicileri: kapalı işin satırı ve kapalı iş değişmez, tahsil bekleyen iş tamamlanamaz (veritabanı kilidi; spec 0031 plan R2) |
| Collections | Tahsilat işaretleme, kısmi tahsilatta satırı bölme; gelir planı listesi, özet ve gerçekleşme okumaları | RevenueLine tahsilat alanları ve bölmeden doğan kalan satır (`IRevenueLineRepository`; spec 0012); tahsilatı geri alma ve `CollectionReversal` geri alma kaydı (spec 0013) |
| Expenses | Gider, kurum tanımlı gider kategorileri, aylık tekrar kuralı ve tekrarlı gider önerisi (öneri saklanmaz, hesaplanır; spec 0019) | `ExpenseCategory`, `Expense`, `ExpenseRecurrence` (kural), `ExpenseRecurrenceSkip` (atlanan ay) |
| Targets | Aylık hedef, roll-up, hedef tarihçesi; hedef ekranı için gerçekleşmeyi Collections verisinden **okur** (spec 0015) | `Target` (ay ve elle çeyrek hedefi), `TargetChange` (hedef tarihçesi) |
| Scorecard | **Salt okunur** karne ve projeksiyon sorguları; yalnız `IScorecardReadModel` üzerinden okur, kart tanımları sahibi modülün okumasına devredilir (spec 0016) | Hiçbir şey (görünüm) |
| Import | Excel'den müşteri, açık teklif, gider aktarımı. Durumsuz: önizleme ve aktarım aynı dosyayla iki istek, sunucu dosyayı saklamaz ve aktarımda yeniden doğrular; `.xlsx` okuma `ISpreadsheetReader` ile Infrastructure'da (spec 0021). Yazma sahibi modülün komutuyla (müşteriler: `CreateCustomersCommand`; açık teklifler: `CreateSentQuotesCommand`, spec 0022; giderler: `CreateExpensesCommand`, spec 0023). Başlık eşleme, dosya okuma iskeleti, hücre okuma (`ImportCells`), çok parçalı okuma ve önyüz paneli aktarımlarda ortaktır | Hiçbir şey (aktarım olayı EventLog'da) |
| Notifications | Haftalık karne e-posta özeti (spec 0038): zamanlayıcı (`WeeklySummaryScheduler`, ADR-0012), içerik karne okuma modelinden (`IScorecardReadModel`; ayrı hesap yok), gönderim `IEmailSender` ile Infrastructure'da (MailKit, ADR-0013), oturumsuz kapatma bağlantısı (HMAC token, saklanmaz) | `WeeklySummaryPreference` (kullanıcı tercihi), `WeeklySummaryDispatch` (gönderim kaydı: kurum, hafta, kullanıcı kimliği, deneme, sonuç — adres ve içerik yok) |
| (çapraz) EventLog | Salt ekleme olay kaydı | EventLog |

## Communication rules
- HTTP isteği → Controller → **Mediator** komut/sorgu → handler → repository/DbContext.
- Bir modül başka modülün verisini **okuyabilir** (sorgu), ama **yazmaz**. Zincir adımları
  sahibi olan modülün komutuyla yürür: teklif kazanılınca Quotes, Jobs'taki
  `CreateJobFromQuote` komutunu gönderir; satırları Jobs yazar.
- Aynı istek içindeki zincir adımları tek transaction'dadır (hep-ya-hiç): zinciri başlatan handler
  adımları Application'daki `IChainTransaction` içinde yürütür; içteki repository'ler açık
  transaction'a katılır, kendi transaction'larını açmaz (spec 0011, plan R2).
- EventLog'a yazma, durumu değiştiren handler'ın kendi transaction'ı içinde yapılır.
- Süresiz planın kayan ufku (spec 0033, ADR-0011): Jobs modülüne ait bir Mediator pipeline davranışı,
  oturumlu her istekte yetkilendirmeden sonra ve handler'dan önce Jobs'un `ExtendOpenEndedPlans` komutunu
  oturumun kurumu için gönderir; komut kendi transaction'ında uzatır ve commit eder. Okuma handler'ları
  (Scorecard dahil) yazmaz — yasak 4 ve 5 korunur; davranışın kendisi de yalnız komutu gönderir.
- Zamanlanmış sistem eylemi (spec 0038, ADR-0012): oturumsuz iş kurum listesini yalnız `IOrganizationDirectory`'den
  (dar filtre istisnası; yalnız kurum kimliği ve saat dilimi) alır ve her kurum için `ISystemTenantScope` ile o kuruma bağlı yeni bir DI kapsamında çalışır;
  kapsam içinde bütün okuma ve yazmalar normal kiracı filtresi altındadır.
- Önyüz–API sözleşmesi OpenAPI'den üretilir; TypeScript tipleri ve istemci elle yazılmaz.

## Forbidden dependencies (make them testable)
Mimari testler (NetArchTest, `tests/*.ArchitectureTests`) bunları `scripts/check` içinde doğrular.
1. **Domain** hiçbir projeye ve altyapı paketine bağımlı değildir (EF Core, Mediator, ASP.NET yok).
2. **Application** yalnız Domain'e ve kendi arayüzlerine bağımlıdır; EF Core somut tipleri,
   Npgsql, mail (`MailKit`, `MimeKit`; ADR-0013), Excel ve PDF (`PdfSharp`, `MigraDoc`; ADR-0009) kütüphaneleri Application'da yasaktır.
   `NArchitecture.Core.Application` EF Core'u (+ InMemory, Relational, Otp.NET) geçişli olarak
   getirdiği için paket grafiği bunu engellemez; tek bekçi mimari testtir (ADR-0005).
3. **Controller'lar** repository / DbContext kullanmaz; yalnız Mediator (gönderici arayüzü).
4. **Scorecard** modülü hiçbir yazma komutu, repository yazma metodu veya `SaveChanges` çağırmaz.
5. **Modüller arası yazma** yalnız sahibi olan modülün komutuyla: bir modülün handler'ı başka
   modülün varlığını eklemez, güncellemez, silmez.
6. **`OrganizationId` istekten alınmaz**: komut/sorgu DTO'larında kurum kimliği alanı yoktur;
   değer yalnız oturumdan (JWT claim) gelen kiracı bağlamından okunur.
7. **Önyüz iş hesabı yapmaz**: karne toplamları, GECİKTİ, dağıtım tutarları sunucudan gelir;
   önyüz yalnız biçimlendirir (`docs/conventions.md`, Known traps).
8. **Önyüz–API sözleşmesi üretilir**: `web/` altında elle yazılmış API tipi/istemcisi yoktur.

## Deliberately out of scope
- Mikroservisler, mesaj kuyruğu, event sourcing.
- Karne için önbellek veya ayrı özet tablosu (yalnız ölçülmüş bir performans sorunu ve ADR ile).
- Herkese açık API, muhasebe entegrasyonu, SSO (v2).
- On-prem kurulum.
