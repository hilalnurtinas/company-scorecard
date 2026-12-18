using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Jobs.Rules;
using CompanyScorecard.Application.Features.Quotes.Commands.WinQuote;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Users;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Jobs.Commands.CreateDirectJob;

/// <summary>
/// Teklifsiz, doğrudan sözleşmeden iş aç (Sahip, Satış, Finans; spec 0036 Req 3–9, 12). <see cref="Date"/> sözleşme
/// tarihidir ve kazanma tarihinin rolündedir; <see cref="Amount"/> teklifin geçerli tutarının yerini tutar (aylık
/// tekrarlıda aylık bedel). Müşteri oturumun kurumunda olmalı (kiracı süzgeçli okuma; yoksa ya da başka kurumunsa
/// "bulunamadı", hiçbir şey yazılmaz). Hep-ya-hiç (Req 6): <see cref="IChainTransaction"/> içinde kurumun iş sayacı
/// (tekliften kazanmayla aynı), iş, satırlar ve "İş açıldı (doğrudan sözleşme)" olayı tek kayıtta yazılır. Dağıtım
/// kazanmayla aynı yoldan değerlendirilir (plan R1), mesajlar "sözleşme ayı" der. Kurum kimliği taşımaz (yasak 6).
/// </summary>
public sealed record CreateDirectJobCommand(
    Guid CustomerId,
    string Subject,
    DateOnly Date,
    string Amount,
    string Template,
    int? Installments,
    string? StartPeriod,
    IReadOnlyList<ManualLineRequest>? Lines
) : IRequest<CreatedDirectJobResponse>, ISecuredRequest, ICreateDirectJobFields
{
    public string[] Roles => [UserRoleNames.Owner, UserRoleNames.Sales, UserRoleNames.Finance];
}

/// <summary>Açılan iş: kimlik, numara ve dönem sırasıyla ilk gelir planı satırının kimliği (Req 8).</summary>
public sealed record CreatedDirectJobResponse(Guid Id, string Number, Guid FirstLineId);

public sealed class CreateDirectJobCommandValidator : AbstractValidator<CreateDirectJobCommand>
{
    public CreateDirectJobCommandValidator(TimeProvider timeProvider) =>
        Include(new CreateDirectJobFieldsValidator(timeProvider));
}

public sealed class CreateDirectJobCommandHandler(
    JobBusinessRules rules,
    ICustomerRepository customers,
    IJobRepository jobs,
    IEventLog eventLog,
    IChainTransaction chain,
    TimeProvider timeProvider
) : IRequestHandler<CreateDirectJobCommand, CreatedDirectJobResponse>
{
    public async Task<CreatedDirectJobResponse> Handle(
        CreateDirectJobCommand request,
        CancellationToken cancellationToken
    )
    {
        var (organizationId, userId) = rules.EnsureSession();

        // Başka kurumun müşterisi kiracı süzgecinde görünmez: yok ile aynı yanıt (Req 12).
        rules.EnsureFound(await customers.GetAsync(request.CustomerId, cancellationToken));

        // Doğrulama sayaca dokunmadan önce: kurala uymayan girdide hiçbir şey yazılmaz (Req 7).
        var now = timeProvider.GetUtcNow();
        rules.EnsureContractDate(request.Date, OrganizationClock.Today(now));
        var amount = DirectJobAmount.Parse(request);
        var (template, startPeriod) = WinFieldsParser.Parse(request);
        var allocation = rules.EnsureAllocation(
            amount,
            template,
            request.Installments,
            startPeriod,
            request.Lines,
            request.Date,
            Period.FromDate(OrganizationClock.Today(now)),
            AllocationAnchor.ContractMonth
        );

        var job = await chain.ExecuteAsync(
            token =>
                jobs.AddWithNextNumberAsync(
                    organizationId,
                    number =>
                    {
                        var opened = Job.OpenDirect(
                            organizationId,
                            number,
                            request.CustomerId,
                            request.Subject,
                            amount,
                            request.Date,
                            allocation.Input,
                            now
                        );

                        // Olay işle aynı kayıtta yazılır (biri yazılamazsa hiçbiri; Req 6, 9).
                        eventLog.Append(EventLogEntry.JobOpenedDirect(opened, userId, now));
                        return opened;
                    },
                    token
                ),
            cancellationToken
        );

        var firstLine = job.Lines.OrderBy(l => l.Period).First();
        return new CreatedDirectJobResponse(job.Id, job.Number, firstLine.Id);
    }
}
