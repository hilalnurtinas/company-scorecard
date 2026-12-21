# Conventions

> Bootstrap 2026-12-06. Yalnız gerçek kurallar: her biri ya araçla zorlanır (tercih) ya da
> review'da kontrol edilir.

## Language
<!-- Set at bootstrap (step 0) and mirrored in AGENTS.md. Changing it later is allowed — edit both
     places; existing documents are not translated retroactively. -->
- Chat language (interviews, sessions): Turkish
- Document language (docs/, specs, plans, ADRs, review and verify reports): Turkish
- Always English (protocol, not prose): ANEW core files, template headings and field labels,
  `Status:` values (Draft / Approved / In progress / Shipped), `Approved by / on:`, `Source:`.
- Code identifiers, branch names, commit messages: kod tanımlayıcıları ve dal adları İngilizce
  (alan sözlüğü, `docs/domain.md`); commit tipi/kapsamı İngilizce, açıklaması Türkçe
  (`docs/git.md`). Arayüz metinleri Türkçe.
- Agent messages (handoff summaries, refusals, `Next:` lines): chat language; command names, file
  paths and protocol fields verbatim.

## Language & framework versions
| Katman | Sürüm |
|---|---|
| .NET SDK / runtime | **10 (LTS)**, C# 14, `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` |
| ASP.NET Core, EF Core, Npgsql | 10.x |
| İskelet | nArchitecture uyarlaması — [ADR-0001](decisions/0001-narchitecture-uyarlamasi.md) |
| NArchitecture.Core | **2.0.x** (`net10.0`, kendi Mediator'ı; MediatR ve AutoMapper yok — ADR-0005) |
| PostgreSQL | 17 (geliştirme ve test Docker'da) |
| Node / paket yöneticisi | Node 24 LTS (≥ 24) / pnpm 10 |
| Önyüz | React 19, TypeScript (strict), Vite |
| Test | xUnit, Shouldly, NSubstitute, Testcontainers, NetArchTest; Vitest + React Testing Library |

Sürümler `global.json`, `Directory.Packages.props` (merkezi paket yönetimi), `web/package.json`
`engines` + `packageManager` ile sabitlenir.

## Naming
- C#: .NET standartları (PascalCase tip/üye, `_camelCase` private alan, `I` önekli arayüz).
  Biçim CSharpier, analiz Roslynator (nArchitecture'dan).
- Alan tipleri sözlükteki İngilizce karşılıkla (`Quote`, `RevenueLine`, `Scorecard` …).
- CQRS: `Features/<Modül>/Commands/<Fiil><Nesne>/` (`CreateQuoteCommand`, `…Handler`,
  `…Validator`); sorgular `Queries/` altında; kurallar `<Modül>BusinessRules`.
- Veritabanı: `snake_case` (EFCore.NamingConventions).
- API: İngilizce, çoğul, kebab-case: `/api/quotes/{id}/revisions`.
- TypeScript: camelCase değişken/fonksiyon, PascalCase bileşen; dosya adı bileşen adıyla aynı.
  ESLint + Prettier.
- Testler: `<Metot>_<Durum>_<Beklenen>`; entegrasyon testleri `[Trait("Category", "Integration")]`.

## Error handling
- İş kuralı ihlali → `<Modül>BusinessRules` içinden `BusinessException`; girdi doğrulaması →
  FluentValidation (`ValidationException`). Handler içinde dağınık `if … throw` yok.
- API hataları RFC 9457 `ProblemDetails`: değişmeyen İngilizce hata kodu
  (`quote.invalid_transition`) + kullanıcıya Türkçe mesaj.
- Beklenmeyen hata loglanır (correlation id ile); kullanıcıya stack trace, SQL veya iç ayrıntı
  dönmez. Loglara kişisel veri yazılmaz (`docs/security.md`).

## Data rules
- **Para:** C# `decimal`, DB `numeric(18,2)`; `float`/`double` yasak. Yuvarlama
  `MidpointRounding.AwayFromZero`. Saklarken kuruş korunur; gösterimde kuruşsuz, bin ayraçlı.
  Dağıtım farkı son taksite (BR-6).
- **Dönem:** ay dönemi için `Period` değer tipi (`YYYY-AA`); dönem çıplak `string` ya da
  `DateTime` olarak dolaşmaz.
- **Zaman:** zaman damgaları UTC `timestamptz` (`DateTimeOffset`); "bugün" ve vade kurumun saat
  dilimine göre (varsayılan `Europe/Istanbul`). Saat yalnız enjekte edilen `TimeProvider`'dan;
  `DateTime.Now` / `DateTime.UtcNow` yasak.
- **Kimlikler:** DB anahtarı UUIDv7 `Guid`; görünen kodlar (`TKF-YYYY-NNN`, `İŞ-NNN`) kurum
  başına sayaçla, benzersizlik kısıtıyla.
- **Silme:** değiştirilebilir varlıklarda soft delete (`DeletedDate`); salt ekleme kayıtlarında
  silme yok. İstisna: gider ve gider kategorisi gerçekten silinir (spec 0019 Req 4, 5: "Silinen gider geri
  getirilemez"; açıklama kişisel veri içerebilir, KVKK) — giderin izi olay kaydındadır (açıklamasız).
- **Eşzamanlılık:** değiştirilebilir varlıklarda iyimser kilit (PostgreSQL `xmin`).
- **Kiracı:** kiracıya ait her varlıkta `OrganizationId`; global query filter ile süzülür.

## Known traps
- Yenileme token'ı, özeti ve cookie değeri loglanmaz, hata yanıtına ve olay kaydına yazılmaz; çalınma iptali yalnız kullanıcı/kurum/zincir kimliğiyle loglanır — from spec 0039
- E-posta gönderiminde alıcı adresi, ad ve içerik loglanmaz; SMTP hatası yalnız kurum ve kullanıcı kimliğiyle loglanır (KVKK, spec 0038) — from spec 0038
- MailKit `StartTlsWhenAvailable` TLS'i zorlamaz; üretimde `StartTls`/`SslOnConnect` — from spec 0038, review round 1
- Npgsql `timestamptz`'e `Kind=Unspecified` `DateTime` yazılamaz — her yerde `DateTimeOffset`/UTC; `EnableLegacyTimestampBehavior` açılmaz — from bootstrap
- `IgnoreQueryFilters()` ve ham SQL (`FromSql`, Dapper) kiracı filtresini atlar — yalnız ADR ile ve review'da işaretlenerek — from bootstrap
- `tr-TR` kültüründe `"i".ToUpper()` = `"İ"` — kod/enum/anahtar karşılaştırmasında `StringComparison.Ordinal` / `ToUpperInvariant`; Türkçe dönüşüm yalnız gösterim metninde — from bootstrap
- `İŞ-NNN` kodundaki Türkçe karakterler URL, dosya adı ve dışa aktarımda bozulabilir — DB ve URL'de `Guid`; görünen kod yalnız gösterim/arama, NFC normalize — from bootstrap
- JS `number` büyük tutarlarda hassasiyet kaybeder — önyüz tutarla aritmetik yapmaz, yalnız `Intl.NumberFormat('tr-TR')` ile biçimlendirir — from bootstrap
- EF Core lazy loading / N+1 — lazy loading kapalı; karne sorguları `Select` projeksiyonuyla — from bootstrap
- Ay sonu aritmetiği (31 Ocak + 1 ay = 28 Şubat) — dağıtım gün değil `Period` üzerinden ay ay — from bootstrap
- Docker çalışmıyorsa Testcontainers anlaşılmaz hatayla düşer — `check.conf` `requires integration: docker info` — from bootstrap
- macOS `/bin/sh` (bash 3.2) ANEW v1.35'in `scripts/check` ve `scripts/doctor` betiklerinde sözdizimi hatası verir — macOS'ta `dash scripts/check` / `dash scripts/doctor` (`./scripts/…` değil); betikler yamanmaz (`scripts/upgrade` projenin değiştirdiği dosyaya dokunmaz; sürüm de değiştirdiyse `merge` listesine düşer ve `/upgrade` sürüm notlarına göre birleştirir), upstream'e bildirilir — from bootstrap
- tr-TR `Intl.NumberFormat` compact para biçimi sembolü sona koyar (`4,5 Mn ₺`) — kahraman kartlarda sayıyı `style: 'decimal'` compact biçimle üret, `₺`'yi önüne ekle, en çok 1 ondalık (`docs/process.md`, kontrol listesi madde 5) — from spec 0003, review round 2
- macOS'ta `scripts/residue` (ANEW v1.35) `launchd` (pid 1) altındaki sistem servislerini (CacheDelete uzantıları, WebKit, `mdmclient`) check yetimi sayar — hayatta kalanların komut satırlarını incele; dotnet/MSBuild/node/testhost/konteyner yoksa "clean (macOS launchd servisleri hariç)" olarak kaydet; ayrıca `sh` = bash 3.2 olduğu için residue'yu `PATH`'in başında `sh → dash` kısayoluyla çalıştır — from spec 0004 (insan kararı)
- `NArchitecture.Core.*` paketleri `net8.0` için derlenmiş — uyumsuzlukta yama değil, ADR-0001: kaynak olarak al — from bootstrap
- ASP.NET Core "Request starting/finished" (Information) sorgu dizesini loglar — kişisel veri taşıyabilen sorgu parametreleri için `Logging:LogLevel:Microsoft.AspNetCore` en az `Warning` kalır; düşürmek KVKK testini (0005 AC-9) kırar. Ters vekil / erişim logları da sorgu dizesini yazar; dağıtımda maskelenir — from spec 0005, review round 1
- PostgreSQL BEFORE DELETE satır tetikleyicileri FK `ON DELETE CASCADE` silmelerinde de çalışır — salt ekleme tablosuna cascade veren bir FK üst satırın silinmesini engeller; kurum silme yolu ADR-0007 (`purge_organization`, spec 0018); yeni salt ekleme tablosu aynı kapıyı alır — from spec 0007, review round 1
- plpgsql'de "önce `EXISTS` denetle, sonra DELETE/INSERT" READ COMMITTED'te yarışır: denetim kilitsizdir, eşzamanlı ikinci çağrı birincinin kilidini bekleyip 0 satır siler ve devam eder — varlık denetimini DML'in `FOUND`/satır sayısı sonucuna bağla — from spec 0018, review round 1
- WebAPI sözleşme tiplerinde `Nullable<enum>` OpenAPI'de `oneOf[null,$ref]` üretilir, `type: string, enum` sözleşmesini karşılamaz — geçici çözüm 1'den başlayan enum + `JsonIgnore(WhenWritingDefault)`; her zaman dolu alanlarda kullanılmaz — from spec 0007, review round 1
- Şemaya işaret eden null olabilir başvuru tipi de OpenAPI'de `oneOf[null,$ref]` üretir, sözleşmedeki `$ref`'i karşılamaz — geçici çözüm: özellik null olamaz bildirilir, `= null!`, `JsonIgnore(WhenWritingNull)`; yalnız sunucunun yazdığı (hiç okumadığı) tiplerde — from spec 0008, review round 1
- React 19: açılışta odak veren efekt pasif `useEffect` olursa, async veriden sonra çizilen panelde ayrı bir görevde çalışır; arada odak `<body>`'de kalır ve testler dalgalanır — odak `useLayoutEffect` ya da `autoFocus` ile commit içinde verilir — from fix/ci-48241831206, review round 1
- Nullable açıkken null olamayan `string` sorgu parametresine örtük `[Required]` gelir; boş değer FluentValidation'a ulaşmaz, genel ModelState mesajı döner — doğrulanacak alan `string?` bildirilir — from spec 0012, review round 1
- EF Core tek SaveChanges içindeki eklemeleri birincil anahtara göre dizer; aynı milisaniyede üretilen UUIDv7'lerin sırası rastgeledir — ekleme sırası anlam taşıyorsa (identity `sequence`) kayıtlar aynı transaction'da ayrı SaveChanges ile yazılır — from spec 0012, review round 1
- Onay ekranında para tutarı sunucunun okuduğu değerden biçimlenir, kullanıcının yazdığı metin geri yansıtılmaz — önizleme yanıtı okunan tutarı döner — from spec 0012, review round 2
- Open XML SDK'de `SharedStringTablePart.SharedStringTable`, `Workbook.Sheets` ve `OpenXmlReader.LoadCurrentElement()` parçayı DOM olarak yükler: 120 KB'lık güvenilmeyen bir `.xlsx` 1+ GB belleğe açılır — güvenilmeyen dosyada her parça `OpenXmlReader` ile akışla okunur, dize/hücre/biçim sayıları sınırlanır (`OpenXmlSpreadsheetReader`). Open XML SDK/`XmlReader`'ın derinlik sınırı yoktur: derin iç içe XML `.rels` ayrıştırmasında karesel zaman, `OpenXmlReader`'da doğrusal bellek tüketir — güvenilmeyen kapsayıcıda koruma, kütüphanenin ayrıştıracağı akışın tamamını **koşulsuz** denetler: her zip girişi (ad ya da ilk bayt sezgisi yok — XML başta boşluk, BOM'suz UTF-16/32 ile başlayabilir; OPC parçası uzantısına değil içerik türüne göre ayrıştırılır; parça bölümleri `*.piece` reddedilir) açmadan önce `XmlReader` (DTD yasak) ile derinlik, öğe başına öznitelik sayısı ve öznitelik uzunluğu için denetlenir — from spec 0021 (review 1–4; R-06 dersi, plan A-5)
- ASP.NET Core form bağlaması (`IFormFile`, `[FromForm]`, hatta yalnız `CancellationToken` parametresi değer sağlayıcıları kurdurduğu için) 64 KB'ı aşan çok parçalı gövdeyi geçici diske tamponlar — kişisel veri içeren yüklemede gövde `MultipartReader` ile bellekte okunur, eylem parametresizdir ve form değer sağlayıcıları kaldırılır (`CustomerImportsController`) — from spec 0021 (review 1 M-3)
- Excel sayı hücresini XML'e 17 anlamlı basamakla yazabilir (4,1 → `4.0999999999999996`): para için sayı hücresi `double` okunup `(decimal)double` ile 15 basamağa (Excel'in kendi hassasiyetine) yuvarlanır, sonra kuruş kuralı uygulanır; ham metni basamak basamak `decimal`'e çevirmek geçerli tutarı "en çok 2 ondalık" diye reddettirir — from spec 0022 (review 1 H-1)
- Paylaşılan yerleşim sınıfı (`.cs-tools`) birden çok bağlamda kullanılır (başlık içi araçlar, liste üstü araç satırı) — hizalama gibi davranış değişikliği bağlam seçicisiyle (`.cs-head .cs-tools`) daraltılır; jsdom yerleşimi ölçmez, ekran görüntüsüyle doğrulanır — from spec 0023 review 3 M-1
- Mevcut tabloya `IsRowVersion()` eklenince EF migration `AddColumn xmin` üretir; Npgsql `xmin` sistem sütununu atlar, migration gerçek veritabanında çalıştırılarak doğrulanır (elle silinmez) — from spec 0024
- JwtBearer `OnTokenValidated` içinde kiracı sorgusu için `HttpContext.User` geçici atanırsa, `context.Fail` öncesi anonim kimliğe geri alınır: aksi hâlde reddedilen token'ın kimliği istekte kalır ve yetkilendirme onu doğrulanmış sayar — from spec 0024
- Bir kuralı (ör. "en az bir sahip") korumak için iyimser kilit konan bekçi satır (kurum `xmin`'i), korunan sayım/okumadan ÖNCE okunur; sonra okunursa READ COMMITTED'da arada commit olan yarış ne sayımda ne sürüm denetiminde görünür. Yarış testi belirlenimli kurulur (sayımdan sonra çalışan kanca: `HookedUserRepository`) — from spec 0024, review round 1 H-1
- MigraDoc (PDFsharp) yalnız boşlukta satır kaydırır; kaydırma için metne eklenen U+200B/U+00AD karakterleri PDF metnine girer ve kopyalanan metne (IBAN, e-posta) geçer — satırdan uzun dizi ölçülerek (`XGraphics.MeasureString`) parçalanır ve araya satır sonu konur, satıra sığan diziye hiçbir şey eklenmez (`MigraDocQuoteDocumentRenderer.AddWrapped`) — from spec 0027, review round 1 M-2
- `jobs`/`revenue_lines` tetikleyicileri (spec 0031) kapalı (TAMAMLANDI ya da İPTAL) işin satırına her UPDATE'i — sütun değişmese bile — reddeder (`SCJ01`, `SCJ03`) — bu tablolarda backfill yapan veri migration'ı tetikleyiciyi migration içinde açıkça devre dışı bırakıp yeniden açar ve kapalı iş içeren veritabanında test edilir — from spec 0031, review round 1
- Değer değiştirmeyen `ExecuteUpdate` (`SET x = x`) ile alınan satır kilidi PostgreSQL'de yeni bir satır sürümü yazar ve `xmin`'i artırır — iyimser kilitli (`xmin`) varlıkta kilitten sonra yazacak bir şey kalmadıysa transaction commit edilmez, geri alınır; aksi hâlde açık ekranlar haksız 409 alır (`ExtendOpenEndedPlansCommand`) — from spec 0033, review round 1 L-1

## Enforced by tooling
<!-- Filled by the walking skeleton as these become real check steps. -->
- (planlanan) Derleyici: nullable + uyarılar hata; Roslynator analizi; CSharpier biçim kontrolü.
- (planlanan) Mimari testler: `docs/architecture.md` yasak bağımlılıklar 1–6, 8.
- (planlanan) ESLint + Prettier + `tsc --noEmit` (önyüz).
