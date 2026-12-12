using System.Globalization;
using CompanyScorecard.Application.Common.Import;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Application.Features.Imports.Customers;
using CompanyScorecard.Application.Features.Quotes.Commands.CreateSentQuotes;
using CompanyScorecard.Application.Features.Quotes.Rules;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Imports.Quotes;

/// <summary>Önizleme satırı (Req 5): eşleşmiş müşteri unvanı, konu, kuruşsuz tutar, tarihler, sorumlu adı.</summary>
public sealed record QuoteImportSampleRow(
    string CustomerTitle,
    string Subject,
    string AmountWhole,
    DateOnly QuoteDate,
    DateOnly SentDate,
    string AssigneeName
);

public sealed record QuoteImportPreviewResponse(
    bool Valid,
    int QuoteCount,
    string TotalWhole,
    IReadOnlyList<string> IgnoredColumns,
    IReadOnlyList<QuoteImportSampleRow> Sample,
    IReadOnlyList<CellError> Errors,
    int MoreErrorCount,
    IReadOnlyList<CellError> Duplicates,
    int MoreDuplicateCount
);

public sealed record QuoteImportResultResponse(
    bool Imported,
    int ImportedCount,
    IReadOnlyList<CellError> Errors,
    int MoreErrorCount,
    IReadOnlyList<CellError> Duplicates,
    int MoreDuplicateCount
);

internal static class QuoteImporters
{
    public static readonly string[] Roles = [UserRoleNames.Owner, UserRoleNames.Sales];
    public const int SampleSize = 10;
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static string Whole(decimal value) =>
        Math.Round(value, 0, MidpointRounding.AwayFromZero).ToString("0", Invariant);
}

/// <summary>Önizleme (Req 5): dosyayı okur ve doğrular, <b>hiçbir şey yazmaz</b>.</summary>
public sealed record PreviewQuoteImportCommand(ImportUploadReader Upload)
    : IRequest<QuoteImportPreviewResponse>,
        ISecuredRequest
{
    public string[] Roles => QuoteImporters.Roles;
}

public sealed class PreviewQuoteImportCommandHandler(
    QuoteBusinessRules rules,
    QuoteImportValidation validation
) : IRequestHandler<PreviewQuoteImportCommand, QuoteImportPreviewResponse>
{
    public async Task<QuoteImportPreviewResponse> Handle(
        PreviewQuoteImportCommand request,
        CancellationToken cancellationToken
    )
    {
        var (_, userId) = rules.EnsureSession();
        var upload = await request.Upload(cancellationToken);
        QuoteImportCheck check;
        await using (upload.File)
        {
            check = await validation.CheckAsync(
                upload.File,
                upload.Length,
                userId,
                cancellationToken
            );
        }

        return new QuoteImportPreviewResponse(
            check.IsValid,
            check.IsValid ? check.Rows.Count : 0,
            QuoteImporters.Whole(check.IsValid ? check.Total : 0m),
            check.IgnoredColumns,
            check.IsValid
                ?
                [
                    .. check
                        .Rows.Take(QuoteImporters.SampleSize)
                        .Select(r => new QuoteImportSampleRow(
                            r.CustomerTitle,
                            Domain.Quotes.QuoteRevision.NormalizeSubject(r.Draft.Content.Subject),
                            QuoteImporters.Whole(r.Draft.Content.Amount.Value),
                            r.Draft.Content.QuoteDate,
                            r.Draft.SentDate,
                            r.Assignee.FullName
                        )),
                ]
                : [],
            check.Errors,
            check.MoreErrorCount,
            check.Duplicates,
            check.MoreDuplicateCount
        );
    }
}

/// <summary>
/// Aktarım (Req 6): dosyayı yeniden doğrular; geçersiz satır ya da onaylanmamış olası tekrar varsa hiçbir şey yazmaz.
/// Geçerliyse teklifleri Quotes modülünün komutuyla ve aktarım olayını tek transaction'da yazar (hep-ya-hiç).
/// </summary>
public sealed record ImportQuotesCommand(ImportUploadReader Upload, bool ConfirmDuplicates)
    : IRequest<QuoteImportResultResponse>,
        ISecuredRequest
{
    public string[] Roles => QuoteImporters.Roles;
}

public sealed class ImportQuotesCommandHandler(
    QuoteBusinessRules rules,
    QuoteImportValidation validation,
    IChainTransaction chain,
    IEventLog eventLog,
    ISender sender,
    TimeProvider timeProvider
) : IRequestHandler<ImportQuotesCommand, QuoteImportResultResponse>
{
    public async Task<QuoteImportResultResponse> Handle(
        ImportQuotesCommand request,
        CancellationToken cancellationToken
    )
    {
        var (organizationId, userId) = rules.EnsureSession();
        var upload = await request.Upload(cancellationToken);
        QuoteImportCheck check;
        await using (upload.File)
        {
            check = await validation.CheckAsync(
                upload.File,
                upload.Length,
                userId,
                cancellationToken
            );
        }

        if (!check.IsValid || (check.HasDuplicates && !request.ConfirmDuplicates))
        {
            return new QuoteImportResultResponse(
                false,
                0,
                check.Errors,
                check.MoreErrorCount,
                check.Duplicates,
                check.MoreDuplicateCount
            );
        }

        var now = timeProvider.GetUtcNow();
        var count = await chain.ExecuteAsync(
            async ct =>
            {
                eventLog.Append(
                    EventLogEntry.QuotesImported(
                        organizationId,
                        Guid.CreateVersion7(now),
                        check.Rows.Count,
                        userId,
                        now
                    )
                );
                return await sender.Send(
                    new CreateSentQuotesCommand([.. check.Rows.Select(r => r.Draft)]),
                    ct
                );
            },
            cancellationToken
        );
        return new QuoteImportResultResponse(true, count, [], 0, [], 0);
    }
}

/// <summary>Şablon (Req 2): tek sayfa "Teklifler", sekiz başlık.</summary>
public sealed record GetQuoteImportTemplateQuery : IRequest<byte[]>, ISecuredRequest
{
    public string[] Roles => QuoteImporters.Roles;
}

public sealed class GetQuoteImportTemplateQueryHandler(
    QuoteBusinessRules rules,
    ISpreadsheetWriter writer
) : IRequestHandler<GetQuoteImportTemplateQuery, byte[]>
{
    public Task<byte[]> Handle(
        GetQuoteImportTemplateQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        return Task.FromResult(writer.Template("Teklifler", QuoteImportValidation.Headers));
    }
}
