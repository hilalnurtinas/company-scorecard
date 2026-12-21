using CompanyScorecard.Application.Features.Notifications.Preferences;
using CompanyScorecard.Application.Features.Notifications.Unsubscribe;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary><c>contracts/openapi.json</c> → <c>WeeklySummaryPreference</c> (spec 0038 Req 10): kendi tercihim ve adresim.</summary>
public sealed class WeeklySummaryPreferenceBody
{
    /// <summary>Tercih yoksa rol varsayılanı: Sahip açık, diğerleri kapalı.</summary>
    public required bool Enabled { get; init; }

    /// <summary>Özetin gideceği adres (oturumdaki kullanıcının kendi adresi).</summary>
    public required string Email { get; init; }

    public static WeeklySummaryPreferenceBody From(WeeklySummaryPreferenceResponse response) =>
        new() { Enabled = response.Enabled, Email = response.Email };
}

/// <summary><c>contracts/openapi.json</c> → <c>SetWeeklySummaryPreferenceRequest</c>.</summary>
public sealed class SetWeeklySummaryPreferenceRequest
{
    public required bool Enabled { get; init; }
}

/// <summary>
/// <c>contracts/openapi.json</c> → <c>WeeklySummaryUnsubscribeRequest</c>: imzalı token gövdede (adreste fragment'tadır;
/// yol ve sorgu dizesi loglanır).
/// </summary>
public sealed class WeeklySummaryUnsubscribeRequest
{
    public required string Token { get; init; }
}

/// <summary><c>contracts/openapi.json</c> → <c>WeeklySummaryUnsubscribePreview</c>: kurum adı ve maskeli adres.</summary>
public sealed class WeeklySummaryUnsubscribePreviewBody
{
    public required string OrganizationName { get; init; }

    /// <summary><c>a***@boreas.example</c></summary>
    public required string MaskedEmail { get; init; }

    public static WeeklySummaryUnsubscribePreviewBody From(
        WeeklySummaryUnsubscribePreview preview
    ) => new() { OrganizationName = preview.OrganizationName, MaskedEmail = preview.MaskedEmail };
}
