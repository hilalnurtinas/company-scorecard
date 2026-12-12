using System.Globalization;
using CompanyScorecard.Application.Common.Import;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Expenses.Commands;
using CompanyScorecard.Application.Features.Expenses.Commands.CreateExpenses;
using CompanyScorecard.Application.Features.Expenses.Rules;
using CompanyScorecard.Application.Features.Imports.Customers;
using CompanyScorecard.Domain.EventLog;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Imports.Expenses;

/// <summary>Önizleme satırı (Req 5): tarih, kategori adı, kuruşsuz tutar, normalleşmiş açıklama.</summary>
public sealed record ExpenseImportSampleRow(
    DateOnly Date,
    string CategoryName,
    string AmountWhole,
    string? Description
);

public sealed record ExpenseImportPreviewResponse(
    bool Valid,
    int ExpenseCount,
    string TotalWhole,
    int PastCount,
    IReadOnlyList<string> IgnoredColumns,
    IReadOnlyList<ExpenseImportSampleRow> Sample,
    IReadOnlyList<CellError> Errors,
    int MoreErrorCount,
    IReadOnlyList<CellError> Duplicates,
    int MoreDuplicateCount
);

public sealed record ExpenseImportResultResponse(
    bool Imported,
    int ImportedCount,
    IReadOnlyList<CellError> Errors,
    int MoreErrorCount,
    IReadOnlyList<CellError> Duplicates,
    int MoreDuplicateCount
);

internal static class ExpenseImporters
{
    public const int SampleSize = 10;
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static string Whole(decimal value) =>
        Math.Round(value, 0, MidpointRounding.AwayFromZero).ToString("0", Invariant);
}

/// <summary>Önizleme (Req 5): dosyayı okur ve doğrular, <b>hiçbir şey yazmaz</b>.</summary>
public sealed record PreviewExpenseImportCommand(ImportUploadReader Upload)
    : IRequest<ExpenseImportPreviewResponse>,
        ISecuredRequest
{
    public string[] Roles => ExpenseWriters.Roles;
}

public sealed class PreviewExpenseImportCommandHandler(
    ExpenseBusinessRules rules,
    ExpenseImportValidation validation
) : IRequestHandler<PreviewExpenseImportCommand, ExpenseImportPreviewResponse>
{
    public async Task<ExpenseImportPreviewResponse> Handle(
        PreviewExpenseImportCommand request,
        CancellationToken cancellationToken
    )
    {
        var (_, userId) = rules.EnsureSession();
        var upload = await request.Upload(cancellationToken);
        ExpenseImportCheck check;
        await using (upload.File)
        {
            check = await validation.CheckAsync(
                upload.File,
                upload.Length,
                userId,
                cancellationToken
            );
        }

        return new ExpenseImportPreviewResponse(
            check.IsValid,
            check.IsValid ? check.Rows.Count : 0,
            ExpenseImporters.Whole(check.IsValid ? check.Total : 0m),
            check.IsValid ? check.PastCount : 0,
            check.IgnoredColumns,
            check.IsValid
                ?
                [
                    .. check
                        .Rows.Take(ExpenseImporters.SampleSize)
                        .Select(r => new ExpenseImportSampleRow(
                            r.Draft.Date,
                            r.CategoryName,
                            ExpenseImporters.Whole(r.Draft.Amount),
                            r.Draft.Description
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
/// Geçerliyse giderleri Expenses modülünün komutuyla ve aktarım olayını tek transaction'da yazar (hep-ya-hiç).
/// </summary>
public sealed record ImportExpensesCommand(ImportUploadReader Upload, bool ConfirmDuplicates)
    : IRequest<ExpenseImportResultResponse>,
        ISecuredRequest
{
    public string[] Roles => ExpenseWriters.Roles;
}

public sealed class ImportExpensesCommandHandler(
    ExpenseBusinessRules rules,
    ExpenseImportValidation validation,
    IChainTransaction chain,
    IEventLog eventLog,
    ISender sender,
    TimeProvider timeProvider
) : IRequestHandler<ImportExpensesCommand, ExpenseImportResultResponse>
{
    public async Task<ExpenseImportResultResponse> Handle(
        ImportExpensesCommand request,
        CancellationToken cancellationToken
    )
    {
        var (organizationId, userId) = rules.EnsureSession();
        var upload = await request.Upload(cancellationToken);
        ExpenseImportCheck check;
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
            return new ExpenseImportResultResponse(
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
                    EventLogEntry.ExpensesImported(
                        organizationId,
                        Guid.CreateVersion7(now),
                        check.Rows.Count,
                        userId,
                        now
                    )
                );
                return await sender.Send(
                    new CreateExpensesCommand([.. check.Rows.Select(r => r.Draft)]),
                    ct
                );
            },
            cancellationToken
        );
        return new ExpenseImportResultResponse(true, count, [], 0, [], 0);
    }
}

/// <summary>Şablon (Req 2): tek sayfa "Giderler", dört başlık.</summary>
public sealed record GetExpenseImportTemplateQuery : IRequest<byte[]>, ISecuredRequest
{
    public string[] Roles => ExpenseWriters.Roles;
}

public sealed class GetExpenseImportTemplateQueryHandler(
    ExpenseBusinessRules rules,
    ISpreadsheetWriter writer
) : IRequestHandler<GetExpenseImportTemplateQuery, byte[]>
{
    public Task<byte[]> Handle(
        GetExpenseImportTemplateQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        return Task.FromResult(writer.Template("Giderler", ExpenseImportValidation.Headers));
    }
}
