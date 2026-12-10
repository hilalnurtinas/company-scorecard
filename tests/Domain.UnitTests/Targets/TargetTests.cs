using System.Reflection;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Targets;

namespace CompanyScorecard.Domain.UnitTests.Targets;

/// <summary>
/// Spec 0015 — AC-1 (koy, değiştir, kaldır; aynı değer değişiklik değildir), AC-4 (değer sınırları), AC-5
/// (tarihçe satırı ve geçmiş ay kuralı; plan R6).
/// </summary>
public sealed class TargetTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 10);

    [Fact]
    public void Target_SetChangeRemove_SameValueNoChange()
    {
        var organizationId = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();
        var target = Target.New(organizationId, 2026, TargetScope.Month, 12, Now);
        target.Amount.ShouldBeNull();

        var set = target.Set(Amount("450.000"), userId, Today, Now).ShouldNotBeNull();
        target.Amount.ShouldBe(450_000m);
        set.Kind.ShouldBe(TargetChangeKind.Set);
        (set.PreviousAmount, set.Amount).ShouldBe((null, 450_000m));
        set.TargetId.ShouldBe(target.Id);
        set.OrganizationId.ShouldBe(organizationId);
        set.ChangedBy.ShouldBe(userId);
        set.ChangedAt.ShouldBe(Now);
        set.Id.Version.ShouldBe(7);

        // Aynı değer (başka yazımla da) değişiklik değildir: tarihçe satırı yok, tutar aynı.
        target.Set(Amount("450000"), userId, Today, Now).ShouldBeNull();
        target.Amount.ShouldBe(450_000m);

        var changed = target.Set(Amount("400.000"), userId, Today, Now).ShouldNotBeNull();
        changed.Kind.ShouldBe(TargetChangeKind.Changed);
        (changed.PreviousAmount, changed.Amount).ShouldBe((450_000m, 400_000m));
        target.Amount.ShouldBe(400_000m);

        var removed = target.Remove(userId, Today, Now).ShouldNotBeNull();
        removed.Kind.ShouldBe(TargetChangeKind.Removed);
        (removed.PreviousAmount, removed.Amount).ShouldBe((400_000m, null));
        target.Amount.ShouldBeNull();

        // Kaldırılmış hedefi yeniden kaldırmak değişiklik değildir; yeniden konabilir.
        target.Remove(userId, Today, Now).ShouldBeNull();
        var again = target.Set(Amount("1"), userId, Today, Now).ShouldNotBeNull();
        again.Kind.ShouldBe(TargetChangeKind.Set);
        target.Amount.ShouldBe(1m);

        // Ayrıştırılmamış (0) tutar konamaz; boş kullanıcıyla değişiklik olmaz.
        Should.Throw<ArgumentOutOfRangeException>(() => target.Set(default, userId, Today, Now));
        Should.Throw<ArgumentException>(() => target.Set(Amount("2"), Guid.Empty, Today, Now));
        target.Amount.ShouldBe(1m);

        // Tarihçe satırında değiştiren metot ve dışarıya açık setter yoktur (salt ekleme).
        typeof(TargetChange)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.SetMethod is { IsPublic: true })
            .ShouldBeEmpty();
        typeof(TargetChange)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName)
            .ShouldBeEmpty();
        typeof(TargetChange)
            .GetProperties()
            .Where(p => p.PropertyType == typeof(string))
            .ShouldBeEmpty("tarihçe serbest metin tutmaz");
    }

    [Fact]
    public void Target_InvalidPeriod_Rejected()
    {
        Should.Throw<ArgumentOutOfRangeException>(() =>
            Target.New(Guid.CreateVersion7(), 2026, TargetScope.Month, 13, Now)
        );
        Should.Throw<ArgumentOutOfRangeException>(() =>
            Target.New(Guid.CreateVersion7(), 2026, TargetScope.Quarter, 5, Now)
        );
        Should.Throw<ArgumentOutOfRangeException>(() =>
            Target.New(Guid.CreateVersion7(), 2026, TargetScope.Month, 0, Now)
        );
        Target.IsValidPeriod(2026, TargetScope.Quarter, 4).ShouldBeTrue();
        Target.IsValidPeriod(2026, (TargetScope)9, 1).ShouldBeFalse();
    }

    [Theory]
    [InlineData("1", 1)]
    [InlineData("450.000", 450_000)]
    [InlineData("450000", 450_000)]
    [InlineData(" 450.000 ", 450_000)]
    [InlineData("1.000", 1_000)]
    [InlineData("999.999.999.999", 999_999_999_999)]
    [InlineData("999999999999", 999_999_999_999)]
    [InlineData("0450", 450)]
    public void TargetAmount_Bounds(string text, long expected)
    {
        TargetAmount.TryParse(text, out var amount, out var error).ShouldBeTrue(text);
        error.ShouldBeNull();
        amount.Value.ShouldBe(expected);
        amount
            .ToString()
            .ShouldBe(expected.ToString(System.Globalization.CultureInfo.InvariantCulture));

        // Kuruş, yanlış gruplama, 0, negatif, sayı olmayan, boş → ilk mesaj; üst sınır + 1 → ikinci mesaj.
        foreach (
            var invalid in new[]
            {
                "450.000,50",
                "450000,00",
                "45.00",
                "4.50.000",
                "450.0000",
                "450,000",
                "0",
                "000",
                "0.000",
                "-1",
                "-450.000",
                "-9999999999999",
                "abc",
                "1e6",
                "₺450.000",
                "450 000",
                "٤٥٠",
                "",
                "   ",
                null,
                new string('1', TargetAmount.MaxInputLength + 1),
            }
        )
        {
            TargetAmount.TryParse(invalid, out _, out var e).ShouldBeFalse(invalid);
            e.ShouldBe(TargetAmountError.Invalid, invalid);
        }

        foreach (
            var tooLarge in new[]
            {
                "1.000.000.000.000",
                "1000000000000",
                "99999999999999999999999999999999999",
            }
        )
        {
            TargetAmount.TryParse(tooLarge, out _, out var e).ShouldBeFalse(tooLarge);
            e.ShouldBe(TargetAmountError.TooLarge, tooLarge);
        }

        TargetAmount.Validate(0.5m).ShouldBe(TargetAmountError.Invalid);
        TargetAmount.Validate(1.10m).ShouldBe(TargetAmountError.Invalid);
        TargetAmount.Validate(TargetAmount.Max + 1).ShouldBe(TargetAmountError.TooLarge);
        TargetAmount.Validate(1.00m).ShouldBeNull();
    }

    [Fact]
    public void TargetChange_PastPeriodRule()
    {
        var userId = Guid.CreateVersion7();
        var december = new DateOnly(2026, 12, 1);

        // Ay: dönem < bu ay. Kasım Aralık'ta geçmiş, Aralık değil.
        Change(TargetScope.Month, 11, december).PastMonthCorrection.ShouldBeTrue();
        Change(TargetScope.Month, 12, december).PastMonthCorrection.ShouldBeFalse();
        // Yıl dönümü: 2026 Aralık hedefi 2027 Ocak'ta geçmiş ay; Aralık içinde değil.
        Change(TargetScope.Month, 12, new DateOnly(2027, 1, 1)).PastMonthCorrection.ShouldBeTrue();
        Change(TargetScope.Month, 12, new DateOnly(2026, 12, 31))
            .PastMonthCorrection.ShouldBeFalse();

        // Çeyrek: son ayı < bu ay. 4. çeyrek Aralık'ta geçmiş değil, 3. çeyrek geçmiş.
        Change(TargetScope.Quarter, 4, december).PastMonthCorrection.ShouldBeFalse();
        Change(TargetScope.Quarter, 3, december).PastMonthCorrection.ShouldBeTrue();
        Change(TargetScope.Quarter, 4, new DateOnly(2026, 11, 30))
            .PastMonthCorrection.ShouldBeFalse();
        Change(TargetScope.Quarter, 3, new DateOnly(2026, 9, 30))
            .PastMonthCorrection.ShouldBeFalse();
        Change(TargetScope.Quarter, 3, new DateOnly(2026, 10, 1))
            .PastMonthCorrection.ShouldBeTrue();

        // Kurumun takvimi (İstanbul): 30 Kasım 21:30Z = 1 Aralık 00:30 → Aralık; Kasım geçmiş ay.
        var boundary = OrganizationClock.Today(
            new DateTimeOffset(2026, 11, 30, 21, 30, 0, TimeSpan.Zero)
        );
        boundary.ShouldBe(new DateOnly(2026, 12, 1));
        Change(TargetScope.Month, 11, boundary).PastMonthCorrection.ShouldBeTrue();
        var before = OrganizationClock.Today(
            new DateTimeOffset(2026, 11, 30, 20, 59, 0, TimeSpan.Zero)
        );
        Change(TargetScope.Month, 11, before).PastMonthCorrection.ShouldBeFalse();

        // Kaldırma da aynı kurala tabidir.
        var target = Target.New(Guid.CreateVersion7(), 2026, TargetScope.Month, 11, Now);
        target
            .Set(Amount("400.000"), userId, new DateOnly(2026, 11, 5), Now)!
            .PastMonthCorrection.ShouldBeFalse();
        target.Remove(userId, december, Now)!.PastMonthCorrection.ShouldBeTrue();

        target.LastPeriod.ShouldBe(new Period(2026, 11));
        Target.LastPeriodOf(2026, TargetScope.Quarter, 1).ShouldBe(new Period(2026, 3));
        Target.LastPeriodOf(2026, TargetScope.Quarter, 4).ShouldBe(new Period(2026, 12));

        TargetChange Change(TargetScope scope, int index, DateOnly today) =>
            Target
                .New(Guid.CreateVersion7(), 2026, scope, index, Now)
                .Set(Amount("100.000"), userId, today, Now)!;
    }

    internal static TargetAmount Amount(string text) =>
        TargetAmount.TryParse(text, out var amount, out _)
            ? amount
            : throw new FormatException(text);
}
