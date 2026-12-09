using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;
using NetArchTest.Rules;

namespace CompanyScorecard.Architecture.Tests;

/// <summary><c>docs/architecture.md</c> → Forbidden dependencies 1, 2, 3, 5 (Quotes → Jobs) ve 6.</summary>
public sealed class ForbiddenDependencyTests
{
    private static readonly string[] Infrastructure =
    [
        "Microsoft.EntityFrameworkCore",
        "Npgsql",
        "Microsoft.AspNetCore",
        "Microsoft.IdentityModel",
        "System.IdentityModel",
        "MailKit",
        "ClosedXML",
        "DocumentFormat.OpenXml",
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
