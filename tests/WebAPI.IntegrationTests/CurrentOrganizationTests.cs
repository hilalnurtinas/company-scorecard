using System.Net;
using System.Text;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.Infrastructure.Security;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CompanyScorecard.WebAPI.IntegrationTests;

[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class CurrentOrganizationTests(ApiFactory factory)
{
    [Fact]
    public async Task CurrentOrganization_ReturnsOwnName()
    {
        using var client = factory.CreateClient();

        foreach (var tenant in new[] { factory.TenantA, factory.TenantB })
        {
            var token = await client.LoginForTokenAsync(tenant, factory.Password);
            using var request = ApiClient.CurrentOrganizationRequest(token);
            using var response = await client.SendAsync(request);

            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            using var json = await response.ReadJsonAsync();
            json.RootElement.GetProperty("organizationName")
                .GetString()
                .ShouldBe(tenant.OrganizationName);
            json.RootElement.GetProperty("userName").GetString().ShouldBe(tenant.UserName);
            json.RootElement.GetProperty("role").GetString().ShouldBe(tenant.Role);
        }
    }

    [Fact]
    public async Task CurrentOrganization_OtherOrgIdInQuery_ReturnsOwnOnly()
    {
        using var client = factory.CreateClient();
        var token = await client.LoginForTokenAsync(factory.TenantA, factory.Password);
        var other = factory.TenantB.OrganizationId;
        using var request = ApiClient.CurrentOrganizationRequest(
            token,
            $"?organizationId={other}&orgId={other}&tenantId={other}&id={other}"
        );

        using var response = await client.SendAsync(request);

        await ShouldBeTenantAOnlyAsync(response);
    }

    [Fact]
    public async Task CurrentOrganization_OtherOrgIdInHeader_ReturnsOwnOnly()
    {
        using var client = factory.CreateClient();
        var token = await client.LoginForTokenAsync(factory.TenantA, factory.Password);
        using var request = ApiClient.CurrentOrganizationRequest(token);
        var other = factory.TenantB.OrganizationId.ToString();
        foreach (
            var header in new[]
            {
                "X-Organization-Id",
                "X-Tenant-Id",
                "Organization-Id",
                "X-Org-Id",
            }
        )
        {
            request.Headers.Add(header, other);
        }

        using var response = await client.SendAsync(request);

        await ShouldBeTenantAOnlyAsync(response);
    }

    [Fact]
    public async Task CurrentOrganization_OtherOrgIdInBody_ReturnsOwnOnly()
    {
        using var client = factory.CreateClient();
        var token = await client.LoginForTokenAsync(factory.TenantA, factory.Password);
        using var request = ApiClient.CurrentOrganizationRequest(token);
        var other = factory.TenantB.OrganizationId;
        request.Content = new StringContent(
            $$"""{"organizationId":"{{other}}","orgId":"{{other}}","tenantId":"{{other}}"}""",
            Encoding.UTF8,
            "application/json"
        );

        using var response = await client.SendAsync(request);

        await ShouldBeTenantAOnlyAsync(response);
    }

    [Fact]
    public async Task CurrentOrganization_NoToken_Unauthorized()
    {
        using var client = factory.CreateClient();
        using var request = ApiClient.CurrentOrganizationRequest(token: null);

        using var response = await client.SendAsync(request);

        await ShouldBeUnauthenticatedAsync(response);
    }

    [Fact]
    public async Task CurrentOrganization_InvalidSignature_Unauthorized()
    {
        using var client = factory.CreateClient();
        var token = await client.LoginForTokenAsync(factory.TenantA, factory.Password);
        var tampered =
            token[..^4] + (token.EndsWith("AAAA", StringComparison.Ordinal) ? "BBBB" : "AAAA");
        using var request = ApiClient.CurrentOrganizationRequest(tampered);

        using var response = await client.SendAsync(request);

        await ShouldBeUnauthenticatedAsync(response);
    }

    [Fact]
    public async Task CurrentOrganization_ExpiredToken_Unauthorized()
    {
        using var client = factory.CreateClient();
        var token = await client.LoginForTokenAsync(factory.TenantA, factory.Password);

        factory.Clock.Advance(TimeSpan.FromMinutes(15) - TimeSpan.FromSeconds(1));
        using (var stillValid = ApiClient.CurrentOrganizationRequest(token))
        using (var response = await client.SendAsync(stillValid))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK, "15 dakika dolmadan oturum geçerli");
        }

        factory.Clock.Advance(TimeSpan.FromSeconds(1));
        using var expired = ApiClient.CurrentOrganizationRequest(token);
        using var expiredResponse = await client.SendAsync(expired);

        await ShouldBeUnauthenticatedAsync(expiredResponse);
    }

    [Theory]
    [InlineData(SessionClaimTypes.OrganizationId)]
    [InlineData(SessionClaimTypes.UserId)]
    [InlineData(SessionClaimTypes.SessionVersion)]
    public async Task CurrentOrganization_TokenMissingSessionClaim_Unauthorized(string missingClaim)
    {
        using var client = factory.CreateClient();
        var claims = new Dictionary<string, string>
        {
            [SessionClaimTypes.UserId] = Guid.NewGuid().ToString(),
            [SessionClaimTypes.OrganizationId] = factory.TenantA.OrganizationId.ToString(),
            [SessionClaimTypes.Role] = UserRoleNames.Owner,
            [SessionClaimTypes.SessionVersion] = "1",
        };
        claims.Remove(missingClaim);
        using var request = ApiClient.CurrentOrganizationRequest(SignedToken(claims));

        using var response = await client.SendAsync(request);

        await ShouldBeUnauthenticatedAsync(response);
    }

    /// <summary>
    /// Pozitif kontrol: aynı <see cref="SignedToken"/> tüm claim'lerle JwtBearer'dan geçer. Böylece
    /// eksik claim vakasındaki 401 JwtBearer reddinden değil, oturum claim'i kontrolünden gelir.
    /// </summary>
    [Fact]
    public async Task CurrentOrganization_SignedTokenWithAllSessionClaims_ReturnsOwnOrganization()
    {
        using var client = factory.CreateClient();
        var claims = new Dictionary<string, string>
        {
            [SessionClaimTypes.UserId] = factory.TenantA.UserId.ToString(),
            [SessionClaimTypes.OrganizationId] = factory.TenantA.OrganizationId.ToString(),
            [SessionClaimTypes.Role] = UserRoleNames.Owner,
            [SessionClaimTypes.SessionVersion] = "1",
        };
        using var request = ApiClient.CurrentOrganizationRequest(SignedToken(claims));

        using var response = await client.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var json = await response.ReadJsonAsync();
        json.RootElement.GetProperty("organizationName")
            .GetString()
            .ShouldBe(factory.TenantA.OrganizationName);
    }

    /// <summary>Geçerli imza, süre, issuer ve audience; yalnız verilen claim'ler.</summary>
    private string SignedToken(IDictionary<string, string> claims)
    {
        var settings = factory.Services.GetRequiredService<IOptions<JwtOptions>>().Value;
        var now = factory.Clock.GetUtcNow().UtcDateTime;
        var handler = new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false };
        return handler.CreateToken(
            new SecurityTokenDescriptor
            {
                Issuer = settings.Issuer,
                Audience = settings.Audience,
                IssuedAt = now,
                NotBefore = now,
                Expires = now.AddMinutes(5),
                Claims = claims.ToDictionary(c => c.Key, object (c) => c.Value),
                SigningCredentials = new SigningCredentials(
                    JwtAccessTokenService.CreateSigningKey(factory.SigningKey),
                    SecurityAlgorithms.HmacSha256
                ),
            }
        );
    }

    private async Task ShouldBeTenantAOnlyAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldNotContain(factory.TenantB.OrganizationName);
        body.ShouldNotContain(factory.TenantB.UserName);
        using var json = await response.ReadJsonAsync();
        json.RootElement.GetProperty("organizationName")
            .GetString()
            .ShouldBe(factory.TenantA.OrganizationName);
        json.RootElement.GetProperty("userName").GetString().ShouldBe(factory.TenantA.UserName);
    }

    private async Task ShouldBeUnauthenticatedAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldNotContain(factory.TenantA.OrganizationName);
        using var json = await response.ReadJsonAsync();
        json.RootElement.GetProperty("code").GetString().ShouldBe("auth.unauthenticated");
        json.RootElement.GetProperty("status").GetInt32().ShouldBe(401);
    }
}
