using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Application.Features.Jobs.Commands.ExtendOpenEndedPlans;
using Microsoft.Extensions.Logging;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Jobs.Behaviors;

/// <summary>
/// Süresiz planın okumadan önce uzatılması (spec 0033 Req 4; plan R2, R3; ADR-0011): Jobs modülüne ait pipeline
/// davranışı. Yetkilendirmeden sonra, oturumlu (<see cref="ISecuredRequest"/>) her istekte handler'dan önce Jobs'un
/// <see cref="ExtendOpenEndedPlansCommand"/>'ını oturumun kurumu için gönderir; böylece işin, satırlarının ya da
/// onlardan hesaplanan toplamların gösterildiği her yerde (İş bölümü, İş ve Gelir Planı, karne) plan uzamış görünür ve
/// okuma handler'ları (Scorecard dahil) yazmaz (yasak 4, 5). Uzatma okuyan kullanıcının rolünden bağımsızdır
/// (Görüntüleyici dahil). İstek kapsamında bir kez çalışır: iç içe gönderilen istekler (ör. kazanmanın zincir
/// transaction'ındaki iş açma) uzatmayı yeniden tetiklemez. Uzatma kendi transaction'ında commit edilir; düşerse
/// loglanır (kişisel veri yok) ve istek sürer — sonraki istek yeniden dener.
/// </summary>
public sealed class OpenEndedHorizonBehavior<TRequest, TResponse>(
    ITenantContext tenantContext,
    OpenEndedHorizonScope scope,
    ISender sender,
    ILogger<OpenEndedHorizonBehavior<TRequest, TResponse>> logger
) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>, ISecuredRequest
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(next);
        if (tenantContext.OrganizationId is not null && scope.TryStart())
        {
            try
            {
                await sender.Send(new ExtendOpenEndedPlansCommand(), cancellationToken);
            }
            catch (Exception exception)
                when (exception is not OperationCanceledException
                    || !cancellationToken.IsCancellationRequested
                )
            {
                // Mesaj ve istisna kişisel veri taşımaz: yalnız iş kimlikleri, dönem ve tutar işlenir.
                logger.LogError(
                    exception,
                    "Süresiz plan uzatılamadı; istek sürüyor, sonraki istek yeniden dener."
                );
            }
        }

        return await next();
    }
}

/// <summary>
/// İstek kapsamı (scoped) işareti: uzatma bir istekte en çok bir kez, en dıştaki oturumlu istekte çalışır.
/// </summary>
public sealed class OpenEndedHorizonScope
{
    private bool _started;

    /// <summary>İlk çağrıda <c>true</c>; aynı kapsamda sonrakilerde <c>false</c>.</summary>
    public bool TryStart()
    {
        if (_started)
        {
            return false;
        }

        _started = true;
        return true;
    }
}
