using System.Globalization;
using CompanyScorecard.Application.Common.Import;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Imports.Customers;
using CompanyScorecard.Application.Features.Quotes;
using CompanyScorecard.Application.Features.Quotes.Commands.CreateSentQuotes;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Customers;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Features.Imports.Quotes;

/// <summary>Doğrulanmış teklif satırı: önizleme ve yazma için.</summary>
public sealed record QuoteImportRow(
    int RowNumber,
    string CustomerTitle,
    AssigneeCandidate Assignee,
    SentQuoteDraft Draft
);

/// <summary>
/// Doğrulanmış dosya: geçerli satırlar, ilk 200 hata ve kalan sayısı, olası tekrarlar (ilk 200 ve kalan), okunmayan
/// sütunlar.
/// </summary>
public sealed record QuoteImportCheck(
    IReadOnlyList<QuoteImportRow> Rows,
    IReadOnlyList<CellError> Errors,
    int MoreErrorCount,
    IReadOnlyList<CellError> Duplicates,
    int MoreDuplicateCount,
    IReadOnlyList<string> IgnoredColumns
)
{
    public bool IsValid => Errors.Count == 0 && MoreErrorCount == 0;

    public bool HasDuplicates => Duplicates.Count > 0;

    /// <summary>Geçerli satırların kuruşlu toplamı.</summary>
    public decimal Total => Rows.Sum(r => r.Draft.Content.Amount.Value);
}

/// <summary>
/// Açık teklif dosyasının okunması ve doğrulanması (spec 0022 Req 3–5). Alan kuralları ve iletiler teklif formuyla
/// aynıdır (<see cref="QuoteFieldsValidator"/>, spec 0006 — tek kaynak); müşteri unvanı Türkçe harf kurallarıyla
/// eşleşir; sorumlu Sahip/Satış e-postasıyla. Hiçbir şey yazmaz. Hata iletileri değeri tekrar etmez (KVKK).
/// </summary>
public sealed class QuoteImportValidation(
    ISpreadsheetReader reader,
    ICustomerRepository customers,
    IAssigneeLookup assignees,
    IQuoteRepository quotes,
    TimeProvider timeProvider
)
{
    public const string CustomerHeader = "Müşteri";
    public const string SubjectHeader = "Konu";
    public const string AmountHeader = "Tutar";
    public const string QuoteDateHeader = "Teklif tarihi";
    public const string SentDateHeader = "Gönderim tarihi";
    public const string ValidUntilHeader = "Geçerlilik tarihi";
    public const string AssigneeHeader = "Sorumlu";
    public const string NoteHeader = "Not";

    public static IReadOnlyList<string> Headers { get; } =
    [
        CustomerHeader,
        SubjectHeader,
        AmountHeader,
        QuoteDateHeader,
        SentDateHeader,
        ValidUntilHeader,
        AssigneeHeader,
        NoteHeader,
    ];

    public static IReadOnlyList<string> RequiredHeaders { get; } =
    [CustomerHeader, SubjectHeader, AmountHeader, QuoteDateHeader];

    public const string UnknownCustomerMessage =
        "Bu unvanla müşteri yok. Önce müşteriyi açın ya da aktarın.";
    public const string QuoteDateRequiredMessage = "Teklif tarihi zorunludur.";
    public const string SentBeforeQuoteMessage = "Gönderim tarihi teklif tarihinden önce olamaz.";
    public const string SentInFutureMessage = "Gönderim tarihi bugünden ileri olamaz.";
    public const string UnknownAssigneeMessage =
        "Bu e-postayla Sahip ya da Satış rolünde kullanıcı yok.";

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly string[] DateFormats = ["dd.MM.yyyy", "d.M.yyyy"];

    private static readonly Dictionary<string, string> FieldHeaders = new(StringComparer.Ordinal)
    {
        [nameof(IQuoteFields.Subject)] = SubjectHeader,
        [nameof(IQuoteFields.Amount)] = AmountHeader,
        [nameof(IQuoteFields.QuoteDate)] = QuoteDateHeader,
        [nameof(IQuoteFields.ValidUntil)] = ValidUntilHeader,
        [nameof(IQuoteFields.Note)] = NoteHeader,
    };

    public async Task<QuoteImportCheck> CheckAsync(
        Stream file,
        long length,
        Guid importerId,
        CancellationToken cancellationToken
    )
    {
        var sheet = ImportFile.Read(reader, file, length, Headers, RequiredHeaders);
        var mapped = sheet.Columns.Values.ToHashSet(StringComparer.Ordinal);
        var rows = sheet.Rows.Where(r => r.Cells.Keys.Any(mapped.Contains)).ToList();
        if (rows.Count == 0)
        {
            throw new Common.Errors.ImportFileRejectedException(ImportFile.NoRowsMessage);
        }

        var titles = await customers.ListTitleIndexAsync(cancellationToken);
        var eligible = await assignees.ListEligibleByEmailAsync(cancellationToken);
        // Sorumlu boşsa aktaran sorumlu olur: güncel rolü Sahip ya da Satış olmalı (0006 değişmezi; tekli yoldaki
        // EnsureAssigneeAsync ile aynı — token rolü eski olabilir; review 1 L-1).
        var importer = await assignees.FindAsync(importerId, cancellationToken);
        if (importer is not { IsEligible: true })
        {
            throw new AuthorizationException("Bu işlem için yetkiniz yok.");
        }
        var existing = await quotes.ListDuplicateKeysAsync(cancellationToken);
        var validator = new QuoteFieldsValidator(timeProvider);
        var today = OrganizationClock.Today(timeProvider);

        List<(int, string, CellError)> errors = [];
        List<(int, string, CellError)> duplicates = [];
        List<QuoteImportRow> valid = [];
        foreach (var row in rows)
        {
            var cellOf = sheet.Columns.ToDictionary(
                c => c.Key,
                c => $"{c.Value}{row.RowNumber.ToString(Invariant)}",
                StringComparer.Ordinal
            );
            var rowErrors = new List<(int, string, CellError)>();
            void Fail(string header, string message) =>
                rowErrors.Add(
                    (row.RowNumber, cellOf[header], new CellError(cellOf[header], message))
                );

            SpreadsheetCell? Cell(string header)
            {
                if (!sheet.Columns.TryGetValue(header, out var column))
                {
                    return null;
                }

                if (!row.Cells.TryGetValue(column, out var cell))
                {
                    return null;
                }

                if (cell.IsFormula)
                {
                    Fail(header, CustomerImportSheet.FormulaMessage);
                    return null;
                }

                return cell;
            }

            var customerCell = Cell(CustomerHeader);
            var subjectCell = Cell(SubjectHeader);
            var amountCell = Cell(AmountHeader);
            var quoteDateCell = Cell(QuoteDateHeader);
            var sentDateCell = Cell(SentDateHeader);
            var validUntilCell = Cell(ValidUntilHeader);
            var assigneeCell = Cell(AssigneeHeader);
            var noteCell = Cell(NoteHeader);
            var formulaCells = rowErrors.Select(e => e.Item2).ToHashSet(StringComparer.Ordinal);

            // Müşteri: mevcut kartın unvanı (0005 Req 3 anahtarı).
            CustomerTitleMatch? customer = null;
            if (!formulaCells.Contains(cellOf[CustomerHeader]))
            {
                if (
                    customerCell is not null
                    && titles.TryGetValue(CustomerText.TitleKey(customerCell.Text), out var match)
                )
                {
                    customer = match;
                }
                else
                {
                    Fail(CustomerHeader, UnknownCustomerMessage);
                }
            }

            var quoteDate = ParseDate(quoteDateCell, QuoteDateHeader, formulaCells, cellOf, Fail);
            if (quoteDateCell is null && !formulaCells.Contains(cellOf[QuoteDateHeader]))
            {
                Fail(QuoteDateHeader, QuoteDateRequiredMessage);
            }

            var validUntil = ParseDate(
                validUntilCell,
                ValidUntilHeader,
                formulaCells,
                cellOf,
                Fail
            );
            var sentDate = ParseDate(sentDateCell, SentDateHeader, formulaCells, cellOf, Fail);

            var fields = new QuoteFieldsInput(
                customer?.Id ?? Guid.NewGuid(),
                subjectCell?.Text ?? string.Empty,
                AmountText(amountCell),
                quoteDate,
                validUntil,
                noteCell?.Text
            );
            foreach (var failure in validator.Validate(fields).Errors)
            {
                if (
                    FieldHeaders.TryGetValue(failure.PropertyName, out var header)
                    && cellOf.TryGetValue(header, out var cell)
                    && !formulaCells.Contains(cell)
                    && !rowErrors.Any(e => e.Item2 == cell)
                )
                {
                    Fail(header, failure.ErrorMessage);
                }
            }

            var effectiveSent = sentDate ?? quoteDate;
            if (sentDate is { } sent && quoteDate is { } qd && sent < qd)
            {
                Fail(SentDateHeader, SentBeforeQuoteMessage);
            }
            else if (sentDate is { } future && future > today)
            {
                Fail(SentDateHeader, SentInFutureMessage);
            }

            var assignee = importer;
            if (assigneeCell is not null)
            {
                if (!eligible.TryGetValue(User.NormalizeEmail(assigneeCell.Text), out var found))
                {
                    Fail(AssigneeHeader, UnknownAssigneeMessage);
                }
                else
                {
                    assignee = found;
                }
            }

            if (rowErrors.Count > 0)
            {
                errors.AddRange(rowErrors);
                continue;
            }

            var content = new QuoteContent(
                fields.Subject,
                QuoteAmount.Parse(fields.Amount),
                quoteDate!.Value,
                validUntil,
                fields.Note
            );
            var key = new QuoteDuplicateKey(
                customer!.Id,
                QuoteRevision.NormalizeSubject(content.Subject),
                content.Amount.Value,
                content.QuoteDate
            );
            if (existing.TryGetValue(key, out var number))
            {
                var cell = cellOf[CustomerHeader];
                duplicates.Add(
                    (
                        row.RowNumber,
                        cell,
                        new CellError(
                            cell,
                            $"Kurumda aynı müşteri, konu, tutar ve teklif tarihiyle bir teklif var ({number})."
                        )
                    )
                );
            }

            valid.Add(
                new QuoteImportRow(
                    row.RowNumber,
                    customer.Title,
                    assignee,
                    new SentQuoteDraft(customer.Id, assignee.Id, content, effectiveSent!.Value)
                )
            );
        }

        var (firstErrors, moreErrors) = ImportFile.Cap(errors);
        var (firstDuplicates, moreDuplicates) = ImportFile.Cap(duplicates);
        return new QuoteImportCheck(
            errors.Count == 0 ? valid : [],
            firstErrors,
            moreErrors,
            errors.Count == 0 ? firstDuplicates : [],
            errors.Count == 0 ? moreDuplicates : 0,
            sheet.Ignored
        );
    }

    /// <summary>
    /// Tutar: metin hücresi olduğu gibi (0006 kuralı denetler). Sayı hücresi Excel'in hassasiyetiyle (15 anlamlı basamak)
    /// okunur: Excel sayıyı XML'e 17 basamakla yazabilir (4,1 → <c>4.0999999999999996</c>); <c>(decimal)double</c> 15
    /// basamağa yuvarlar (review 1 H-1, Known traps). Gerçekten 3 ondalıklı değer (1,005) yine reddedilir.
    /// </summary>
    private static string AmountText(SpreadsheetCell? cell)
    {
        if (cell is null)
        {
            return string.Empty;
        }

        if (
            cell.Kind != SpreadsheetCellKind.Number
            || !double.TryParse(cell.Text, NumberStyles.Float, Invariant, out var number)
            || !double.IsFinite(number)
            || Math.Abs(number) >= (double)decimal.MaxValue
        )
        {
            return cell.Text;
        }

        return ((decimal)number).ToString(Turkish);
    }

    /// <summary>Tarih: tarih hücresi ya da <c>GG.AA.YYYY</c> metni; başka biçim satır hatasıdır.</summary>
    private static DateOnly? ParseDate(
        SpreadsheetCell? cell,
        string header,
        HashSet<string> formulaCells,
        Dictionary<string, string> cellOf,
        Action<string, string> fail
    )
    {
        if (cell is null || formulaCells.Contains(cellOf[header]))
        {
            return null;
        }

        if (
            cell.Kind is SpreadsheetCellKind.Date or SpreadsheetCellKind.Text
            && DateOnly.TryParseExact(
                cell.Text.Trim(),
                DateFormats,
                Invariant,
                DateTimeStyles.None,
                out var date
            )
        )
        {
            return date;
        }

        fail(header, $"{header} GG.AA.YYYY biçiminde olmalı.");
        return null;
    }

    private sealed record QuoteFieldsInput(
        Guid CustomerId,
        string Subject,
        string Amount,
        DateOnly? QuoteDate,
        DateOnly? ValidUntil,
        string? Note
    ) : IQuoteFields;
}
