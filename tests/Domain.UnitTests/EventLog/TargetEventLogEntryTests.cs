using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Targets;
using CompanyScorecard.Domain.UnitTests.Targets;

namespace CompanyScorecard.Domain.UnitTests.EventLog;

/// <summary>
/// Spec 0015 — Req 10, AC-5: "Hedef değişti" olayı dönem (çeyrekte son ay), eski ve yeni değer, kapsam ve
/// geçmiş ay işaretini tarihçe satırıyla aynı taşır; ilgili varlık tarihçe satırıdır; metin yoktur.
/// </summary>
public sealed class TargetEventLogEntryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 14, 48, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 5);

    [Fact]
    public void TargetChanged_CarriesChangeDetails()
    {
        var userId = Guid.CreateVersion7();
        var november = Target.New(Guid.CreateVersion7(), 2026, TargetScope.Month, 11, Now);
        var set = november.Set(
            TargetTests.Amount("450.000"),
            userId,
            new DateOnly(2026, 6, 15),
            Now
        )!;
        var first = EventLogEntry.TargetChanged(november, set);
        first.Type.ShouldBe(EventLogType.TargetChanged);
        first.EntityType.ShouldBe(EventLogEntry.TargetEntityType);
        first.EntityId.ShouldBe(november.Id);
        first.OrganizationId.ShouldBe(november.OrganizationId);
        first.RelatedEntityId.ShouldBe(set.Id);
        first.Period.ShouldBe(new Period(2026, 11));
        first.TargetScope.ShouldBe(TargetScope.Month);
        (first.PreviousAmount, first.Amount).ShouldBe((null, 450_000m));
        first.PastMonthCorrection.ShouldBe(false);
        first.UserId.ShouldBe(userId);
        first.OccurredAt.ShouldBe(Now);
        first.ToStatus.ShouldBeNull();
        first.JobNumber.ShouldBeNull();

        var changed = november.Set(TargetTests.Amount("400.000"), userId, Today, Now)!;
        var correction = EventLogEntry.TargetChanged(november, changed);
        (correction.PreviousAmount, correction.Amount).ShouldBe((450_000m, 400_000m));
        correction.PastMonthCorrection.ShouldBe(true);

        var removed = november.Remove(userId, Today, Now)!;
        var removal = EventLogEntry.TargetChanged(november, removed);
        (removal.PreviousAmount, removal.Amount).ShouldBe((400_000m, null));

        // Çeyrek: dönem son ayın dönemi; 4. çeyrek Aralık'ta geçmiş değil.
        var q4 = Target.New(Guid.CreateVersion7(), 2026, TargetScope.Quarter, 4, Now);
        var manual = EventLogEntry.TargetChanged(
            q4,
            q4.Set(TargetTests.Amount("1.300.000"), userId, Today, Now)!
        );
        manual.Period.ShouldBe(new Period(2026, 12));
        manual.TargetScope.ShouldBe(TargetScope.Quarter);
        manual.PastMonthCorrection.ShouldBe(false);

        // Başka hedefin ya da eski bir değişikliğin olayı yazılmaz.
        Should.Throw<InvalidOperationException>(() => EventLogEntry.TargetChanged(q4, removed));
        Should.Throw<InvalidOperationException>(() => EventLogEntry.TargetChanged(november, set));

        // Olay kaydında metin alanı yalnız varlık türü ve iş numarasıdır.
        typeof(EventLogEntry)
            .GetProperties()
            .Where(p => p.PropertyType == typeof(string))
            .Select(p => p.Name)
            .ShouldBe(["EntityType", "JobNumber"], ignoreOrder: true);
    }
}
