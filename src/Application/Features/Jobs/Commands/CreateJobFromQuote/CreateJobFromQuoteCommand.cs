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
/// kazanmayla aynıdır (varsayılan reddet). Spec 0032: <see cref="QuoteAmount"/> teklifin geçerli tutarıdır;
/// sözleşme tutarı plandan gelir (aylık tekrarlıda tutar × ay); elle şablonda <see cref="StartPeriod"/>
/// dikkate alınmaz, satırlar <see cref="Lines"/>'tadır (diğerlerinde dikkate alınmaz). Spec 0033: süresizde ilk plan
/// kurumun bu ayına göre (son ay = max(başlangıç + 11, bu ay + 11)); aylık bedel işte saklanır.
/// </summary>
public sealed record CreateJobFromQuoteCommand(
    Guid QuoteId,
    Guid CustomerId,
    decimal QuoteAmount,
    DateOnly WonDate,
    AllocationTemplate Template,
    int? Installments,
    Period? StartPeriod,
    IReadOnlyList<ManualLineRequest>? Lines
) : IRequest<CreatedJobResponse>, ISecuredRequest
{
    public string[] Roles => [UserRoleNames.Owner, UserRoleNames.Sales];
}

/// <summary>Açılan iş: numara, şablon ve satır sayısı (kazanma olayının ek bilgisi).</summary>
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
        var now = timeProvider.GetUtcNow();
        var allocation = rules.EnsureAllocation(
            request.QuoteAmount,
            request.Template,
            request.Installments,
            request.StartPeriod,
            request.Lines,
            request.WonDate,
            Period.FromDate(OrganizationClock.Today(now))
        );
        var job = await jobs.AddWithNextNumberAsync(
            organizationId,
            number =>
                Job.OpenFromQuote(
                    organizationId,
                    number,
                    request.QuoteId,
                    request.CustomerId,
                    request.QuoteAmount,
                    request.WonDate,
                    allocation.Input,
                    now
                ),
            cancellationToken
        );
        return new CreatedJobResponse(job.Id, job.Number, job.Template, job.Installments);
    }
}
