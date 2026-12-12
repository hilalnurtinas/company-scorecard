namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>CreateExpenseRequest</c> (spec 0019 Req 4, 6). Alanlar serbesttir; eksik ya
/// da kural dışı her alan kendi mesajıyla 400 döner (sunucu ayrıştırır; plan R8). Kurum kimliği yoktur (yasak 6).
/// </summary>
public sealed class CreateExpenseRequest
{
    public DateOnly? Date { get; init; }

    public Guid? CategoryId { get; init; }

    /// <summary>tr-TR: 12.500,50.</summary>
    public string? Amount { get; init; }

    public string? Description { get; init; }

    public bool RepeatMonthly { get; init; }

    /// <summary>YYYY-AA; isteğe bağlı bitiş ayı.</summary>
    public string? EndPeriod { get; init; }
}

/// <summary><c>contracts/openapi.json</c> → <c>UpdateExpenseRequest</c> (spec 0019 Req 4, 11).</summary>
public sealed class UpdateExpenseRequest
{
    public DateOnly? Date { get; init; }

    public Guid? CategoryId { get; init; }

    public string? Amount { get; init; }

    public string? Description { get; init; }

    public required uint Version { get; init; }
}

/// <summary><c>contracts/openapi.json</c> → <c>UpdateExpenseRecurrenceRequest</c> (spec 0019 Req 8).</summary>
public sealed class UpdateExpenseRecurrenceRequest
{
    public Guid? CategoryId { get; init; }

    public string? Amount { get; init; }

    public string? Description { get; init; }

    /// <summary>YYYY-AA; boş = bitiş yok.</summary>
    public string? EndPeriod { get; init; }

    public required uint Version { get; init; }
}

/// <summary><c>contracts/openapi.json</c> → <c>EndExpenseRecurrenceRequest</c> (spec 0019 Req 8).</summary>
public sealed class EndExpenseRecurrenceRequest
{
    /// <summary>YYYY-AA: bu ay son ay olur.</summary>
    public required string Period { get; init; }

    public required uint Version { get; init; }
}

/// <summary><c>contracts/openapi.json</c> → <c>SaveExpenseCategoryRequest</c> (spec 0019 Req 5).</summary>
public sealed class SaveExpenseCategoryRequest
{
    public string? Name { get; init; }
}
