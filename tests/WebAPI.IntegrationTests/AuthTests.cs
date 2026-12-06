using System.Net;
using System.Text.Json;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.IdentityModel.JsonWebTokens;

namespace CompanyScorecard.WebAPI.IntegrationTests;

[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class AuthTests(ApiFactory factory)
{
    private const string InvalidCredentialsTitle = "E-posta ya da parola hatalı.";

    [Fact]
    public async Task Login_ValidCredentials_ReturnsToken()
    {
        using var client = factory.CreateClient();

        using var response = await client.LoginAsync(
            factory.TenantA.Email.ToUpperInvariant(),
            factory.Password
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var json = await response.ReadJsonAsync();
        var token = json.RootElement.GetProperty("accessToken").GetString();
        token.ShouldNotBeNullOrWhiteSpace();
        var expiresAt = json.RootElement.GetProperty("expiresAt").GetDateTimeOffset();
        expiresAt.ShouldBe(factory.Clock.GetUtcNow().AddMinutes(15));

        var jwt = new JsonWebToken(token);
        jwt.GetClaim("org_id").Value.ShouldBe(factory.TenantA.OrganizationId.ToString());
        jwt.GetClaim("role").Value.ShouldBe("owner");
        jwt.ValidTo.ShouldBe(expiresAt.UtcDateTime);
    }

    [Fact]
    public async Task Login_WrongPassword_Unauthorized()
    {
        using var client = factory.CreateClient();

        using var response = await client.LoginAsync(factory.TenantA.Email, factory.Password + "x");

        await ShouldBeInvalidCredentialsAsync(response);
    }

    [Fact]
    public async Task Login_UnknownEmail_SameError()
    {
        using var client = factory.CreateClient();
        using var wrongPassword = await client.LoginAsync(factory.TenantA.Email, "yanlis-parola");

        using var unknownEmail = await client.LoginAsync("kimse@yok.example", factory.Password);

        var unknownBody = await ShouldBeInvalidCredentialsAsync(unknownEmail);
        var wrongBody = await ShouldBeInvalidCredentialsAsync(wrongPassword);
        unknownBody.ShouldBe(wrongBody, "kayıtsız e-posta ve hatalı parola ayırt edilemez");
        unknownEmail
            .Content.Headers.ContentType?.ToString()
            .ShouldBe(wrongPassword.Content.Headers.ContentType?.ToString());
    }

    [Fact]
    public async Task Login_EmptyFields_BadRequestWithoutToken()
    {
        using var client = factory.CreateClient();

        using var response = await client.LoginAsync("", "");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var json = await response.ReadJsonAsync();
        json.RootElement.GetProperty("code").GetString().ShouldBe("request.validation_failed");
        json.RootElement.TryGetProperty("accessToken", out _).ShouldBeFalse();
    }

    /// <summary>Gövdeyi trace id hariç karşılaştırılabilir biçimde döndürür.</summary>
    private static async Task<string> ShouldBeInvalidCredentialsAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        using var json = await response.ReadJsonAsync();
        var root = json.RootElement;
        root.GetProperty("code").GetString().ShouldBe("auth.invalid_credentials");
        root.GetProperty("title").GetString().ShouldBe(InvalidCredentialsTitle);
        root.GetProperty("status").GetInt32().ShouldBe(401);
        root.TryGetProperty("accessToken", out _).ShouldBeFalse();
        var comparable = root.EnumerateObject()
            .Where(p => p.Name != "traceId")
            .ToDictionary(p => p.Name, p => p.Value.ToString());
        return JsonSerializer.Serialize(comparable);
    }
}
