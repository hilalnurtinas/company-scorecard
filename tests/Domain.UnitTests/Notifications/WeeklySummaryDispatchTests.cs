using CompanyScorecard.Domain.Notifications;
using CompanyScorecard.Domain.Users;

namespace CompanyScorecard.Domain.UnitTests.Notifications;

/// <summary>
/// Spec 0038 — AC-3, AC-7, AC-8 (Req 2, 12): rol varsayılanı; gönderim kaydı en çok 3 deneme, başarısızdan sonra en az
/// bir saat, gönderirken kalan kayıt 15 dakika sonra; gönderilmiş kayıt yeniden alınmaz; kayıtta kişisel veri alanı yok.
/// </summary>
public sealed class WeeklySummaryDispatchTests
{
    private static readonly DateTimeOffset At0800 = new(2026, 12, 21, 5, 0, 0, TimeSpan.Zero);

    private static readonly SummaryWeek Week = new(new DateOnly(2026, 12, 21));

    [Theory]
    [InlineData(UserRole.Owner, null, true)]
    [InlineData(UserRole.Sales, null, false)]
    [InlineData(UserRole.Finance, null, false)]
    [InlineData(UserRole.Viewer, null, false)]
    [InlineData(UserRole.Owner, false, false)]
    [InlineData(UserRole.Finance, true, true)]
    [InlineData(UserRole.Sales, true, true)]
    public void Preference_RoleDefaultOrExplicitChoice(
        UserRole role,
        bool? explicitChoice,
        bool expected
    ) => WeeklySummaryPreference.IsEnabled(explicitChoice, role).ShouldBe(expected);

    [Fact]
    public void Dispatch_Start_SendingFirstAttempt()
    {
        var dispatch = Start();

        dispatch.Status.ShouldBe(WeeklySummaryDispatchStatus.Sending);
        dispatch.Attempts.ShouldBe(1);
        dispatch.WeekStart.ShouldBe(Week.Monday);
        dispatch.LastAttemptAt.ShouldBe(At0800);
        dispatch.SentAt.ShouldBeNull();
    }

    [Fact]
    public void Dispatch_Sent_NeverRetried()
    {
        var dispatch = Start();
        dispatch.MarkSent(At0800);

        dispatch.Status.ShouldBe(WeeklySummaryDispatchStatus.Sent);
        dispatch.SentAt.ShouldBe(At0800);
        dispatch.CanRetry(At0800.AddHours(3)).ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => dispatch.Retry(At0800.AddHours(3)));
    }

    [Fact]
    public void Dispatch_Failed_RetriedHourlyAtMostThreeAttempts()
    {
        var dispatch = Start();
        dispatch.MarkFailed();

        dispatch.CanRetry(At0800.AddMinutes(59)).ShouldBeFalse();
        dispatch.CanRetry(At0800.AddHours(1)).ShouldBeTrue();
        dispatch.Retry(At0800.AddHours(1));
        dispatch.Attempts.ShouldBe(2);
        dispatch.Status.ShouldBe(WeeklySummaryDispatchStatus.Sending);
        dispatch.MarkFailed();

        dispatch.CanRetry(At0800.AddHours(1.5)).ShouldBeFalse();
        dispatch.Retry(At0800.AddHours(2));
        dispatch.Attempts.ShouldBe(3);
        dispatch.MarkFailed();

        dispatch.CanRetry(At0800.AddHours(3)).ShouldBeFalse();
        dispatch.CanRetry(At0800.AddDays(1)).ShouldBeFalse();
        dispatch.Status.ShouldBe(WeeklySummaryDispatchStatus.Failed);
    }

    [Fact]
    public void Dispatch_StaleSending_ReclaimableAfter15Minutes()
    {
        var dispatch = Start();

        dispatch.CanRetry(At0800.AddMinutes(14)).ShouldBeFalse();
        dispatch.CanRetry(At0800.AddMinutes(15)).ShouldBeTrue();
        dispatch.Retry(At0800.AddMinutes(15));
        dispatch.Attempts.ShouldBe(2);
    }

    [Fact]
    public void Dispatch_MarkWithoutSending_Rejected()
    {
        var dispatch = Start();
        dispatch.MarkFailed();

        Should.Throw<InvalidOperationException>(() => dispatch.MarkSent(At0800));
        Should.Throw<InvalidOperationException>(() => dispatch.MarkFailed());
    }

    [Fact]
    public void Dispatch_HasNoPersonalDataFields()
    {
        var names = typeof(WeeklySummaryDispatch)
            .GetProperties()
            .Select(p => p.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();

        names.ShouldBe([
            "Attempts",
            "Id",
            "LastAttemptAt",
            "OrganizationId",
            "SentAt",
            "Status",
            "UserId",
            "Version",
            "WeekStart",
        ]);
    }

    private static WeeklySummaryDispatch Start() =>
        WeeklySummaryDispatch.Start(Guid.NewGuid(), Week, Guid.NewGuid(), At0800);
}
