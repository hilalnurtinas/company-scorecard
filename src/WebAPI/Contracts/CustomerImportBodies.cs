using CompanyScorecard.Application.Features.Imports.Customers;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary><c>contracts/openapi.json</c> → <c>ImportCellError</c> (spec 0021 Req 8): hücre adresi ve neden.</summary>
public sealed class ImportCellErrorBody
{
    /// <summary>Hücre adresi, ör. <c>C14</c>.</summary>
    public required string Cell { get; init; }

    public required string Message { get; init; }

    public static ImportCellErrorBody From(CellError e) =>
        new() { Cell = e.Cell, Message = e.Message };
}

/// <summary><c>contracts/openapi.json</c> → <c>CustomerImportSampleRow</c>.</summary>
public sealed class CustomerImportSampleRowBody
{
    public required string Title { get; init; }

    public string? ContactName { get; init; }

    public string? Email { get; init; }

    public string? Phone { get; init; }

    public required IReadOnlyList<string> Tags { get; init; }
}

/// <summary><c>contracts/openapi.json</c> → <c>CustomerImportPreview</c> (spec 0021 Req 8): hiçbir şey yazılmadı.</summary>
public sealed class CustomerImportPreviewBody
{
    public required bool Valid { get; init; }

    /// <summary>Aktarılacak müşteri sayısı; dosya geçersizse 0.</summary>
    public required int CustomerCount { get; init; }

    /// <summary>Tanınmayan başlıklı, okunmayan sütunlar.</summary>
    public required IReadOnlyList<string> IgnoredColumns { get; init; }

    /// <summary>İlk 10 satır (yalnız geçerli dosyada).</summary>
    public required IReadOnlyList<CustomerImportSampleRowBody> Sample { get; init; }

    /// <summary>Satır ve sütun sırasıyla en çok 200 hata.</summary>
    public required IReadOnlyList<ImportCellErrorBody> Errors { get; init; }

    public required int MoreErrorCount { get; init; }

    public static CustomerImportPreviewBody From(CustomerImportPreviewResponse r) =>
        new()
        {
            Valid = r.Valid,
            CustomerCount = r.CustomerCount,
            IgnoredColumns = r.IgnoredColumns,
            Sample =
            [
                .. r.Sample.Select(s => new CustomerImportSampleRowBody
                {
                    Title = s.Title,
                    ContactName = s.ContactName,
                    Email = s.Email,
                    Phone = s.Phone,
                    Tags = s.Tags,
                }),
            ],
            Errors = [.. r.Errors.Select(ImportCellErrorBody.From)],
            MoreErrorCount = r.MoreErrorCount,
        };
}

/// <summary><c>contracts/openapi.json</c> → <c>CustomerImportResult</c> (spec 0021 Req 9).</summary>
public sealed class CustomerImportResultBody
{
    public required bool Imported { get; init; }

    public required int ImportedCount { get; init; }

    public required IReadOnlyList<ImportCellErrorBody> Errors { get; init; }

    public required int MoreErrorCount { get; init; }

    public static CustomerImportResultBody From(CustomerImportResultResponse r) =>
        new()
        {
            Imported = r.Imported,
            ImportedCount = r.ImportedCount,
            Errors = [.. r.Errors.Select(ImportCellErrorBody.From)],
            MoreErrorCount = r.MoreErrorCount,
        };
}
