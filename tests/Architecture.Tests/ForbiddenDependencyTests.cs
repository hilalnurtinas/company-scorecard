using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;
using NetArchTest.Rules;

namespace CompanyScorecard.Architecture.Tests;

/// <summary>
/// <c>docs/architecture.md</c> → Forbidden dependencies 1, 2, 3, 5 (Quotes → Jobs; Quotes ↔ Collections,
/// Collections → Jobs/Quotes yazımı) ve 6; değişmez 1 (gerçekleşme elle yazılmaz, spec 0012).
/// </summary>
public sealed partial class ForbiddenDependencyTests
{
    private static readonly string[] Infrastructure =
    [
        "Microsoft.EntityFrameworkCore",
        "Npgsql",
        "Microsoft.AspNetCore",
        "Microsoft.IdentityModel",
        "System.IdentityModel",
        "MailKit",
        "MimeKit",
        "ClosedXML",
        "DocumentFormat.OpenXml",
        "PdfSharp",
        "MigraDoc",
    ];

    [Fact]
    public void Domain_DependsOnNoProjectOrInfrastructurePackage()
    {
        var result = Types
            .InAssembly(Layers.Domain)
            .ShouldNot()
            .HaveDependencyOnAny([
                .. Infrastructure,
                "NArchitecture",
                "MediatR",
                "FluentValidation",
                "CompanyScorecard.Application",
                "CompanyScorecard.Persistence",
                "CompanyScorecard.Infrastructure",
                "CompanyScorecard.WebAPI",
            ])
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(Describe(result));
        Layers
            .Domain.GetReferencedAssemblies()
            .Select(a => a.Name)
            .Where(n =>
                n is not null
                && !n.StartsWith("System", StringComparison.Ordinal)
                && n != "netstandard"
            )
            .ShouldBeEmpty("Domain yalnız BCL'e başvurabilir");
    }

    [Fact]
    public void Application_DependsOnlyOnDomainAndAbstractions()
    {
        var result = Types
            .InAssembly(Layers.Application)
            .ShouldNot()
            .HaveDependencyOnAny([
                .. Infrastructure,
                "CompanyScorecard.Persistence",
                "CompanyScorecard.Infrastructure",
                "CompanyScorecard.WebAPI",
            ])
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(Describe(result));
        Layers
            .Application.GetReferencedAssemblies()
            .Select(a => a.Name)
            .ShouldNotContain(n =>
                n != null
                && (
                    n.StartsWith("CompanyScorecard.Persistence", StringComparison.Ordinal)
                    || n.StartsWith("CompanyScorecard.Infrastructure", StringComparison.Ordinal)
                    || n.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
                    || n.StartsWith("Npgsql", StringComparison.Ordinal)
                )
            );
    }

    /// <summary>
    /// Yasak 2 (ADR-0013, spec 0038): mail kütüphanesi (MailKit, MimeKit) yalnız Infrastructure'dadır — Domain ve
    /// Application yukarıdaki kurallarla, Persistence ve WebAPI burada. Denetimin kendisi: Infrastructure'daki SMTP
    /// göndericisi MailKit'e bağımlıdır ve yakalanır.
    /// </summary>
    [Fact]
    public void MailKit_OnlyInInfrastructure()
    {
        string[] mail = ["MailKit", "MimeKit"];
        foreach (var assembly in new[] { Layers.Persistence, Layers.WebApi })
        {
            var result = Types
                .InAssembly(assembly)
                .ShouldNot()
                .HaveDependencyOnAny(mail)
                .GetResult();
            result.IsSuccessful.ShouldBeTrue(Describe(result));
            assembly
                .GetReferencedAssemblies()
                .Select(a => a.Name)
                .ShouldNotContain(n => n == "MailKit" || n == "MimeKit");
        }

        var sender = Types.InAssembly(Layers.Infrastructure).That().HaveName("SmtpEmailSender");
        sender.GetTypes().Count().ShouldBe(1);
        sender.Should().HaveDependencyOnAny(mail).GetResult().IsSuccessful.ShouldBeTrue();
    }

    [Fact]
    public void Controllers_UseOnlyMediatorNotRepositoriesOrDbContext()
    {
        var controllers = Types.InAssembly(Layers.WebApi).That().Inherit(typeof(ControllerBase));
        controllers.GetTypes().ShouldNotBeEmpty();

        var result = controllers
            .ShouldNot()
            .HaveDependencyOnAny(
                "Microsoft.EntityFrameworkCore",
                "CompanyScorecard.Persistence",
                "CompanyScorecard.Infrastructure",
                "CompanyScorecard.Application.Common.Persistence"
            )
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(Describe(result));
        foreach (var controller in controllers.GetTypes())
        {
            controller
                .GetConstructors()
                .SelectMany(c => c.GetParameters())
                .Select(p => p.ParameterType)
                .ShouldAllBe(t => t == typeof(ISender), $"{controller.Name} yalnız ISender almalı");
        }
    }

    [Fact]
    public void RequestsAndApiContracts_HaveNoOrganizationIdField()
    {
        var requestTypes = Layers
            .Application.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && typeof(IBaseRequest).IsAssignableFrom(t));
        var apiContracts = Layers
            .WebApi.GetTypes()
            .Where(t =>
                t.Namespace?.StartsWith(
                    "CompanyScorecard.WebAPI.Contracts",
                    StringComparison.Ordinal
                ) == true
            );
        var controllerParameters = Layers
            .WebApi.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t))
            .SelectMany(t =>
                t.GetMethods(
                    BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly
                )
            )
            .SelectMany(m => m.GetParameters());

        var all = requestTypes.Concat(apiContracts).ToList();
        all.ShouldNotBeEmpty();
        all.Count(t => typeof(IBaseRequest).IsAssignableFrom(t)).ShouldBeGreaterThanOrEqualTo(2);

        var offending = all.SelectMany(t =>
                t.GetProperties(
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
                    )
                    .Select(p => $"{t.Name}.{p.Name}")
                    .Concat(
                        t.GetConstructors()
                            .SelectMany(c => c.GetParameters())
                            .Select(p => $"{t.Name}({p.Name})")
                    )
            )
            .Concat(
                controllerParameters.Select(p =>
                    $"{p.Member.DeclaringType?.Name}.{p.Member.Name}({p.Name})"
                )
            )
            .Where(IsOrganizationIdentifier)
            .ToList();

        offending.ShouldBeEmpty("Kurum kimliği istekten alınmaz (yasak 6)");
    }

    /// <summary>
    /// Yasak 5 (spec 0011 plan R2): Quotes özellikleri işi ve gelir planı satırlarını kendisi yazmaz — iş
    /// deposuna ve <c>Job</c>/<c>RevenueLine</c>/<c>JobCounter</c> tiplerine bağımlı değildir; zincir
    /// adımı Jobs'un <c>CreateJobFromQuote</c> komutuyla yürür. Denetimin çalıştığı Jobs'ta sınanır.
    /// </summary>
    [Fact]
    public void QuotesFeatures_DoNotWriteJobsOrRevenueLines()
    {
        string[] jobWrites =
        [
            "CompanyScorecard.Application.Common.Persistence.IJobRepository",
            "CompanyScorecard.Domain.Jobs.Job",
            "CompanyScorecard.Domain.Jobs.RevenueLine",
            "CompanyScorecard.Domain.Jobs.JobCounter",
        ];
        var quotes = Types
            .InAssembly(Layers.Application)
            .That()
            .ResideInNamespace("CompanyScorecard.Application.Features.Quotes");
        quotes.GetTypes().ShouldNotBeEmpty();

        var result = quotes.ShouldNot().HaveDependencyOnAny(jobWrites).GetResult();

        result.IsSuccessful.ShouldBeTrue(Describe(result));

        // Denetimin kendisi: iş yazan Jobs işleyicisi bu bağımlılıkla yakalanır.
        var control = Types
            .InAssembly(Layers.Application)
            .That()
            .HaveName("CreateJobFromQuoteCommandHandler");
        control.GetTypes().Count().ShouldBe(1);
        control.Should().HaveDependencyOnAny(jobWrites).GetResult().IsSuccessful.ShouldBeTrue();
    }

    /// <summary>
    /// Savunma derinliği (spec 0011 review round 1 F-5): <c>CreateJobFromQuoteCommand</c> girdilerine
    /// (teklif, müşteri, tutar) güvenir; kiracı süzgeciyle yüklenip kazanılabilirliği denetlenen teklifle
    /// onu yalnız <c>WinQuoteCommandHandler</c> gönderir. Başka bir gönderici (HTTP ucu dahil) eklenirse
    /// bu test kırılır ve teklifin doğrulanması o göndericiye taşınmalıdır.
    /// </summary>
    [Fact]
    public void CreateJobFromQuote_SentOnlyByWinQuoteHandler()
    {
        // Kaynak taraması: komut async bir lambda içinde gönderilir; derleyicinin ürettiği iç içe tipleri
        // NetArchTest bağımlılık olarak görmez (TenantFilterBypassTests'teki desen).
        const string ownFolder = "src/Application/Features/Jobs/Commands/CreateJobFromQuote/";
        var mentions = TenantFilterBypassTests
            .SourceFiles()
            .Where(f => !f.RelativePath.StartsWith(ownFolder, StringComparison.Ordinal))
            .Where(f =>
                File.ReadAllText(f.FullPath)
                    .Contains("CreateJobFromQuoteCommand", StringComparison.Ordinal)
            )
            .Select(f => f.RelativePath)
            .ToList();

        mentions.ShouldBe(["src/Application/Features/Quotes/Commands/WinQuote/WinQuoteCommand.cs"]);
        var winQuote = File.ReadAllText(
            Path.Combine(TenantFilterBypassTests.RepositoryRoot(), mentions[0])
        );
        winQuote.ShouldContain("class WinQuoteCommandHandler");
        winQuote.ShouldContain("new CreateJobFromQuoteCommand(");
    }

    /// <summary>
    /// Yasak 5 (spec 0012 plan R2): Quotes özellikleri gelir planı satırı deposuna (Collections) bağımlı
    /// değildir. Denetimin çalıştığı Collections'ta sınanır.
    /// </summary>
    [Fact]
    public void QuotesFeatures_DoNotDependOnRevenueLineRepository()
    {
        const string repository =
            "CompanyScorecard.Application.Common.Persistence.IRevenueLineRepository";
        var quotes = Types
            .InAssembly(Layers.Application)
            .That()
            .ResideInNamespace("CompanyScorecard.Application.Features.Quotes");
        quotes.GetTypes().ShouldNotBeEmpty();

        var result = quotes.ShouldNot().HaveDependencyOn(repository).GetResult();

        result.IsSuccessful.ShouldBeTrue(Describe(result));
        var control = Types
            .InAssembly(Layers.Application)
            .That()
            .HaveName("CollectRevenueLineCommandHandler");
        control.GetTypes().Count().ShouldBe(1);
        control.Should().HaveDependencyOn(repository).GetResult().IsSuccessful.ShouldBeTrue();
    }

    /// <summary>
    /// Yasak 5 (spec 0012 plan R2): Collections özellikleri işi, teklifi ve iş sayacını yazmaz — iş ve
    /// teklif depolarına, <c>Job</c>/<c>Quote</c>/<c>JobCounter</c> tiplerine ve iş açan komuta bağımlı
    /// değildir; iş ve teklif bilgisini yalnız kendi deposunun okuma görünümünden alır. Denetimin çalıştığı
    /// Jobs'ta sınanır.
    /// </summary>
    [Fact]
    public void CollectionsFeatures_DoNotWriteJobsOrQuotes()
    {
        string[] foreignWrites =
        [
            "CompanyScorecard.Application.Common.Persistence.IJobRepository",
            "CompanyScorecard.Application.Common.Persistence.IQuoteRepository",
            "CompanyScorecard.Domain.Jobs.Job",
            "CompanyScorecard.Domain.Jobs.JobCounter",
            "CompanyScorecard.Domain.Quotes.Quote",
            "CompanyScorecard.Application.Features.Jobs.Commands",
            "CompanyScorecard.Application.Features.Quotes.Commands",
        ];
        var collections = Types
            .InAssembly(Layers.Application)
            .That()
            .ResideInNamespace("CompanyScorecard.Application.Features.Collections");
        collections.GetTypes().ShouldNotBeEmpty();

        var result = collections.ShouldNot().HaveDependencyOnAny(foreignWrites).GetResult();

        result.IsSuccessful.ShouldBeTrue(Describe(result));
        var control = Types
            .InAssembly(Layers.Application)
            .That()
            .HaveName("CreateJobFromQuoteCommandHandler");
        control.Should().HaveDependencyOnAny(foreignWrites).GetResult().IsSuccessful.ShouldBeTrue();
    }

    /// <summary>
    /// Spec 0019 (değişmez 1): Giderler gelir tarafına dokunmaz — gelir planı, iş, teklif, müşteri ve hedef
    /// varlıklarına ve onların depolarına bağımlı değildir; gider deposu yalnız kendi DbSet'lerine yazar.
    /// </summary>
    [Fact]
    public void ExpensesFeatures_WriteOnlyOwnEntitiesAndDoNotTouchRevenue()
    {
        string[] foreign =
        [
            "CompanyScorecard.Application.Common.Persistence.IRevenueLineRepository",
            "CompanyScorecard.Application.Common.Persistence.IJobRepository",
            "CompanyScorecard.Application.Common.Persistence.IQuoteRepository",
            "CompanyScorecard.Application.Common.Persistence.ITargetRepository",
            "CompanyScorecard.Domain.Jobs.Job",
            "CompanyScorecard.Domain.Jobs.RevenueLine",
            "CompanyScorecard.Domain.Jobs.CollectionReversal",
            "CompanyScorecard.Domain.Targets.Target",
            "CompanyScorecard.Application.Features.Collections",
            "CompanyScorecard.Application.Features.Targets",
        ];
        var expenses = Types
            .InAssembly(Layers.Application)
            .That()
            .ResideInNamespace("CompanyScorecard.Application.Features.Expenses");
        expenses.GetTypes().ShouldNotBeEmpty();
        var result = expenses.ShouldNot().HaveDependencyOnAny(foreign).GetResult();
        result.IsSuccessful.ShouldBeTrue(Describe(result));

        var repository = File.ReadAllText(
            Path.Combine(
                TenantFilterBypassTests.RepositoryRoot(),
                "src/Persistence/Repositories/ExpenseRepository.cs"
            )
        );
        DbSetWrite()
            .Matches(repository)
            .Select(m => m.Groups["set"].Value)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ShouldBe([
                "ExpenseCategories",
                "ExpenseRecurrenceSkips",
                "ExpenseRecurrences",
                "Expenses",
            ]);
        repository.ShouldNotContain("RevenueLines", Case.Sensitive);
        foreach (var write in new[] { "Attach", "ExecuteUpdate", "ExecuteDelete", "FromSql" })
        {
            repository.ShouldNotContain(write, Case.Sensitive);
        }
    }

    /// <summary>
    /// Yasak 5 (spec 0015 plan R2): Targets özellikleri yalnız kendi varlıklarını (<c>Target</c>,
    /// <c>TargetChange</c>) ve olay kaydını yazar — gelir planı satırı deposuna (Collections), başka
    /// modüllerin depolarına, varlık tiplerine ve komutlarına bağımlı değildir; gerçekleşmeyi kendi deposunun
    /// okuma görünümünden alır. Persistence tarafında hedef deposu yalnız hedef ve tarihçe kümelerine yazar,
    /// gelir planı satırlarını izlemeden okur. Denetimin çalıştığı Collections'ta sınanır.
    /// </summary>
    [Fact]
    public void TargetsFeatures_WriteOnlyOwnEntitiesAndDoNotDependOnCollections()
    {
        string[] foreign =
        [
            "CompanyScorecard.Application.Common.Persistence.IRevenueLineRepository",
            "CompanyScorecard.Application.Common.Persistence.IJobRepository",
            "CompanyScorecard.Application.Common.Persistence.IQuoteRepository",
            "CompanyScorecard.Application.Common.Persistence.ICustomerRepository",
            "CompanyScorecard.Domain.Jobs.Job",
            "CompanyScorecard.Domain.Jobs.JobCounter",
            "CompanyScorecard.Domain.Jobs.RevenueLine",
            "CompanyScorecard.Domain.Jobs.CollectionReversal",
            "CompanyScorecard.Domain.Quotes.Quote",
            "CompanyScorecard.Domain.Customers.Customer",
            "CompanyScorecard.Application.Features.Collections",
            "CompanyScorecard.Application.Features.Jobs.Commands",
            "CompanyScorecard.Application.Features.Quotes.Commands",
            "CompanyScorecard.Application.Features.Customers.Commands",
        ];
        var targets = Types
            .InAssembly(Layers.Application)
            .That()
            .ResideInNamespace("CompanyScorecard.Application.Features.Targets");
        targets.GetTypes().ShouldNotBeEmpty();

        var result = targets.ShouldNot().HaveDependencyOnAny(foreign).GetResult();

        result.IsSuccessful.ShouldBeTrue(Describe(result));

        // Denetimin kendisi: tahsilat işleyicisi gelir planı deposuna bağımlıdır ve yakalanır.
        var control = Types
            .InAssembly(Layers.Application)
            .That()
            .HaveName("CollectRevenueLineCommandHandler");
        control.GetTypes().Count().ShouldBe(1);
        control.Should().HaveDependencyOnAny(foreign).GetResult().IsSuccessful.ShouldBeTrue();

        // Kaynak taraması: hedef deposunun yazdığı DbSet'ler yalnız Targets ve TargetChanges; gelir planı
        // satırları yalnız izlenmeden (AsNoTracking) okunur.
        var repository = File.ReadAllText(
            Path.Combine(
                TenantFilterBypassTests.RepositoryRoot(),
                "src/Persistence/Repositories/TargetRepository.cs"
            )
        );
        DbSetWrite()
            .Matches(repository)
            .Select(m => m.Groups["set"].Value)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ShouldBe(["TargetChanges", "Targets"]);
        var revenueLineUses = RevenueLinesUse().Matches(repository);
        revenueLineUses.Count.ShouldBeGreaterThan(0);
        revenueLineUses.Select(m => m.Groups["next"].Value).ShouldAllBe(n => n == "AsNoTracking");
        foreach (var write in new[] { "Attach", "ExecuteUpdate", "ExecuteDelete", "FromSql" })
        {
            repository.ShouldNotContain(write, Case.Sensitive);
        }
    }

    /// <summary>
    /// Yasak 4 (spec 0016 plan R5): Scorecard özellikleri yalnız <c>IScorecardReadModel</c>'den okur — hiçbir
    /// depoya (<c>I*Repository</c>), <c>IChainTransaction</c>'a, <c>IEventLog</c>'a ya da başka bir
    /// Persistence arayüzüne ve hiçbir modülün komutlarına bağımlı değildir. Denetimin çalıştığı Targets'ta
    /// sınanır.
    /// </summary>
    [Fact]
    public void ScorecardFeatures_DependOnlyOnReadModel()
    {
        const string persistence = "CompanyScorecard.Application.Common.Persistence";
        const string readModel = persistence + ".IScorecardReadModel";
        string[] forbidden =
        [
            .. Layers
                .Application.GetTypes()
                .Where(t => t.IsInterface && t.Namespace == persistence)
                .Select(t => t.FullName!)
                .Where(n => n != readModel),
            .. Layers
                .Application.GetTypes()
                .Select(t => t.Namespace)
                .OfType<string>()
                .Where(n =>
                    n.StartsWith("CompanyScorecard.Application.Features.", StringComparison.Ordinal)
                    && n.Contains(".Commands", StringComparison.Ordinal)
                )
                .Distinct(StringComparer.Ordinal),
        ];
        forbidden.ShouldContain(persistence + ".IChainTransaction");
        forbidden.ShouldContain(persistence + ".IEventLog");
        forbidden.ShouldContain(persistence + ".ITargetRepository");
        forbidden.ShouldContain(persistence + ".IRevenueLineRepository");
        forbidden.ShouldContain(persistence + ".IQuoteRepository");
        forbidden.ShouldContain(persistence + ".IExpenseRepository");
        forbidden.ShouldNotContain(readModel);

        var scorecard = Types
            .InAssembly(Layers.Application)
            .That()
            .ResideInNamespace("CompanyScorecard.Application.Features.Scorecard");
        scorecard.GetTypes().ShouldNotBeEmpty();

        var result = scorecard.ShouldNot().HaveDependencyOnAny(forbidden).GetResult();

        result.IsSuccessful.ShouldBeTrue(Describe(result));

        // Karne işleyicisi okuma modeline bağımlıdır.
        var handler = Types
            .InAssembly(Layers.Application)
            .That()
            .HaveName("GetScorecardQueryHandler");
        handler.GetTypes().Count().ShouldBe(1);
        handler.Should().HaveDependencyOn(readModel).GetResult().IsSuccessful.ShouldBeTrue();

        // Denetimin kendisi: hedef yılı okuyan Targets işleyicisi hedef deposuna bağımlıdır ve yakalanır.
        var control = Types
            .InAssembly(Layers.Application)
            .That()
            .HaveName("GetTargetYearQueryHandler");
        control.GetTypes().Count().ShouldBe(1);
        control.Should().HaveDependencyOnAny(forbidden).GetResult().IsSuccessful.ShouldBeTrue();
    }

    /// <summary>
    /// Yasak 4, değişmez 4 (spec 0016 plan R5): <c>IScorecardReadModel</c> yalnız okuma metotları taşır
    /// (<c>Get…Async</c>, varlık sorusu <c>Has…Async</c>; özellik, olay, ekleyen/değiştiren/silen/kaydeden
    /// metot yok). Persistence uygulaması hiçbir <c>DbSet</c>'e yazmaz, <c>SaveChanges</c> çağırmaz, ham SQL
    /// ve filtre atlama kullanmaz, her kümeyi izlenmeden (<c>AsNoTracking</c>) okur ve devrettiği depolarda
    /// yalnız sahibi modülün okumalarını çağırır.
    /// </summary>
    [Fact]
    public void ScorecardReadModel_HasOnlyReadMembers()
    {
        var contract = Layers.Application.GetType(
            "CompanyScorecard.Application.Common.Persistence.IScorecardReadModel",
            throwOnError: true
        )!;
        contract.GetProperties().ShouldBeEmpty();
        contract.GetEvents().ShouldBeEmpty();
        var methods = contract.GetMethods();
        methods.ShouldNotBeEmpty();
        foreach (var method in methods)
        {
            ReadMethodName().IsMatch(method.Name).ShouldBeTrue($"{method.Name} bir okuma değil");
            (
                method.ReturnType.IsGenericType
                && method.ReturnType.GetGenericTypeDefinition() == typeof(Task<>)
            ).ShouldBeTrue($"{method.Name} bir değer okumalı");
        }

        var implementation = Layers.Persistence.GetType(
            "CompanyScorecard.Persistence.Repositories.ScorecardReadModel",
            throwOnError: true
        )!;
        contract.IsAssignableFrom(implementation).ShouldBeTrue();

        var source = File.ReadAllText(
            Path.Combine(
                TenantFilterBypassTests.RepositoryRoot(),
                "src/Persistence/Repositories/ScorecardReadModel.cs"
            )
        );
        DbSetWrite().IsMatch(source).ShouldBeFalse("karne hiçbir kümeye yazmaz");
        foreach (
            var write in new[]
            {
                "SaveChanges",
                "Attach",
                "ExecuteUpdate",
                "ExecuteDelete",
                "FromSql",
                "SqlQuery",
                "IgnoreQueryFilters",
                "BeginTransaction",
            }
        )
        {
            source.ShouldNotContain(write, Case.Sensitive);
        }

        var setUses = DbSetUse().Matches(source);
        setUses.Count.ShouldBeGreaterThan(0);
        setUses.Select(m => m.Groups["next"].Value).ShouldAllBe(n => n == "AsNoTracking");

        // Devredilen depolarda yalnız sahibi modülün okumaları çağrılır.
        DelegatedCall()
            .Matches(source)
            .Select(m => m.Groups["method"].Value)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ShouldBe(["GetSummaryAsync", "GetYearAsync", "ListOpenAsync"]);
    }

    /// <summary>
    /// Yasak 4 ve 5 (spec 0033 plan R2, ADR-0011): süresiz planın uzatması karneyi yazar yapmaz. Scorecard özellikleri
    /// uzatma komutuna, Jobs'un komutlarına ve davranışına, iş deposuna ve zincir transaction'ına bağımlı değildir. Uzatma
    /// komutunu yalnız Jobs'un pipeline davranışı ve haftalık özetin kurum kapsamındaki sistem eylemi (spec 0038,
    /// ADR-0012) gönderir (kaynak taraması: HTTP ucu ya da başka gönderici yok); komut
    /// alan taşımaz (kurum kimliği istekten gelmez, yasak 6) ve rollü istek değildir (sistem eylemi); davranış
    /// yetkilendirmeden sonra kaydedilir.
    /// </summary>
    [Fact]
    public void Scorecard_DoesNotWrite()
    {
        const string command =
            "CompanyScorecard.Application.Features.Jobs.Commands.ExtendOpenEndedPlans.ExtendOpenEndedPlansCommand";
        string[] writes =
        [
            command,
            "CompanyScorecard.Application.Features.Jobs.Commands",
            "CompanyScorecard.Application.Features.Jobs.Behaviors",
            "CompanyScorecard.Application.Common.Persistence.IJobRepository",
            "CompanyScorecard.Application.Common.Persistence.IChainTransaction",
        ];
        var scorecard = Types
            .InAssembly(Layers.Application)
            .That()
            .ResideInNamespace("CompanyScorecard.Application.Features.Scorecard");
        scorecard.GetTypes().ShouldNotBeEmpty();

        var result = scorecard.ShouldNot().HaveDependencyOnAny(writes).GetResult();

        result.IsSuccessful.ShouldBeTrue(Describe(result));

        // Denetimin kendisi: uzatmayı yazan Jobs işleyicisi bu bağımlılıkla yakalanır.
        var control = Types
            .InAssembly(Layers.Application)
            .That()
            .HaveName("ExtendOpenEndedPlansCommandHandler");
        control.GetTypes().Count().ShouldBe(1);
        control.Should().HaveDependencyOnAny(writes).GetResult().IsSuccessful.ShouldBeTrue();

        // Komutu yalnız davranış ve haftalık özetin kurum kapsamındaki sistem eylemi gönderir (ADR-0012: özet rakamları
        // karneyle birebir olsun diye önce kurum için uzatır; async gövde: kaynak taraması, CreateJobFromQuote deseni).
        const string ownFolder = "src/Application/Features/Jobs/Commands/ExtendOpenEndedPlans/";
        const string behavior =
            "src/Application/Features/Jobs/Behaviors/OpenEndedHorizonBehavior.cs";
        const string weeklySummary =
            "src/Application/Features/Notifications/RunWeeklySummaries/WeeklySummaryOrganizationRun.cs";
        var mentions = TenantFilterBypassTests
            .SourceFiles()
            .Where(f => !f.RelativePath.StartsWith(ownFolder, StringComparison.Ordinal))
            .Where(f =>
                File.ReadAllText(f.FullPath)
                    .Contains("ExtendOpenEndedPlansCommand", StringComparison.Ordinal)
            )
            .Select(f => f.RelativePath)
            .ToList();
        mentions.Order(StringComparer.Ordinal).ShouldBe([behavior, weeklySummary]);
        File.ReadAllText(Path.Combine(TenantFilterBypassTests.RepositoryRoot(), behavior))
            .ShouldContain("new ExtendOpenEndedPlansCommand()");
        File.ReadAllText(Path.Combine(TenantFilterBypassTests.RepositoryRoot(), weeklySummary))
            .ShouldContain("new ExtendOpenEndedPlansCommand()");

        // Alansız, rolsüz sistem komutu.
        var type = Layers.Application.GetType(command, throwOnError: true)!;
        type.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Where(p => p.Name != "EqualityContract")
            .ShouldBeEmpty();
        type.GetConstructors().SelectMany(c => c.GetParameters()).ShouldBeEmpty();
        typeof(NArchitecture.Core.Application.Pipelines.Authorization.ISecuredRequest)
            .IsAssignableFrom(type)
            .ShouldBeFalse();

        // Kayıt sırası: yetki → kayan ufuk → doğrulama.
        var registration = File.ReadAllText(
            Path.Combine(
                TenantFilterBypassTests.RepositoryRoot(),
                "src/Application/ApplicationServiceRegistration.cs"
            )
        );
        var authorization = registration.IndexOf(
            "AddOpenBehavior(typeof(AuthorizationBehavior<,>))",
            StringComparison.Ordinal
        );
        var horizon = registration.IndexOf(
            "AddOpenBehavior(typeof(OpenEndedHorizonBehavior<,>))",
            StringComparison.Ordinal
        );
        authorization.ShouldBeGreaterThanOrEqualTo(0);
        horizon.ShouldBeGreaterThan(authorization);
    }

    [GeneratedRegex(@"^(Get|Has)[A-Z]\w*Async$")]
    private static partial Regex ReadMethodName();

    [GeneratedRegex(@"dbContext\s*\.\s*(?<set>\w+)\s*\.\s*(?<next>\w+)")]
    private static partial Regex DbSetUse();

    [GeneratedRegex(@"\b(quotes|lines|targets)\s*\.\s*(?<method>\w+)\s*\(")]
    private static partial Regex DelegatedCall();

    [GeneratedRegex(
        @"dbContext\s*\.\s*(?<set>\w+)\s*\.\s*(Add|AddRange|Update|UpdateRange|Remove|RemoveRange)\s*\("
    )]
    private static partial Regex DbSetWrite();

    [GeneratedRegex(@"\.\s*RevenueLines\s*\.\s*(?<next>\w+)")]
    private static partial Regex RevenueLinesUse();

    /// <summary>
    /// Değişmez 1 (BR-9; spec 0012 Req 10, AC-6): gerçekleşme elle yazılamaz. Hiçbir istek tipinde (komut,
    /// sorgu, API istek gövdesi, controller parametresi) gerçekleşme alanı yoktur; satır yalnız
    /// <c>CollectRevenueLineCommand</c>'ın işleyicisinde tahsil edilir (ve geliştirme tohumunda); gelir
    /// planı ucunun yazma istekleri tahsilat ve tahsilatı geri almadır (spec 0014, Supersedes 0012/AC-6).
    /// Geri alma gerçekleşmeyi yazmaz: satırın tahsilat bilgisini kaldırır; gerçekleşme yalnız geçerli
    /// tahsilatlardan hesaplanır.
    /// </summary>
    [Fact]
    public void NoEndpointWritesActual()
    {
        var requestTypes = Layers
            .Application.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && typeof(IBaseRequest).IsAssignableFrom(t))
            .Concat(
                Layers
                    .WebApi.GetTypes()
                    .Where(t =>
                        t.Namespace == "CompanyScorecard.WebAPI.Contracts"
                        && t.Name.EndsWith("Request", StringComparison.Ordinal)
                    )
            )
            .ToList();
        requestTypes.ShouldContain(t => t.Name == "CollectRevenueLineCommand");
        requestTypes.ShouldContain(t => t.Name == "CollectRequest");
        // Spec 0014 PB-1: geri alma istekleri de taramaya girer (review round 1 F-4).
        requestTypes.ShouldContain(t => t.Name == "ReverseCollectionCommand");
        requestTypes.ShouldContain(t => t.Name == "ReverseCollectionRequest");
        var controllerParameters = Layers
            .WebApi.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t))
            .SelectMany(t =>
                t.GetMethods(
                    BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly
                )
            )
            .SelectMany(m => m.GetParameters())
            .Select(p => $"{p.Member.DeclaringType?.Name}.{p.Member.Name}({p.Name})");

        var offending = requestTypes
            .SelectMany(t =>
                t.GetProperties(
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
                    )
                    .Select(p => $"{t.Name}.{p.Name}")
                    .Concat(
                        t.GetConstructors()
                            .SelectMany(c => c.GetParameters())
                            .Select(p => $"{t.Name}({p.Name})")
                    )
            )
            .Concat(controllerParameters)
            .Where(IsActualIdentifier)
            .ToList();

        offending.ShouldBeEmpty("Gerçekleşme yalnız tahsilattan oluşur (değişmez 1)");

        // Satırı tahsil eden tek yol tahsilat komutudur (kaynak taraması; tohum yalnız geliştirme verisi).
        string[] allowed =
        [
            "src/Application/Features/Collections/Commands/CollectRevenueLine/CollectRevenueLineCommand.cs",
            "src/Persistence/Seed/DevelopmentDataSeeder.cs",
        ];
        var collectors = TenantFilterBypassTests
            .SourceFiles()
            .Where(f => !f.RelativePath.StartsWith("src/Domain/", StringComparison.Ordinal))
            .Where(f => CollectCall().IsMatch(File.ReadAllText(f.FullPath)))
            .Select(f => f.RelativePath)
            .Order(StringComparer.Ordinal)
            .ToList();
        collectors.ShouldBe(allowed);

        // Gelir planı ucunun yazma istekleri tahsilat ve tahsilatı geri almadır (spec 0014, Supersedes
        // 0012/AC-6); geri alma gerçekleşmeyi yazmaz, satırın tahsilat bilgisini kaldırır.
        var writes = Layers
            .WebApi.GetTypes()
            .Where(t => t.Name == "RevenueLinesController")
            .SelectMany(t =>
                t.GetMethods(
                    BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly
                )
            )
            .Where(m =>
                m.GetCustomAttributes()
                    .Any(a =>
                        a
                            is HttpPostAttribute
                                or HttpPutAttribute
                                or HttpPatchAttribute
                                or HttpDeleteAttribute
                    )
            )
            .Select(m => m.Name)
            .ToList();
        writes.ShouldBe(["Collect", "ReverseCollection"]);
    }

    private static bool IsActualIdentifier(string name)
    {
        var lower = name.ToLowerInvariant();
        return lower.Contains("actual", StringComparison.Ordinal)
            || lower.Contains("realiz", StringComparison.Ordinal)
            || lower.Contains("gerceklesme", StringComparison.Ordinal)
            || lower.Contains("gerçekleşme", StringComparison.Ordinal);
    }

    [GeneratedRegex(@"\.Collect\s*\(")]
    private static partial Regex CollectCall();

    private static bool IsOrganizationIdentifier(string name)
    {
        var lower = name.ToLowerInvariant();
        return lower.Contains("organizationid", StringComparison.Ordinal)
            || lower.Contains("orgid", StringComparison.Ordinal)
            || lower.Contains("tenantid", StringComparison.Ordinal)
            || lower.Contains("organization_id", StringComparison.Ordinal);
    }

    private static string Describe(TestResult result) =>
        "İhlal eden tipler: " + string.Join(", ", result.FailingTypeNames ?? []);
}
