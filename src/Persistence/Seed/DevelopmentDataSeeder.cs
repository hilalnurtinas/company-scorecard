using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Customers;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Expenses;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Targets;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.Persistence.Contexts;
using CompanyScorecard.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CompanyScorecard.Persistence.Seed;

/// <summary>
/// Geliştirme verisi: iki uydurma kurum, her birinde bir kullanıcı (spec 0004, Req 9) ve uydurma
/// müşteriler (spec 0005). Parola repoda değil, <c>Seed:Password</c> (user-secrets ya da ortam
/// değişkeni) ayarından gelir; yoksa atlanır. Var olan kullanıcı ADR-0006 aramasıyla
/// (<see cref="IUserCredentialLookup"/>) tespit edilir. Müşteriler kurumun kendi kiracı bağlamıyla
/// yazılır (filtre atlanmaz); kurumda hiç müşteri yoksa eklenir. Uydurma teklifler (spec 0006) bu
/// müşterilere, kurumun kullanıcısı sorumlu olarak ve gerçek numaralandırma yoluyla (sayaç) eklenir;
/// kurumda hiç teklif yoksa; oluşturma olayıyla birlikte (spec 0007). Örneklerin bir kısmı gönderilir ve
/// kapatılır (olaylarıyla); yalnız tohumun aynı çalıştırmada eklediği teklife uygulanır (kullanıcının
/// teklifine dokunulmaz; tekrar çalıştırma güvenli). Spec 0008: bir örnek revizyon zinciri (R0 ve R1
/// gönderilmiş, R2 taslak; REVİZYONDA) aynı yolla, olaylarıyla eklenir. Spec 0011: bir örnek teklif
/// kazanılır ve kurumun ilk işi (İŞ-001, 3 eşit aylık taksit) gerçek numaralandırma yoluyla, kazanma
/// olayıyla aynı transaction'da açılır — yalnız tohumun bu çalıştırmada eklediği teklife. Spec 0012: ikinci
/// örnek iş (4 taksit) mockup'taki karışımı üretir — tahsil edilmiş, kısmi tahsilattan bölünmüş (kalan
/// GECİKTİ), BEKLİYOR satırlar; tahsilatlar olaylarıyla, kazanmayla aynı transaction'da yazılır. Spec 0015:
/// ilk kurumda, kurumda hiç hedef yoksa, mockup'taki bu yılın Temmuz–Aralık hedefleri, 4. çeyreğin elle hedefi
/// (₺1.300.000) ve Kasım'ın geçmiş ay düzeltmesi (₺450.000 → ₺400.000, Aralık'ta) tarihçe ve olaylarıyla yazılır.
/// </summary>
public sealed class DevelopmentDataSeeder(
    ScorecardDbContext dbContext,
    DbContextOptions<ScorecardDbContext> dbContextOptions,
    IUserCredentialLookup credentialLookup,
    IPasswordHashService passwordHashService,
    IConfiguration configuration,
    TimeProvider timeProvider,
    ILogger<DevelopmentDataSeeder> logger
)
{
    public const string PasswordKey = "Seed:Password";

    private static readonly (
        string Organization,
        string Email,
        string FullName,
        UserRole Role,
        SampleCustomer[] Customers,
        SampleQuote[] Quotes
    )[] Samples =
    [
        (
            "Boreas Mühendislik A.Ş.",
            "ayse.demir@boreas.example",
            "Ayşe Demir",
            UserRole.Owner,
            [
                new(
                    "Akasya Yapı Denetim Ltd.",
                    "Selin Aksoy",
                    "selin.aksoy@akasya.example",
                    "+90 212 555 01 01",
                    ["inşaat", "öncelikli"]
                ),
                new(
                    "Cevher Metal San. A.Ş.",
                    "Okan Tekin",
                    "okan.tekin@cevher.example",
                    "+90 262 555 02 02",
                    ["sanayi"]
                ),
                new(
                    "Çınar Mimarlık",
                    "Gülşen Işık",
                    "gulsen.isik@cinar.example",
                    "0532 555 03 03",
                    ["mimarlık", "öncelikli"]
                ),
                new("Defne Enerji Ltd.", null, null, null, ["enerji"]),
                new(
                    "Ilgaz Yapı Kooperatifi",
                    "Hakan Uçar",
                    "hakan.ucar@ilgaz.example",
                    "+90 312 555 05 05",
                    ["inşaat"]
                ),
                new(
                    "İnci Gıda San. Tic. A.Ş.",
                    "Zeynep Kurt",
                    "zeynep.kurt@inci.example",
                    "+90 232 555 06 06",
                    ["gıda"]
                ),
                new(
                    "Kartal Makine Ltd.",
                    "Emre Şahin",
                    "emre.sahin@kartal.example",
                    "0533 555 07 07",
                    ["sanayi", "bakım"]
                ),
                new(
                    "Lale Tekstil A.Ş.",
                    "Derya Öztürk",
                    "derya.ozturk@lale.example",
                    null,
                    ["tekstil"]
                ),
                new("Meltem Turizm Ltd.", null, null, null, []),
                new(
                    "Öykü Yazılım A.Ş.",
                    "Burak Yıldız",
                    "burak.yildiz@oyku.example",
                    "+90 216 555 10 10",
                    ["yazılım"]
                ),
                new(
                    "Şimşek Elektrik Taahhüt",
                    "Cem Arslan",
                    null,
                    "0535 555 11 11",
                    ["enerji", "taahhüt"]
                ),
                new(
                    "Zümrüt Peyzaj Ltd.",
                    "Ece Polat",
                    "ece.polat@zumrut.example",
                    "+90 224 555 12 12",
                    ["peyzaj"]
                ),
            ],
            [
                new(
                    "Çınar Mimarlık",
                    "Ofis binası mekanik tesisat projesi",
                    "1.250.000,50",
                    40,
                    30,
                    null,
                    new(38, QuoteStatus.Lost, 10, LossReason.Price)
                ),
                new(
                    "Akasya Yapı Denetim Ltd.",
                    "Otopark havalandırma revizyonu",
                    "384.900",
                    21,
                    15,
                    "Keşif sonrası güncellenecek.",
                    new(20)
                ),
                new(
                    "Kartal Makine Ltd.",
                    "Kompresör hattı bakım sözleşmesi",
                    "96.000,00",
                    12,
                    null,
                    null,
                    new(10)
                ),
                new(
                    "Çınar Mimarlık",
                    "Cephe aydınlatma statik hesapları",
                    "42.750,49",
                    5,
                    30,
                    null,
                    new(null, QuoteStatus.Abandoned, 3)
                ),
                new(
                    "Çınar Mimarlık",
                    "Ofis elektrik tesisatı yenileme",
                    "90.000",
                    9,
                    30,
                    "Ek kablo tavası dahil.",
                    new(9, Revisions: [new("100.000", 5), new("120.000", null)])
                ),
                new(
                    "Defne Enerji Ltd.",
                    "GES saha etüdü",
                    "158.000",
                    1,
                    45,
                    "Yerinde inceleme dahil."
                ),
                new(
                    "Zümrüt Peyzaj Ltd.",
                    "Bahçe sulama otomasyonu",
                    "186.000,00",
                    25,
                    30,
                    null,
                    new(20, Win: new SampleWin(6, 3))
                ),
                new(
                    "Öykü Yazılım A.Ş.",
                    "ERP lisans ve bakım paketi",
                    "1.250.000,50",
                    80,
                    30,
                    null,
                    new(
                        75,
                        Win: new SampleWin(
                            70,
                            3,
                            [
                                new SampleCollection(0, null, 40),
                                new SampleCollection(1, "250.000", 8),
                            ]
                        )
                    )
                ),
            ]
        ),
        (
            "Vega Lojistik Ltd.",
            "mehmet.kaya@vega.example",
            "Mehmet Kaya",
            UserRole.Owner,
            [
                new(
                    "Ada Liman Hizmetleri A.Ş.",
                    "Kerem Doğan",
                    "kerem.dogan@ada.example",
                    "+90 232 555 21 21",
                    ["liman"]
                ),
                new(
                    "Bora Soğuk Zincir Ltd.",
                    "Nazlı Erdem",
                    "nazli.erdem@bora.example",
                    "0532 555 22 22",
                    ["gıda", "soğuk zincir"]
                ),
                new(
                    "Çağlayan Ambalaj A.Ş.",
                    "Tolga Kaplan",
                    "tolga.kaplan@caglayan.example",
                    null,
                    ["ambalaj"]
                ),
                new("Dere Tarım Ürünleri Ltd.", null, null, null, ["tarım"]),
                new(
                    "Güneş Depoculuk A.Ş.",
                    "Pınar Aydın",
                    "pinar.aydin@gunes.example",
                    "+90 262 555 25 25",
                    ["depo"]
                ),
                new(
                    "Irmak Nakliyat Ltd.",
                    "Serkan Güler",
                    "serkan.guler@irmak.example",
                    "0533 555 26 26",
                    ["nakliye"]
                ),
                new(
                    "İpek Yolu Dış Ticaret A.Ş.",
                    "Elif Koç",
                    "elif.koc@ipekyolu.example",
                    "+90 212 555 27 27",
                    ["ihracat", "öncelikli"]
                ),
                new(
                    "Kuzey Gümrük Müşavirliği",
                    "Volkan Demir",
                    null,
                    "+90 216 555 28 28",
                    ["gümrük"]
                ),
                new("Liman Yedek Parça Ltd.", null, null, null, []),
                new(
                    "Mavi Kargo Dağıtım A.Ş.",
                    "Seda Yalçın",
                    "seda.yalcin@mavi.example",
                    "0535 555 30 30",
                    ["kargo"]
                ),
                new(
                    "Poyraz Filo Kiralama Ltd.",
                    "Onur Çelik",
                    "onur.celik@poyraz.example",
                    "+90 312 555 31 31",
                    ["filo"]
                ),
                new(
                    "Yaprak Kâğıt San. A.Ş.",
                    "Melis Taş",
                    "melis.tas@yaprak.example",
                    null,
                    ["ambalaj", "sanayi"]
                ),
            ],
            [
                new(
                    "Ada Liman Hizmetleri A.Ş.",
                    "Konteyner sahası depolama hizmeti",
                    "2.480.000",
                    30,
                    60,
                    null,
                    new(28)
                ),
                new(
                    "Bora Soğuk Zincir Ltd.",
                    "Soğuk zincir dağıtım, Ege bölgesi",
                    "735.250,75",
                    18,
                    30,
                    "Yıllık sözleşme önerisi.",
                    new(15, QuoteStatus.Abandoned, 2)
                ),
                new(
                    "Güneş Depoculuk A.Ş.",
                    "Raf sistemi kiralama",
                    "64.300",
                    9,
                    null,
                    null,
                    new(7)
                ),
                new(
                    "İpek Yolu Dış Ticaret A.Ş.",
                    "İhracat gümrük operasyonu paketi",
                    "412.000,00",
                    3,
                    20,
                    null
                ),
            ]
        ),
    ];

    private static readonly (string Email, string FullName, UserRole Role)[] TeamMembers =
    [
        ("can.arslan@boreas.example", "Can Arslan", UserRole.Sales),
        ("deniz.yilmaz@boreas.example", "Deniz Yılmaz", UserRole.Finance),
    ];

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var password = configuration[PasswordKey];
        if (string.IsNullOrWhiteSpace(password))
        {
            logger.LogInformation(
                "Geliştirme verisi atlandı: {Key} ayarı tanımlı değil.",
                PasswordKey
            );
            return;
        }

        var now = timeProvider.GetUtcNow();
        var added = 0;
        var organizationIds = new Guid[Samples.Length];
        var userIds = new Guid[Samples.Length];
        for (var i = 0; i < Samples.Length; i++)
        {
            var sample = Samples[i];
            var email = User.NormalizeEmail(sample.Email);
            if (await credentialLookup.FindByEmailAsync(email, cancellationToken) is { } existing)
            {
                organizationIds[i] = existing.OrganizationId;
                userIds[i] = existing.UserId;
                continue;
            }

            var organization = Organization.Create(sample.Organization, now);
            dbContext.Organizations.Add(organization);
            var user = User.Create(
                organization.Id,
                email,
                sample.FullName,
                passwordHashService.Hash(password),
                sample.Role,
                now
            );
            dbContext.Users.Add(user);
            organizationIds[i] = organization.Id;
            userIds[i] = user.Id;
            added++;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Geliştirme verisi: {Count} kurum eklendi.", added);

        // Demo kurumunun (Boreas) ekibi: Ayarlar → Kullanıcılar sayfası sunumda dolu görünsün; aynı parola.
        var members = 0;
        var memberIds = new Dictionary<UserRole, Guid>();
        foreach (var (memberEmail, fullName, role) in TeamMembers)
        {
            var email = User.NormalizeEmail(memberEmail);
            if (await credentialLookup.FindByEmailAsync(email, cancellationToken) is { } member)
            {
                memberIds[role] = member.UserId;
                continue;
            }

            var user = User.Create(
                organizationIds[0],
                email,
                fullName,
                passwordHashService.Hash(password),
                role,
                now
            );
            dbContext.Users.Add(user);
            memberIds[role] = user.Id;
            members++;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Geliştirme verisi: {Count} ekip üyesi eklendi.", members);

        var customers = 0;
        for (var i = 0; i < Samples.Length; i++)
        {
            customers += await SeedCustomersAsync(
                organizationIds[i],
                Samples[i].Customers,
                now,
                cancellationToken
            );
        }

        logger.LogInformation("Geliştirme verisi: {Count} müşteri eklendi.", customers);

        var seededQuotes = new IReadOnlyList<SeededQuote>[Samples.Length];
        for (var i = 0; i < Samples.Length; i++)
        {
            // Spec 0025: ilk (demo) kuruma geçmiş ayların zinciri, çalıştırma gününe göre aya çapalı eklenir.
            // Boreas'ta tekliflerin yarısı (sırayla her ikincisi) satışçı Can Arslan'ındır.
            seededQuotes[i] = await SeedQuotesAsync(
                organizationIds[i],
                userIds[i],
                i == 0 ? memberIds.GetValueOrDefault(UserRole.Sales) : null,
                i == 0
                    ? [.. Samples[i].Quotes, .. HistoryQuotes(OrganizationClock.Today(now))]
                    : Samples[i].Quotes,
                now,
                cancellationToken
            );
        }

        logger.LogInformation(
            "Geliştirme verisi: {Count} teklif eklendi.",
            seededQuotes.Sum(q => q.Count)
        );

        var transitioned = 0;
        for (var i = 0; i < Samples.Length; i++)
        {
            // Tahsilatları Boreas'ta finansçı Deniz Yılmaz girer; geçişleri teklifin sahibi yapar.
            transitioned += await SeedTransitionsAsync(
                organizationIds[i],
                i == 0 ? memberIds.GetValueOrDefault(UserRole.Finance, userIds[i]) : userIds[i],
                seededQuotes[i],
                now,
                cancellationToken
            );
        }

        logger.LogInformation(
            "Geliştirme verisi: {Count} teklifin durumu değiştirildi.",
            transitioned
        );

        var targets = await SeedTargetsAsync(
            organizationIds[0],
            userIds[0],
            now,
            cancellationToken
        );
        logger.LogInformation("Geliştirme verisi: {Count} hedef eklendi.", targets);

        var expenses = await SeedExpensesAsync(
            organizationIds[0],
            userIds[0],
            now,
            cancellationToken
        );
        logger.LogInformation("Geliştirme verisi: {Count} gider eklendi.", expenses);
    }

    /// <summary>
    /// Örnek hedefler (spec 0015, mockup <c>docs/design/mockups/0015</c>): bu yılın Temmuz–Aralık ay hedefleri ve
    /// 4. çeyreğin elle hedefi 15 Haziran'da konur (İstanbul saati; bugünden ileri değil); Kasım hedefi 5 gün önce
    /// ₺400.000'e düşürülür (o gün Aralık'sa geçmiş ay düzeltmesi). Her değişiklik domain yoluyla tarihçe satırı
    /// ve "Hedef değişti" olayıyla, ayrı kayıtla (tarihçe sırası) yazılır. Kurumda hedef varsa hiçbir şey yazılmaz.
    /// </summary>
    private async Task<int> SeedTargetsAsync(
        Guid organizationId,
        Guid userId,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        await using var tenantDb = new ScorecardDbContext(
            dbContextOptions,
            new SeedTenant(organizationId)
        );
        if (await tenantDb.Targets.AnyAsync(cancellationToken))
        {
            return 0;
        }

        var year = OrganizationClock.Year(now);
        var istanbul = TimeSpan.FromHours(3);
        var setAt = Earliest(new DateTimeOffset(year, 6, 15, 10, 20, 0, istanbul), now);
        var manualAt = Earliest(new DateTimeOffset(year, 6, 15, 10, 25, 0, istanbul), now);
        var fiveDaysAgo = OrganizationClock.Today(now).AddDays(-5);
        var correctionAt = Earliest(
            new DateTimeOffset(fiveDaysAgo.ToDateTime(new TimeOnly(17, 48)), istanbul),
            now
        );
        if (correctionAt < setAt)
        {
            correctionAt = setAt;
        }

        (TargetScope Scope, int Index, decimal Amount, DateTimeOffset At)[] samples =
        [
            (TargetScope.Month, 7, 300_000m, setAt),
            (TargetScope.Month, 8, 300_000m, setAt),
            (TargetScope.Month, 9, 350_000m, setAt),
            (TargetScope.Month, 10, 350_000m, setAt),
            (TargetScope.Month, 11, 450_000m, setAt),
            (TargetScope.Month, 12, 450_000m, setAt),
            (TargetScope.Quarter, 4, 1_300_000m, manualAt),
        ];
        Target? november = null;
        foreach (var sample in samples)
        {
            var target = Target.New(organizationId, year, sample.Scope, sample.Index, sample.At);
            tenantDb.Targets.Add(target);
            await AppendTargetChangeAsync(target, sample.Amount, sample.At);
            if (sample is { Scope: TargetScope.Month, Index: 11 })
            {
                november = target;
            }
        }

        await AppendTargetChangeAsync(november!, 400_000m, correctionAt);
        return samples.Length;

        async Task AppendTargetChangeAsync(Target target, decimal amount, DateTimeOffset at)
        {
            var change = target.Set(
                new TargetAmount(amount),
                userId,
                OrganizationClock.Today(at),
                at
            )!;
            tenantDb.TargetChanges.Add(change);
            tenantDb.EventLog.Add(EventLogEntry.TargetChanged(target, change));
            await tenantDb.SaveChangesAsync(cancellationToken);
        }

        // timestamptz'e yalnız UTC yazılır (Known trap 1); örnek zamanlar İstanbul ofsetiyle kurulur (B-21).
        static DateTimeOffset Earliest(DateTimeOffset a, DateTimeOffset b) =>
            (a < b ? a : b).ToUniversalTime();
    }

    /// <summary>
    /// Örnek giderler (spec 0019, mockup <c>docs/design/mockups/0019</c>): bu yılın Ocak'ından başlayan iki tekrarlı
    /// kural (ofis kirası ayın 1'i, maaşlar ayın 3'ü) bu aya kadar onaylanmış; bu ay iki tek seferlik gider; iki
    /// kural daha (yazılım aboneliği Eylül'den, muhasebe danışmanlığı Ekim'den) bu ay onaylanmamış — öneri olarak
    /// görünür. Bugünden ileri tarihli gider yazılmaz. Kurumda gider varsa hiçbir şey yazılmaz.
    /// </summary>
    private async Task<int> SeedExpensesAsync(
        Guid organizationId,
        Guid userId,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        await using var tenantDb = new ScorecardDbContext(
            dbContextOptions,
            new SeedTenant(organizationId)
        );
        if (await tenantDb.Expenses.AnyAsync(cancellationToken))
        {
            return 0;
        }

        var categories = await tenantDb
            .ExpenseCategories.AsNoTracking()
            .ToDictionaryAsync(c => c.Name, c => c.Id, cancellationToken);
        var today = OrganizationClock.Today(now);
        var thisMonth = Period.FromDate(today);
        var start = new Period(today.Year, 1);
        var added = 0;

        ExpenseRecurrence Rule(
            string category,
            decimal amount,
            string description,
            Period from,
            int day
        )
        {
            var rule = ExpenseRecurrence.Create(
                organizationId,
                new DateOnly(
                    from.Year,
                    from.Month,
                    Math.Min(day, DateTime.DaysInMonth(from.Year, from.Month))
                ),
                categories[category],
                amount,
                description,
                null,
                now
            );
            tenantDb.ExpenseRecurrences.Add(rule);
            tenantDb.EventLog.Add(
                EventLogEntry.ExpenseRecurrenceChanged(
                    rule,
                    EventLogType.ExpenseRecurrenceAdded,
                    null,
                    userId,
                    now
                )
            );
            return rule;
        }

        void Add(
            DateOnly date,
            string category,
            decimal amount,
            string? description,
            Guid? recurrenceId
        )
        {
            if (date > today)
            {
                return;
            }

            var expense = Expense.Create(
                organizationId,
                date,
                categories[category],
                amount,
                description,
                recurrenceId,
                now
            );
            tenantDb.Expenses.Add(expense);
            // Olay giderin kendi gününde yazılmış sayılır (B-25): geçmiş ay işareti konmaz, karne demo aylarını
            // "Geçmiş ay değişti" göstermez.
            tenantDb.EventLog.Add(
                EventLogEntry.ExpenseAdded(expense, userId, date, At(date, 9, now))
            );
            added++;
        }

        var rent = Rule("Ofis ve operasyon", 46_000m, "Ofis kirası", start, 1);
        // Spec 0025 CB-5: maaş 310.000 → 190.000 (geçmiş aylarda gelir giderden büyük; demo kârda).
        var salaries = Rule("Personel", 190_000m, "Aylık maaşlar", start, 3);
        for (var period = start; period <= thisMonth; period = period.AddMonths(1))
        {
            Add(rent.DateIn(period), "Ofis ve operasyon", 46_000m, "Ofis kirası", rent.Id);
            Add(salaries.DateIn(period), "Personel", 190_000m, "Aylık maaşlar", salaries.Id);
        }

        Add(
            new DateOnly(today.Year, today.Month, Math.Min(5, today.Day)),
            "Taşeron / dış hizmet",
            92_000m,
            "Saha montaj ekibi",
            null
        );
        Add(
            new DateOnly(today.Year, today.Month, Math.Min(8, today.Day)),
            "Pazarlama",
            30_000m,
            "Fuar standı",
            null
        );
        Rule(
            "Ofis ve operasyon",
            4_500m,
            "Yazılım abonelikleri",
            Earliest(new Period(today.Year, 9), thisMonth),
            15
        );
        Rule(
            "Taşeron / dış hizmet",
            12_000m,
            "Muhasebe danışmanlığı",
            Earliest(new Period(today.Year, 10), thisMonth),
            20
        );
        await tenantDb.SaveChangesAsync(cancellationToken);
        return added;

        static Period Earliest(Period a, Period b) => a < b ? a : b;
    }

    private async Task<IReadOnlyList<SeededQuote>> SeedQuotesAsync(
        Guid organizationId,
        Guid ownerUserId,
        Guid? salesUserId,
        SampleQuote[] samples,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        await using var tenantDb = new ScorecardDbContext(
            dbContextOptions,
            new SeedTenant(organizationId)
        );
        if (await tenantDb.Quotes.AnyAsync(cancellationToken))
        {
            return [];
        }

        var customerIds = await tenantDb
            .Customers.AsNoTracking()
            .ToDictionaryAsync(c => c.Title, c => c.Id, StringComparer.Ordinal, cancellationToken);
        var repository = new QuoteRepository(tenantDb);
        var eventLog = new EventLog(tenantDb);
        var today = OrganizationClock.Today(now);
        var added = new List<SeededQuote>();
        for (var index = 0; index < samples.Length; index++)
        {
            var sample = samples[index];
            if (!customerIds.TryGetValue(sample.CustomerTitle, out var customerId))
            {
                continue;
            }

            var assigneeUserId = salesUserId is { } sales && index % 2 == 1 ? sales : ownerUserId;

            var quoteDate = today.AddDays(-sample.DaysAgo);
            var content = new QuoteContent(
                sample.Subject,
                QuoteAmount.Parse(sample.Amount),
                quoteDate,
                sample.ValidDays is { } days ? quoteDate.AddDays(days) : null,
                sample.Note
            );
            var created = await repository.AddWithNextNumberAsync(
                organizationId,
                OrganizationClock.Year(now),
                number =>
                {
                    var quote = Quote.Create(
                        organizationId,
                        number,
                        customerId,
                        assigneeUserId,
                        content,
                        now
                    );
                    eventLog.Append(
                        EventLogEntry.QuoteCreated(quote, assigneeUserId, At(quoteDate, 9, now))
                    );
                    return quote;
                },
                cancellationToken
            );
            added.Add(new SeededQuote(sample, created.Id));
        }

        return added;
    }

    /// <summary>
    /// Örnek geçişler (spec 0007): yalnız tohumun bu çalıştırmada eklediği (kimliğiyle bilinen) ve hâlâ
    /// TASLAK olan örnek teklif gönderilir ve gerekiyorsa kapatılır; her geçiş olayıyla aynı kayıtta
    /// yazılır. Kullanıcının oluşturduğu, konusu örnekle aynı teklife dokunulmaz.
    /// </summary>
    private async Task<int> SeedTransitionsAsync(
        Guid organizationId,
        Guid collectorUserId,
        IReadOnlyList<SeededQuote> seeded,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        await using var tenantDb = new ScorecardDbContext(
            dbContextOptions,
            new SeedTenant(organizationId)
        );
        var eventLog = new EventLog(tenantDb);
        var today = OrganizationClock.Today(now);
        var applied = 0;
        foreach (var (sample, quoteId) in seeded)
        {
            if (sample.Flow is not { } flow)
            {
                continue;
            }

            var quote = await tenantDb
                .Quotes.Include(q => q.Revisions)
                .Where(q => q.Id == quoteId && q.Status == QuoteStatus.Draft)
                .FirstOrDefaultAsync(cancellationToken);
            if (quote is null)
            {
                continue;
            }

            var actor = quote.AssigneeUserId;

            // Olaylar kendi gününe tarihlenir (spec 0025 CB-6): gönderme 10:00, revizyon açma 10:00 ve
            // gönderme 11:00, kazanma 14:00, kayıp/vazgeçme 16:00; varlık zaman damgaları (now) aynı kalır.
            if (flow.SentDaysAgo is { } sentDaysAgo)
            {
                var sentDate = today.AddDays(-sentDaysAgo);
                quote.Send(sentDate, now);
                eventLog.Append(
                    EventLogEntry.QuoteTransitioned(
                        quote,
                        QuoteStatus.Draft,
                        actor,
                        At(sentDate, 10, now)
                    )
                );
            }

            foreach (var revision in flow.Revisions ?? [])
            {
                var revisionDay = revision.SentDaysAgo is { } days ? today.AddDays(-days) : today;
                quote.OpenRevision(today, now);
                eventLog.Append(
                    EventLogEntry.QuoteTransitioned(
                        quote,
                        QuoteStatus.Sent,
                        actor,
                        At(revisionDay, 10, now)
                    )
                );
                var draft = quote.DraftRevision!;
                quote.UpdateRevision(
                    new QuoteContent(
                        draft.Subject,
                        QuoteAmount.Parse(revision.Amount),
                        draft.QuoteDate,
                        draft.ValidUntil,
                        draft.Note
                    ),
                    now
                );
                if (revision.SentDaysAgo is { } revisionSentDaysAgo)
                {
                    quote.SendRevision(today.AddDays(-revisionSentDaysAgo), now);
                    eventLog.Append(
                        EventLogEntry.QuoteTransitioned(
                            quote,
                            QuoteStatus.Revised,
                            actor,
                            At(revisionDay, 11, now)
                        )
                    );
                }
            }

            if (flow.Win is { } win)
            {
                await WinAsync(
                    tenantDb,
                    eventLog,
                    quote,
                    actor,
                    collectorUserId,
                    win,
                    today,
                    now,
                    cancellationToken
                );
                applied++;
                continue;
            }

            var beforeClose = quote.Status;
            var closedDate = today.AddDays(-(flow.ClosedDaysAgo ?? 0));
            switch (flow.Close)
            {
                case QuoteStatus.Lost:
                    quote.Lose(flow.Reason ?? LossReason.Price, null, closedDate, now);
                    break;
                case QuoteStatus.Abandoned:
                    quote.Abandon(null, closedDate, now);
                    break;
            }

            if (flow.Close is not null)
            {
                eventLog.Append(
                    EventLogEntry.QuoteTransitioned(
                        quote,
                        beforeClose,
                        actor,
                        At(closedDate, 16, now)
                    )
                );
            }

            await tenantDb.SaveChangesAsync(cancellationToken);
            applied++;
        }

        return applied;
    }

    /// <summary>
    /// Örnek kazanma (spec 0011): iş (sayaç, satırlar), teklifin KAZANILDI olması ve kazanma olayı tek
    /// zincir transaction'ında; önceki geçişler (gönderim ve olayı) aynı transaction'da yazılır.
    /// </summary>
    private static async Task WinAsync(
        ScorecardDbContext tenantDb,
        EventLog eventLog,
        Quote quote,
        Guid userId,
        Guid collectorUserId,
        SampleWin win,
        DateOnly today,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var wonDate = today.AddDays(-win.DaysAgo);
        // Tek taksit tek seferlik iştir (eşit taksit en az 2; Allocation.MinInstallments).
        var template =
            win.Installments == 1
                ? AllocationTemplate.OneTime
                : AllocationTemplate.EqualInstallments;
        var jobs = new JobRepository(tenantDb);
        await new ChainTransaction(tenantDb).ExecuteAsync(
            async token =>
            {
                var from = quote.Status;
                var job = await jobs.AddWithNextNumberAsync(
                    quote.OrganizationId,
                    number =>
                        Job.OpenFromQuote(
                            quote.OrganizationId,
                            number,
                            quote.Id,
                            quote.CustomerId,
                            quote.CurrentRevision.Amount,
                            wonDate,
                            template,
                            template == AllocationTemplate.OneTime ? null : win.Installments,
                            Allocation.DefaultStartPeriod(wonDate),
                            now
                        ),
                    token
                );
                quote.Win(wonDate, now);
                eventLog.Append(
                    EventLogEntry.QuoteWon(
                        quote,
                        from,
                        job.Number,
                        job.Template,
                        job.Installments,
                        userId,
                        At(wonDate, 14, now)
                    )
                );
                await tenantDb.SaveChangesAsync(token);
                await CollectAsync(
                    tenantDb,
                    eventLog,
                    job,
                    collectorUserId,
                    win,
                    today,
                    now,
                    token
                );
                return job;
            },
            cancellationToken
        );
    }

    /// <summary>
    /// Örnek tahsilatlar (spec 0012): satır (dönem sırasıyla) tam ya da kısmi tahsil edilir; kısmide kalan
    /// aynı dönemde yeni BEKLİYOR satır olur. "Tahsil edildi" ve "Satır bölündü" olayları eklenir.
    /// </summary>
    private static async Task CollectAsync(
        ScorecardDbContext tenantDb,
        EventLog eventLog,
        Job job,
        Guid userId,
        SampleWin win,
        DateOnly today,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var lines = job.Lines.OrderBy(l => l.Period).ToList();
        foreach (var collection in win.Collections ?? [])
        {
            var line = lines[collection.LineIndex];
            var amount = collection.Amount is { } text
                ? QuoteAmount.Parse(text).Value
                : line.Amount;
            var collectedDate = today.AddDays(-collection.DaysAgo);
            var remainder = line.Collect(
                amount,
                collectedDate,
                null,
                userId,
                now,
                today,
                job.WonDate
            );
            if (remainder is not null)
            {
                tenantDb.RevenueLines.Add(remainder);
            }

            // Spec 0025 CB-6: tahsilat kendi gününde girilmiş sayılır — geçmiş ay işareti konmaz (BR-12 bayrağı
            // olayın girildiği güne göredir), olay tahsilat günü 15:00'te.
            var collectedAt = At(collectedDate, 15, now);
            eventLog.Append(
                EventLogEntry.LineCollected(
                    line,
                    job.Number,
                    remainder,
                    collectedDate,
                    userId,
                    collectedAt
                )
            );
            await tenantDb.SaveChangesAsync(cancellationToken);
            if (remainder is not null)
            {
                eventLog.Append(
                    EventLogEntry.LineSplit(line, remainder, job.Number, userId, collectedAt)
                );
                await tenantDb.SaveChangesAsync(cancellationToken);
            }
        }
    }

    /// <summary>
    /// Olay zamanı (spec 0025 CB-6, PB-3): İstanbul saatiyle o günün verilen saati, <paramref name="now"/>'dan
    /// ileri değil; timestamptz'e yalnız UTC yazılır (Known trap 1).
    /// </summary>
    private static DateTimeOffset At(DateOnly day, int hour, DateTimeOffset now)
    {
        var at = new DateTimeOffset(day.ToDateTime(new TimeOnly(hour, 0)), TimeSpan.FromHours(3));
        return (at < now ? at : now).ToUniversalTime();
    }

    /// <summary>
    /// Demo kurumunun geçmiş ayları (spec 0025, plan adım 2): teklif → gönderme → kazanma → iş → tahsilat
    /// zinciri, bir kayıp ve son iki haftanın açık teklifleri. Tarihler çalıştırma gününe göre aya çapalıdır:
    /// (ay önce, gün); bu ayda gün bugünü geçmez. 11–31 Aralık çalıştırmasında Temmuz–Ekim gerçekleşeni hedefin
    /// %90–110'u olur (plan tablosu); Kasım ve Aralık'a yeni tahsilat yazılmaz. Aralık'ın 1–10'unda mevcut Öykü ERP
    /// örneği (gün sayısıyla tanımlı, PB-2 gereği değişmez) tahsilatını Ekim'e kaydırır (plan A-2).
    /// </summary>
    private static SampleQuote[] HistoryQuotes(DateOnly today)
    {
        var thisMonth = Period.FromDate(today);
        return
        [
            new(
                "Kartal Makine Ltd.",
                "Pres hattı otomasyonu",
                "1.120.000",
                Ago(6, 10),
                45,
                "Dört aylık taksitle; devreye alma dahil.",
                new(
                    Ago(6, 14),
                    Win: new SampleWin(
                        Ago(5, 3),
                        4,
                        [
                            new SampleCollection(0, null, Ago(5, 15)),
                            new SampleCollection(1, null, Ago(4, 15)),
                            new SampleCollection(2, null, Ago(3, 15)),
                            new SampleCollection(3, null, Ago(2, 15)),
                        ]
                    )
                )
            ),
            new(
                "Lale Tekstil A.Ş.",
                "Boyahane enerji izleme",
                "50.000",
                Ago(5, 20),
                30,
                null,
                new(
                    Ago(5, 22),
                    Win: new SampleWin(Ago(4, 5), 1, [new SampleCollection(0, null, Ago(4, 20))])
                )
            ),
            new(
                "Lale Tekstil A.Ş.",
                "Kazan dairesi yenileme",
                "275.000",
                Ago(4, 28),
                30,
                null,
                new(Ago(3, 1), QuoteStatus.Lost, Ago(3, 25), LossReason.Competitor)
            ),
            new(
                "Meltem Turizm Ltd.",
                "Otel klima bakımı",
                "35.000",
                Ago(4, 18),
                30,
                null,
                new(
                    Ago(4, 20),
                    Win: new SampleWin(Ago(3, 2), 1, [new SampleCollection(0, null, Ago(3, 18))])
                )
            ),
            new(
                "Şimşek Elektrik Taahhüt",
                "Trafo merkezi revizyonu",
                "630.000",
                Ago(3, 10),
                45,
                "Altı aylık taksit.",
                new(
                    Ago(3, 12),
                    Win: new SampleWin(Ago(2, 6), 6, [new SampleCollection(0, null, Ago(2, 22))])
                )
            ),
            // Plan 0025 A-1: geçmiş aylarda ikinci kayıp (CB-4 "en az 2"; Çınar'ın kaybı bu ayda).
            new(
                "Cevher Metal San. A.Ş.",
                "Kaynak atölyesi havalandırma",
                "148.000",
                Ago(2, 3),
                30,
                null,
                new(Ago(2, 6), QuoteStatus.Lost, Ago(1, 10), LossReason.Price)
            ),
            new(
                "Kartal Makine Ltd.",
                "Yedek parça çerçeve anlaşması",
                "360.000",
                Ago(1, 20),
                30,
                null,
                new(Ago(1, 24), Win: new SampleWin(Ago(0, 2), 3))
            ),
            new("Öykü Yazılım A.Ş.", "Veri merkezi soğutma", "640.000", 14, 30, null, new(12)),
            new(
                "Şimşek Elektrik Taahhüt",
                "Ek bina elektrik taahhüdü",
                "455.000",
                9,
                30,
                "Keşif yapıldı.",
                new(7)
            ),
            new("Meltem Turizm Ltd.", "Havuz ısı pompası", "210.000", 6, 30, null, new(4)),
        ];

        // (ay önce, gün) → bugünden kaç gün önce; ayın son gününe ve bugüne kırpılır.
        int Ago(int monthsAgo, int day)
        {
            var period = thisMonth.AddMonths(-monthsAgo);
            var date = new DateOnly(
                period.Year,
                period.Month,
                Math.Min(day, DateTime.DaysInMonth(period.Year, period.Month))
            );
            return today.DayNumber - (date > today ? today : date).DayNumber;
        }
    }

    private async Task<int> SeedCustomersAsync(
        Guid organizationId,
        SampleCustomer[] samples,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        await using var tenantDb = new ScorecardDbContext(
            dbContextOptions,
            new SeedTenant(organizationId)
        );
        if (await tenantDb.Customers.AnyAsync(cancellationToken))
        {
            return 0;
        }

        tenantDb.Customers.AddRange(
            samples.Select(s =>
                Customer.Create(
                    organizationId,
                    s.Title,
                    s.ContactName,
                    s.Email,
                    s.Phone,
                    s.Tags,
                    now
                )
            )
        );
        await tenantDb.SaveChangesAsync(cancellationToken);
        return samples.Length;
    }

    private sealed record SampleCustomer(
        string Title,
        string? ContactName,
        string? Email,
        string? Phone,
        string[] Tags
    );

    /// <summary>Tohumun eklediği teklif ve örneği.</summary>
    private sealed record SeededQuote(SampleQuote Sample, Guid QuoteId);

    private sealed record SampleQuote(
        string CustomerTitle,
        string Subject,
        string Amount,
        int DaysAgo,
        int? ValidDays,
        string? Note,
        SampleFlow? Flow = null
    );

    /// <summary>
    /// Örnek teklifin geçişleri: <see cref="SentDaysAgo"/> varsa gönderilir; <see cref="Revisions"/> sırayla
    /// açılır (tutarı değişir, gönderim günü varsa gönderilir); <see cref="Close"/> varsa kapatılır (kayıpta
    /// neden); <see cref="Win"/> varsa kazanılır ve iş açılır (spec 0011).
    /// </summary>
    private sealed record SampleFlow(
        int? SentDaysAgo,
        QuoteStatus? Close = null,
        int? ClosedDaysAgo = null,
        LossReason? Reason = null,
        SampleRevision[]? Revisions = null,
        SampleWin? Win = null
    );

    /// <summary>
    /// Örnek kazanma: kaç gün önce kazanıldığı, taksit sayısı (1 = tek seferlik iş, 2+ = eşit aylık taksit; plan
    /// 0025 A-1) ve (spec 0012) örnek tahsilatlar.
    /// </summary>
    private sealed record SampleWin(
        int DaysAgo,
        int Installments,
        SampleCollection[]? Collections = null
    );

    /// <summary>
    /// Örnek tahsilat: satırın dönem sırasındaki yeri, tutar (yoksa satırın tamamı; tr-TR biçimi) ve kaç gün
    /// önce tahsil edildiği.
    /// </summary>
    private sealed record SampleCollection(int LineIndex, string? Amount, int DaysAgo);

    /// <summary>Örnek revizyon: yeni tutar ve (gönderildiyse) kaç gün önce gönderildiği.</summary>
    private sealed record SampleRevision(string Amount, int? SentDaysAgo);

    /// <summary>Tohumlama yalnız ilgili kurumun kiracı bağlamında yazar ve okur.</summary>
    private sealed record SeedTenant(Guid? OrganizationId) : ITenantContext
    {
        public Guid? UserId => null;
    }
}
