using System.Text.Json.Serialization;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary><c>contracts/openapi.json</c> → <c>CurrentOrganizationResponse</c>.</summary>
public sealed class CurrentOrganizationResponseBody
{
    public required string OrganizationName { get; init; }

    public required string UserName { get; init; }

    public required RoleName Role { get; init; }
}

/// <summary>Rolün dış adı; JSON'da küçük harfli dize (<c>owner</c>, <c>sales</c>, …).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<RoleName>))]
public enum RoleName
{
    [JsonStringEnumMemberName("owner")]
    Owner,

    [JsonStringEnumMemberName("sales")]
    Sales,

    [JsonStringEnumMemberName("finance")]
    Finance,

    [JsonStringEnumMemberName("viewer")]
    Viewer,
}
