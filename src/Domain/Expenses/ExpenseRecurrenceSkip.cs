using CompanyScorecard.Domain.Common;

namespace CompanyScorecard.Domain.Expenses;

/// <summary>
/// "Bu ay atla" (spec 0019 Req 7): kuralın bu ayı bir daha önerilmez. Kural ve ay başına tek satır (benzersiz
/// indeks). O aya elle gider eklenebilir.
/// </summary>
public sealed class ExpenseRecurrenceSkip : ITenantOwned
{
    private ExpenseRecurrenceSkip() { }

    public Guid Id { get; private init; }

    public Guid OrganizationId { get; private init; }

    public Guid RecurrenceId { get; private init; }

    public Period Period { get; private init; }

    public Guid SkippedBy { get; private init; }

    public DateTimeOffset SkippedAt { get; private init; }

    public static ExpenseRecurrenceSkip Of(
        ExpenseRecurrence recurrence,
        Period period,
        Guid userId,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(recurrence);
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(userId));
        }

        return new ExpenseRecurrenceSkip
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = recurrence.OrganizationId,
            RecurrenceId = recurrence.Id,
            Period = period,
            SkippedBy = userId,
            SkippedAt = now,
        };
    }
}
