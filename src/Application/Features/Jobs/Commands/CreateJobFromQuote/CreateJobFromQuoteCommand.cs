using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Jobs.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Jobs.Commands.CreateJobFromQuote;

/// <summary>
/// Kazanılan tekliften iş açar (spec 0011 Req 7; docs/architecture.md, Communication rules): yalnız
/// içeriden — Quotes'un kazanma komutu zincir transaction'ı içinde gönderir; HTTP ucu yoktur. İş ve gelir
/// planı satırlarını Jobs yazar (yasak 5). Kurum kimliği taşımaz: oturumdan gelir (yasak 6). Rol listesi
/// kazanmayla aynıdır (varsayılan reddet).
/// </summary>
public sealed record CreateJobFromQuoteCommand(
    Guid QuoteId,
    Guid CustomerId,
    decimal ContractAmount,
    DateOnly WonDate,
    AllocationTemplate Template,
    int? Installments,
    Period StartPeriod
) : IRequest<CreatedJobResponse>, ISecuredRequest
{
    public string[] Roles => [UserRoleNames.Owner, UserRoleNames.Sales];
}

/// <summary>Açılan iş: numara, şablon ve taksit sayısı (kazanma olayının ek bilgisi).</summary>
public sealed record CreatedJobResponse(
    Guid Id,
    string Number,
    AllocationTemplate Template,
    int Installments
);

public sealed class CreateJobFromQuoteCommandHandler(
    JobBusinessRules rules,
    IJobRepository jobs,
    TimeProvider timeProvider
) : IRequestHandler<CreateJobFromQuoteCommand, CreatedJobResponse>
{
    public async Task<CreatedJobResponse> Handle(
        CreateJobFromQuoteCommand request,
        CancellationToken cancellationToken
    )
    {
        var (organizationId, _) = rules.EnsureSession();

        // Doğrulama sayaca dokunmadan önce: kurala uymayan girdide hiçbir şey yazılmaz.
        rules.EnsureAllocation(
            request.ContractAmount,
            request.Template,
            request.Installments,
            request.StartPeriod,
            request.WonDate
        );
        var now = timeProvider.GetUtcNow();
        var job = await jobs.AddWithNextNumberAsync(
            organizationId,
            number =>
                Job.OpenFromQuote(
                    organizationId,
                    number,
                    request.QuoteId,
                    request.CustomerId,
                    request.ContractAmount,
                    request.WonDate,
                    request.Template,
                    request.Installments,
                    request.StartPeriod,
                    now
                ),
            cancellationToken
        );
        return new CreatedJobResponse(job.Id, job.Number, job.Template, job.Installments);
    }
}
