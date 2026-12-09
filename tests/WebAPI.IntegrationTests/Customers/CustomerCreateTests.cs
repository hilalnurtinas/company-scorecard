using System.Net;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

namespace CompanyScorecard.WebAPI.IntegrationTests.Customers;

/// <summary>Spec 0005 — AC-1 (oluşturma, düzeltilmiş saklama) ve AC-2 (alan kuralları ve sınırlar).</summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class CustomerCreateTests(ApiFactory factory)
{
    [Fact]
    public async Task CreateCustomer_TitleOnly_Created()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();

        foreach (var user in new[] { factory.TenantA, factory.TenantASales })
        {
            var session = await client.TokenForAsync(factory, user);
            var title = $"Yalın Kart {user.Role} {token}";

            using var response = await client.CreateCustomerAsync(session, new { title });

            response.StatusCode.ShouldBe(HttpStatusCode.Created);
            response.Headers.Location.ShouldNotBeNull();
            var created = await response.ReadElementAsync();
            created.GetProperty("title").GetString().ShouldBe(title);
            created.OptionalString("contactName").ShouldBeNull();
            created.OptionalString("email").ShouldBeNull();
            created.OptionalString("phone").ShouldBeNull();
            created.Tags().ShouldBeEmpty();
            created.Version().ShouldBeGreaterThan(0u);

            var stored = await client.GetCustomerOkAsync(session, created.Id());
            stored.GetProperty("title").GetString().ShouldBe(title);
            stored.Version().ShouldBe(created.Version());
        }

        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var page = await client.ListCustomersOkAsync(owner, search: token);
        page.Total().ShouldBe(2);
        page.Titles().ShouldBe([$"Yalın Kart owner {token}", $"Yalın Kart sales {token}"]);
    }

    [Fact]
    public async Task CreateCustomer_AllFields_StoredNormalized()
    {
        using var client = factory.CreateClient();
        var session = await client.TokenForAsync(factory, factory.TenantASales);
        var token = CustomerRequests.NewToken();

        var created = await client.CreateCustomerOkAsync(
            session,
            new
            {
                title = $"   Çınar \t  Mimarlık   {token} ",
                contactName = "  Gülşen    Işık ",
                email = "  gulsen@cinar-mimarlik.example ",
                phone = " +90  (532) 555  01 02 ",
                tags = new[]
                {
                    " Mimarlık ",
                    "MİMARLIK",
                    "mimarlık",
                    "  Öncelikli   müşteri ",
                    "  ",
                },
            }
        );

        var stored = await client.GetCustomerOkAsync(session, created.Id());
        foreach (var customer in new[] { created, stored })
        {
            customer.GetProperty("title").GetString().ShouldBe($"Çınar Mimarlık {token}");
            customer.OptionalString("contactName").ShouldBe("Gülşen Işık");
            customer.OptionalString("email").ShouldBe("gulsen@cinar-mimarlik.example");
            customer.OptionalString("phone").ShouldBe("+90 (532) 555 01 02");
            customer.Tags().ShouldBe(["Mimarlık", "Öncelikli müşteri"]);
        }

        // Kart listede düzeltilmiş unvanıyla bulunur.
        var page = await client.ListCustomersOkAsync(session, search: token);
        page.Titles().ShouldBe([$"Çınar Mimarlık {token}"]);
    }

    /// <summary>
    /// AC-2: her red 400 + o alan için <c>errors</c> girdisi ve hiçbir şey kaydedilmez; sınır değerleri
    /// kabul edilir (201).
    /// </summary>
    [Theory]
    [MemberData(nameof(FieldCases))]
    public async Task CreateCustomer_InvalidField_RejectedWithFieldError(
        string @case,
        string field,
        bool accepted
    )
    {
        using var client = factory.CreateClient();
        var session = await client.TokenForAsync(factory, factory.TenantA);
        var token = CustomerRequests.NewToken();
        var body = Body(@case, token);

        using var response = await client.CreateCustomerAsync(session, body);

        var page = await client.ListCustomersOkAsync(session, search: token);
        if (accepted)
        {
            response.StatusCode.ShouldBe(
                HttpStatusCode.Created,
                await response.Content.ReadAsStringAsync()
            );
            page.Total().ShouldBe(1);
            return;
        }

        var problem = await response.ShouldBeProblemAsync(
            HttpStatusCode.BadRequest,
            "request.validation_failed"
        );
        var errors = problem.GetProperty("errors");
        errors.TryGetProperty(field, out var messages).ShouldBeTrue(errors.ToString());
        messages.GetArrayLength().ShouldBeGreaterThan(0);
        messages.EnumerateArray().ShouldAllBe(m => !string.IsNullOrWhiteSpace(m.GetString()));
        errors.EnumerateObject().Select(e => e.Name).ShouldBe([field]);
        page.Total().ShouldBe(0, "reddedilen kart kaydedilmez");
    }

    public static TheoryData<string, string, bool> FieldCases() =>
        new()
        {
            { "title-blank", "title", false },
            { "title-whitespace", "title", false },
            { "title-201", "title", false },
            { "contact-101", "contactName", false },
            { "email-255", "email", false },
            { "email-malformed", "email", false },
            { "phone-6-digits", "phone", false },
            { "phone-letters", "phone", false },
            { "tags-11", "tags", false },
            { "tag-31", "tags", false },
            { "title-200", "title", true },
            { "contact-100", "contactName", true },
            { "email-254", "email", true },
            { "phone-30", "phone", true },
            { "tag-30", "tags", true },
            { "phone-7-digits", "phone", true },
            { "tags-10", "tags", true },
        };

    /// <summary>Her gövde belirteci etiket ya da yetkili alanında taşır (aramayla "kaydedilmedi" kanıtı).</summary>
    private static Dictionary<string, object?> Body(string @case, string token)
    {
        var body = new Dictionary<string, object?>
        {
            ["title"] = $"Sınır {@case} {token}",
            ["tags"] = new[] { token },
        };
        switch (@case)
        {
            case "title-blank":
                body["title"] = "";
                break;
            case "title-whitespace":
                body["title"] = "   \t  ";
                break;
            case "title-201":
                body["title"] = token + new string('u', 201 - token.Length);
                break;
            case "title-200":
                body["title"] = token + new string('u', 200 - token.Length);
                break;
            case "contact-101":
                body["contactName"] = new string('k', 101);
                break;
            case "contact-100":
                body["contactName"] = new string('k', 100);
                break;
            case "email-255":
                body["email"] = Email(255);
                break;
            case "email-254":
                body["email"] = Email(254);
                break;
            case "email-malformed":
                body["email"] = "ad@@alan.example";
                break;
            case "phone-6-digits":
                body["phone"] = "+90 (12) 34";
                break;
            case "phone-letters":
                body["phone"] = "0532 ABC 12 34";
                break;
            case "phone-30":
                body["phone"] = "+90 (532) 555-01-02 " + new string('1', 10);
                break;
            case "phone-7-digits":
                body["phone"] = "(123) 45-67";
                break;
            case "tags-11":
                body["tags"] = Tags(token, 11, 8);
                break;
            case "tags-10":
                body["tags"] = Tags(token, 10, 8);
                break;
            case "tag-31":
                body["tags"] = new[] { token + new string('t', 31 - token.Length) };
                body["contactName"] = $"Etiket Kişisi {token}";
                break;
            case "tag-30":
                body["tags"] = new[] { token + new string('t', 30 - token.Length) };
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(@case));
        }

        if (@case is "title-blank" or "title-whitespace")
        {
            body["contactName"] = $"Unvansız {token}";
        }

        return body;
    }

    private static string[] Tags(string token, int count, int length) =>
        [token, .. Enumerable.Range(1, count - 1).Select(i => $"e{i}".PadRight(length, 'x'))];

    private static string Email(int length)
    {
        const string domain = "@sinir-test.example";
        return new string('e', length - domain.Length) + domain;
    }
}
