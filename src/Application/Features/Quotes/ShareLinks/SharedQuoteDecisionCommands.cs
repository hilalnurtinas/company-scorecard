using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Quotes;
using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Quotes.ShareLinks;

/// <summary>
/// Müşteri kararı (spec 0030; oturumsuz; ADR-0010 güncellemesi). Bağlantı, kurum, teklif ve sürüm yalnız bağlantıdan
/// çözülür; istemciden kimlik alınmaz (Req 9). Geçersiz bağlantı 0029'daki tek "bulunamadı"dır. Teklif açık değilse
/// (güncellendi, kapalı) ya da sürüme karar zaten verilmişse hiçbir şey yazılmaz ve sayfanın güncel hali döner.
/// Ad soyad ve gerekçe loglanmaz, hata iletilerine girmez (Req 10).
/// </summary>
public sealed record DecideSharedQuoteCommand(
    string? Token,
    CustomerDecisionKind? Kind,
    string? Name,
    string? Reason,
    bool Confirmed
) : IRequest<SharedQuoteDecisionResult>;

/// <summary>Kararın sonucu: kaydedildi · zaten verilmiş (Req 3) · teklif açık değil (Req 1).</summary>
public enum SharedQuoteDecisionOutcome
{
    Recorded = 1,
    AlreadyDecided = 2,
    NotOpen = 3,
}

/// <summary>Sonuç ve müşteri sayfasının güncel hali (kayıtlı karar dahil).</summary>
public sealed record SharedQuoteDecisionResult(
    SharedQuoteDecisionOutcome Outcome,
    SharedQuoteResponse Page
);

public sealed class DecideSharedQuoteCommandHandler(
    SharedQuoteResolver resolver,
    ISharedQuoteDecisionWriter writer,
    TimeProvider timeProvider
) : IRequestHandler<DecideSharedQuoteCommand, SharedQuoteDecisionResult>
{
    public const string KindField = "Kind";
    public const string NameField = "Name";
    public const string ReasonField = "Reason";
    public const string ConfirmedField = "Confirmed";

    public const string KindMessage = "Onay ya da red seçin.";
    public const string NameRequiredMessage = "Ad soyadınızı yazın.";
    public const string NameInvalidMessage =
        "Ad soyad en çok 100 karakter olabilir ve satır sonu içeremez.";
    public const string ReasonLengthMessage = "Gerekçe en çok 500 karakter olabilir.";
    public const string ReasonCharactersMessage = "Gerekçe izin verilmeyen karakter içeriyor.";
    public const string ReasonOnApproveMessage = "Onayda gerekçe alınmaz.";
    public const string ConfirmedMessage = "Göndermeden önce kutuyu işaretleyin.";

    public async Task<SharedQuoteDecisionResult> Handle(
        DecideSharedQuoteCommand request,
        CancellationToken cancellationToken
    )
    {
        var resolution = await resolver.ResolveAsync(request.Token, cancellationToken);
        if (resolution.State != SharedQuoteState.Open)
        {
            return new(SharedQuoteDecisionOutcome.NotOpen, resolution.ToResponse());
        }

        if (resolution.Decision is not null)
        {
            return new(SharedQuoteDecisionOutcome.AlreadyDecided, resolution.ToResponse());
        }

        var kind = Validate(request);
        var credential = resolution.Credential;
        var decision = CustomerDecision.Create(
            credential.OrganizationId,
            credential.QuoteId,
            credential.RevisionNo,
            credential.Id,
            kind,
            request.Name,
            kind == CustomerDecisionKind.Rejected ? request.Reason : null,
            timeProvider.GetUtcNow()
        );
        var written = await writer.WriteAsync(decision, cancellationToken);
        var page = (await resolver.ResolveAsync(request.Token, cancellationToken)).ToResponse();
        return written switch
        {
            SharedQuoteDecisionWriteResult.Written => new(
                SharedQuoteDecisionOutcome.Recorded,
                page
            ),
            SharedQuoteDecisionWriteResult.AlreadyDecided => new(
                SharedQuoteDecisionOutcome.AlreadyDecided,
                page
            ),
            _ => new(SharedQuoteDecisionOutcome.NotOpen, page),
        };
    }

    /// <summary>Req 2; iletiler girilen değeri içermez (Req 10).</summary>
    private static CustomerDecisionKind Validate(DecideSharedQuoteCommand request)
    {
        var errors = new List<ValidationExceptionModel>();
        if (request.Kind is not { } kind || !Enum.IsDefined(kind))
        {
            errors.Add(new() { Property = KindField, Errors = [KindMessage] });
            kind = default;
        }

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            errors.Add(new() { Property = NameField, Errors = [NameRequiredMessage] });
        }
        else if (!CustomerDecision.IsValidName(request.Name))
        {
            errors.Add(new() { Property = NameField, Errors = [NameInvalidMessage] });
        }

        if (kind == CustomerDecisionKind.Approved && !string.IsNullOrWhiteSpace(request.Reason))
        {
            errors.Add(new() { Property = ReasonField, Errors = [ReasonOnApproveMessage] });
        }
        else if (!CustomerDecision.IsValidReason(request.Reason))
        {
            var tooLong = request.Reason!.Trim().Length > CustomerDecision.ReasonMaxLength;
            errors.Add(
                new()
                {
                    Property = ReasonField,
                    Errors = [tooLong ? ReasonLengthMessage : ReasonCharactersMessage],
                }
            );
        }

        if (!request.Confirmed)
        {
            errors.Add(new() { Property = ConfirmedField, Errors = [ConfirmedMessage] });
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }

        return kind;
    }
}
