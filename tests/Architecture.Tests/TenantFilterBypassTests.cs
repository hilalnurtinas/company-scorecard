using System.Text.RegularExpressions;

namespace CompanyScorecard.Architecture.Tests;

/// <summary>
/// ADR-0006: kiracı filtresi yalnız <c>IUserCredentialLookup.FindByEmailAsync</c> içinde atlanır; ham
/// SQL ile filtre atlanmaz (<c>docs/conventions.md</c>, Known traps).
/// </summary>
public sealed partial class TenantFilterBypassTests
{
    private const string AllowedFile = "src/Persistence/Repositories/UserCredentialLookup.cs";

    [Fact]
    public void IgnoreQueryFilters_UsedOnlyInUserCredentialLookup()
    {
        var hits = SourceFiles()
            .Where(f =>
                File.ReadAllText(f.FullPath)
                    .Contains("IgnoreQueryFilters", StringComparison.Ordinal)
            )
            .Select(f => f.RelativePath)
            .ToList();

        hits.ShouldBe([AllowedFile]);
        var allowed = File.ReadAllText(Path.Combine(RepositoryRoot(), AllowedFile));
        IgnoreQueryFiltersCall().Count(allowed).ShouldBe(1, "istisna tek bir çağrıdır");
        allowed.ShouldContain("FindByEmailAsync");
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

    [GeneratedRegex(@"\.IgnoreQueryFilters\s*\(")]
    private static partial Regex IgnoreQueryFiltersCall();

    [GeneratedRegex(
        @"\b(FromSql|FromSqlRaw|FromSqlInterpolated|SqlQuery|SqlQueryRaw|ExecuteSql|ExecuteSqlRaw|ExecuteSqlInterpolated)\b|\bDapper\b"
    )]
    private static partial Regex RawSqlCall();
}
