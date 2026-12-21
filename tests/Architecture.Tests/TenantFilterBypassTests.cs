using System.Text.RegularExpressions;

namespace CompanyScorecard.Architecture.Tests;

/// <summary>
/// ADR-0006, ADR-0008, ADR-0010, ADR-0012 ve ADR-0014: kiracı filtresi yalnız <c>IUserCredentialLookup.FindByEmailAsync</c>,
/// <c>IInvitationLookup</c> (davet bağlantısı, bekleyen davet e-postası), <c>IQuoteShareLinkLookup</c> (müşteri
/// teklif bağlantısı), <c>IOrganizationDirectory</c> (zamanlanmış haftalık özetin kurum listesi: yalnız kimlik ve saat
/// dilimi) ve <c>IRefreshSessionLookup</c> (yenileme token'ı özetiyle zincir: yalnız zincir kimliği ve kurum) içinde
/// atlanır; ham SQL ile filtre atlanmaz (<c>docs/conventions.md</c>, Known traps).
/// </summary>
public sealed partial class TenantFilterBypassTests
{
    private const string CredentialFile = "src/Persistence/Repositories/UserCredentialLookup.cs";
    private const string InvitationFile = "src/Persistence/Repositories/InvitationLookup.cs";
    private const string ShareLinkFile = "src/Persistence/Repositories/QuoteShareLinkLookup.cs";
    private const string DirectoryFile = "src/Persistence/Repositories/OrganizationDirectory.cs";
    private const string RefreshSessionFile =
        "src/Persistence/Repositories/RefreshSessionLookup.cs";

    [Fact]
    public void IgnoreQueryFilters_UsedOnlyInTheFiveLookups()
    {
        var hits = SourceFiles()
            .Where(f =>
                File.ReadAllText(f.FullPath)
                    .Contains("IgnoreQueryFilters", StringComparison.Ordinal)
            )
            .Select(f => f.RelativePath)
            .Order(StringComparer.Ordinal)
            .ToList();

        hits.ShouldBe([
            InvitationFile,
            DirectoryFile,
            ShareLinkFile,
            RefreshSessionFile,
            CredentialFile,
        ]);
        var credential = File.ReadAllText(Path.Combine(RepositoryRoot(), CredentialFile));
        IgnoreQueryFiltersCall().Count(credential).ShouldBe(1, "ADR-0006 istisnası tek çağrıdır");
        credential.ShouldContain("FindByEmailAsync");
        var invitation = File.ReadAllText(Path.Combine(RepositoryRoot(), InvitationFile));
        IgnoreQueryFiltersCall()
            .Count(invitation)
            .ShouldBe(3, "ADR-0008: davet + kurum adı birleşimi, bekleyen e-posta");
        invitation.ShouldContain("FindByTokenHashAsync");
        invitation.ShouldContain("IsEmailPendingAsync");
        var shareLink = File.ReadAllText(Path.Combine(RepositoryRoot(), ShareLinkFile));
        IgnoreQueryFiltersCall()
            .Count(shareLink)
            .ShouldBe(1, "ADR-0010: müşteri bağlantısı özetiyle tek arama");
        shareLink.ShouldContain("FindByTokenHashAsync");
        var directory = File.ReadAllText(Path.Combine(RepositoryRoot(), DirectoryFile));
        IgnoreQueryFiltersCall()
            .Count(directory)
            .ShouldBe(1, "ADR-0012: kurum listesi tek çağrıdır");
        directory.ShouldContain("new OrganizationSchedule(o.Id, o.TimeZoneId)");
        DirectoryProjection()
            .Matches(directory)
            .Count.ShouldBe(1, "ADR-0012: yalnız kimlik ve saat dilimi döner");
        var refreshSession = File.ReadAllText(Path.Combine(RepositoryRoot(), RefreshSessionFile));
        IgnoreQueryFiltersCall()
            .Count(refreshSession)
            .ShouldBe(1, "ADR-0014: yenileme token'ı özetiyle tek arama");
        refreshSession.ShouldContain("FindByTokenHashAsync");
        refreshSession.ShouldContain("new RefreshSessionKey(s.Id, s.OrganizationId)");
        DirectoryProjection()
            .Matches(refreshSession)
            .Count.ShouldBe(1, "ADR-0014: yalnız zincir kimliği ve kurum döner");
    }

    [Fact]
    public void RawSql_NotUsedInSource()
    {
        var hits = SourceFiles()
            .Where(f =>
                !f.RelativePath.StartsWith("src/Persistence/Migrations/", StringComparison.Ordinal)
            )
            .Where(f => RawSqlCall().IsMatch(File.ReadAllText(f.FullPath)))
            .Select(f => f.RelativePath)
            .ToList();

        hits.ShouldBeEmpty("ham SQL kiracı filtresini atlar; yalnız ADR ile");
    }

    internal static IEnumerable<(string FullPath, string RelativePath)> SourceFiles()
    {
        var root = RepositoryRoot();
        var src = Path.Combine(root, "src");
        var files = Directory
            .EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Select(f =>
                (FullPath: f, RelativePath: Path.GetRelativePath(root, f).Replace('\\', '/'))
            )
            .Where(f => !f.RelativePath.Contains("/bin/", StringComparison.Ordinal))
            .Where(f => !f.RelativePath.Contains("/obj/", StringComparison.Ordinal))
            .ToList();
        files.Count.ShouldBeGreaterThan(10, "kaynak dosyalar bulunamadı");
        return files;
    }

    internal static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (
            directory is not null
            && !File.Exists(Path.Combine(directory.FullName, "CompanyScorecard.sln"))
        )
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repo kökü bulunamadı.");
    }

    [GeneratedRegex(@"\.Select\s*\(")]
    private static partial Regex DirectoryProjection();

    [GeneratedRegex(@"\.IgnoreQueryFilters\s*\(")]
    private static partial Regex IgnoreQueryFiltersCall();

    [GeneratedRegex(
        @"\b(FromSql|FromSqlRaw|FromSqlInterpolated|SqlQuery|SqlQueryRaw|ExecuteSql|ExecuteSqlRaw|ExecuteSqlInterpolated)\b|\bDapper\b"
    )]
    private static partial Regex RawSqlCall();
}
