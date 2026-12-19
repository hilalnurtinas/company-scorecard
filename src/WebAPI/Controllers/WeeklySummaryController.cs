using CompanyScorecard.Application.Features.Notifications.Preferences;
using CompanyScorecard.Application.Features.Notifications.Unsubscribe;
using CompanyScorecard.WebAPI.Contracts;
using CompanyScorecard.WebAPI.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.WebAPI.Controllers;

/// <summary>
/// Haftalık karne özeti (spec 0038; hassas alan 1, 4, 6). Tercih uçları oturumludur, dört role açıktır ve yalnız
/// oturumdaki kullanıcının tercihini okur/yazar (kurum ve kullanıcı yalnız token'dan). Kapatma uçları oturumsuzdur:
/// kurum ve kullanıcı yalnız imzalı bağlantıdan çözülür, bağlantı gövdede gelir (yol ve sorgu loglanır); önizleme
/// yazmaz, yalnız onay kapatır; her geçersiz bağlantı aynı 404. Adres ve bağlantı loglanmaz.
/// </summary>
[ApiController]
public sealed class WeeklySummaryController(ISender sender) : ControllerBase
{
    [Authorize]
    [HttpGet("api/me/weekly-summary")]
    [EndpointName("getWeeklySummaryPreference")]
    [EndpointSummary("Oturumdaki kullanıcının haftalık özet tercihi (dört rol; spec 0038 Req 10)")]
    [ProducesResponseType<WeeklySummaryPreferenceBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    public async Task<ActionResult<WeeklySummaryPreferenceBody>> Get(
        CancellationToken cancellationToken
    ) =>
        Ok(
            WeeklySummaryPreferenceBody.From(
                await sender.Send(new GetMyWeeklySummaryPreferenceQuery(), cancellationToken)
            )
        );

    [Authorize]
    [HttpPut("api/me/weekly-summary")]
    [EndpointName("setWeeklySummaryPreference")]
    [EndpointSummary(
        "Oturumdaki kullanıcının haftalık özet tercihini değiştirir (yalnız kendi; spec 0038 Req 10)"
    )]
    [ProducesResponseType<WeeklySummaryPreferenceBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    public async Task<ActionResult<WeeklySummaryPreferenceBody>> Set(
        [FromBody] SetWeeklySummaryPreferenceRequest request,
        CancellationToken cancellationToken
    ) =>
        Ok(
            WeeklySummaryPreferenceBody.From(
                await sender.Send(
                    new SetMyWeeklySummaryPreferenceCommand(request.Enabled),
                    cancellationToken
                )
            )
        );

    [AllowAnonymous]
    [HttpPost("api/weekly-summary/unsubscribe/preview")]
    [EndpointName("previewWeeklySummaryUnsubscribe")]
    [EndpointSummary(
        "Oturumsuz: e-postadaki kapatma bağlantısının sayfası; tercihi değiştirmez (spec 0038 Req 11)"
    )]
    [ProducesResponseType<WeeklySummaryUnsubscribePreviewBody>(
        StatusCodes.Status200OK,
        "application/json"
    )]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    public async Task<ActionResult<WeeklySummaryUnsubscribePreviewBody>> Preview(
        [FromBody] WeeklySummaryUnsubscribeRequest request,
        CancellationToken cancellationToken
    ) =>
        Ok(
            WeeklySummaryUnsubscribePreviewBody.From(
                await sender.Send(
                    new PreviewWeeklySummaryUnsubscribeQuery(request.Token),
                    cancellationToken
                )
            )
        );

    [AllowAnonymous]
    [HttpPost("api/weekly-summary/unsubscribe")]
    [EndpointName("unsubscribeWeeklySummary")]
    [EndpointSummary(
        "Oturumsuz: haftalık özeti kapatır; zaten kapalıysa da başarılı (spec 0038 Req 11)"
    )]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    public async Task<IActionResult> Unsubscribe(
        [FromBody] WeeklySummaryUnsubscribeRequest request,
        CancellationToken cancellationToken
    )
    {
        await sender.Send(new UnsubscribeWeeklySummaryCommand(request.Token), cancellationToken);
        return NoContent();
    }
}
