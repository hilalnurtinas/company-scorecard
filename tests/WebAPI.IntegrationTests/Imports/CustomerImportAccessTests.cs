using System.Net;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.TestSupport.Import;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

namespace CompanyScorecard.WebAPI.IntegrationTests.Imports;

/// <summary>
/// Spec 0021 — AC-8: Finans ve Görüntüleyici 403, oturumsuz 401; aktarım yalnız kendi kurumuna yazar; yetkili
/// kişi, e-posta, telefon ve dosya adı loglarda, olay kaydında ve hata iletilerinde geçmez (KVKK, Req 11).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class CustomerImportAccessTests(ApiFactory factory)
{
    private static byte[] ValidFile(string title) =>
        XlsxBuilder.Build([ImportRequests.Headers, [title, null, null, null, null]]);

    [Fact]
    public async Task FinanceViewerAnonymous_Rejected_NothingWritten()
    {
        using var client = factory.CreateClient();
        var owner = await factory.AddTenantAsync(
            $"Aktarım Yetki {CustomerRequests.NewToken()}",
            UserRole.Owner
        );
        var file = ValidFile("Yetkisiz Kart");
        foreach (var role in new[] { UserRole.Finance, UserRole.Viewer })
        {
            var user = await factory.AddUserAsync(owner, $"Aktarım {role}", role);
            var token = await client.TokenForAsync(factory, user);
            using (var template = await client.TemplateAsync(token))
            {
                await template.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
            }

            using (var preview = await client.PreviewAsync(token, file))
            {
                await preview.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
            }

            using var import = await client.ImportAsync(token, file);
            await import.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
        }

        using (var anonymous = await client.ImportAsync(null, file))
        {
            anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        using (var anonymousTemplate = await client.TemplateAsync(null))
        {
            anonymousTemplate.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        (await factory.CustomerCountAsync(owner)).ShouldBe(0);
    }

    [Fact]
    public async Task SalesImport_OwnTenantOnly_PersonalDataNotLogged()
    {
        using var client = factory.CreateClient();
        var marker = CustomerRequests.NewToken();
        var owner = await factory.AddTenantAsync($"Aktarım KVKK {marker}", UserRole.Owner);
        var sales = await factory.AddUserAsync(owner, "Aktarım Satış", UserRole.Sales);
        var other = await factory.AddTenantAsync($"Aktarım Diğer {marker}", UserRole.Owner);
        var salesToken = await client.TokenForAsync(factory, sales);

        // Hatalı e-posta ve telefon değerleri hata iletisinde tekrar edilmez.
        var bad = XlsxBuilder.Build([
            ImportRequests.Headers,
            [$"Kişisel {marker}", $"Yetkili{marker}", $"bozuk{marker}", $"tel{marker}", null],
        ]);
        var preview = await client.PreviewOkAsync(salesToken, bad);
        preview.Errors().ShouldAllBe(e => !e.Contains(marker));

        var good = XlsxBuilder.Build([
            ImportRequests.Headers,
            [
                $"Kişisel {marker}",
                $"Yetkili {marker}",
                $"k{marker}@ornek.example",
                "0532 111 22 33",
                null,
            ],
        ]);
        using var response = await client.ImportAsync(salesToken, good, $"gizli-{marker}.xlsx");
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());

        (await factory.CustomerCountAsync(owner)).ShouldBe(1);
        (await factory.CustomerCountAsync(other)).ShouldBe(0);
        var events = await factory.ImportEventsAsync(owner);
        events.ShouldHaveSingleItem().UserId.ShouldBe(sales.UserId);
        (await factory.ImportEventsAsync(other)).ShouldBeEmpty();
        factory.CapturedLogs.ShouldAllBe(line =>
            !line.Contains($"Yetkili {marker}")
            && !line.Contains($"k{marker}@ornek.example")
            && !line.Contains($"gizli-{marker}")
            && !line.Contains($"bozuk{marker}")
        );
    }

    // Review 1 M-3: dosya istek süresince geçici diske yazılmaz (ASP.NET form tamponu kullanılmaz).
    [Fact]
    public async Task Upload_NoTemporaryFileOnDisk()
    {
        using var client = factory.CreateClient();
        var owner = await factory.AddTenantAsync(
            $"Aktarım Disk {CustomerRequests.NewToken()}",
            UserRole.Owner
        );
        var token = await client.TokenForAsync(factory, owner);
        var directory = Environment.GetEnvironmentVariable("ASPNETCORE_TEMP") ?? Path.GetTempPath();
        var before = Directory
            .GetFiles(directory, "ASPNETCORE_*")
            .ToHashSet(StringComparer.Ordinal);

        // 64 KB'tan büyük geçerli dosya: tanınmayan sütunda uzun rastgele metin (form tamponu 64 KB'ta diske geçerdi).
        var random = new Random(21);
        string Filler() =>
            new([.. Enumerable.Range(0, 30_000).Select(_ => (char)('a' + random.Next(26)))]);
        var file = XlsxBuilder.Build([
            ["Unvan", "Not"],
            .. Enumerable
                .Range(1, 60)
                .Select(i => (IReadOnlyList<object?>)[$"Disk {i}", new XlsxInline(Filler())]),
        ]);
        file.Length.ShouldBeGreaterThan(64 * 1024);

        // İstek sürerken geçici dizin yoklanır (izleyici olayları macOS'ta gecikir; review 2 R2-I-2).
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var request = client.PreviewAsync(token, file);
        var polls = 0;
        do
        {
            seen.UnionWith(
                Directory.GetFiles(directory, "ASPNETCORE_*").Where(f => !before.Contains(f))
            );
            polls++;
            await Task.Delay(1);
        } while (!request.IsCompleted);

        polls.ShouldBeGreaterThan(0);

        using var response = await request;
        seen.ShouldBeEmpty();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    // Review 1 M-2: 5 MB'ı aşan dosya 400 "Dosya 5 MB'tan büyük."; yetkisiz rol önce 403 alır. Not (review 2 R2-I-1):
    // TestHost gövde sınırını uygulamaz; bu test 5 MB okuma sınırını sınar. 6 MB üstündeki Kestrel 413 yolu
    // (BadHttpRequestException → aynı ileti) test ortamında kurulamaz; denetleyicide eşleme kod incelemesiyle doğrulandı.
    [Fact]
    public async Task OversizedBody_RejectedAsTooLarge_ForbiddenRoleGets403()
    {
        using var client = factory.CreateClient();
        var owner = await factory.AddTenantAsync(
            $"Aktarım Büyük {CustomerRequests.NewToken()}",
            UserRole.Owner
        );
        var ownerToken = await client.TokenForAsync(factory, owner);
        var viewer = await factory.AddUserAsync(owner, "Aktarım Görüntüleyici", UserRole.Viewer);
        var viewerToken = await client.TokenForAsync(factory, viewer);
        var big = new byte[7 * 1024 * 1024];
        Random.Shared.NextBytes(big);

        using (var response = await client.PreviewAsync(ownerToken, big))
        {
            (await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "import.file_rejected"))
                .GetProperty("title")
                .GetString()
                .ShouldBe("Dosya 5 MB'tan büyük.");
        }

        using var forbidden = await client.ImportAsync(viewerToken, big);
        await forbidden.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
    }
}
