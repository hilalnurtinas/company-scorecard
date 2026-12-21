using CompanyScorecard.Domain.Users;

namespace CompanyScorecard.Domain.UnitTests.Users;

/// <summary>
/// Spec 0039 Req 2, 5 (ADR-0014) — oturum zinciri kuralları: 12 saat hareketsizlik, girişten en çok 7 gün; bir önceki
/// token 30 saniye içinde tolerans, sonra zincirin tamamı iptal.
/// </summary>
public sealed class RefreshSessionTests
{
    private static readonly DateTimeOffset Login = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Org = Guid.CreateVersion7();
    private static readonly Guid UserId = Guid.CreateVersion7();

    private static string Hash(char c) => new(c, RefreshSession.TokenHashLength);

    private static RefreshSession Started() =>
        RefreshSession.Start(Org, UserId, 3, Hash('a'), Login);

    /// <summary>
    /// timestamptz yalnız UTC ofseti yazabilir (Known traps; spec 0038 ve 0039 birleşiminde 500): ofsetli saatle gelen
    /// her zaman kayda UTC olarak girer, anı değişmez.
    /// </summary>
    [Fact]
    public void Times_AreStoredAsUtc_WhateverTheClockOffset()
    {
        var istanbul = new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.FromHours(3));
        var session = RefreshSession.Start(Org, UserId, 1, Hash('a'), istanbul);

        session.CreatedAt.Offset.ShouldBe(TimeSpan.Zero);
        session.CreatedAt.ShouldBe(istanbul);
        session.LastUsedAt.Offset.ShouldBe(TimeSpan.Zero);
        session.AbsoluteExpiresAt.Offset.ShouldBe(TimeSpan.Zero);

        session.Use(Hash('a'), Hash('b'), istanbul.AddMinutes(5));
        session.LastUsedAt.Offset.ShouldBe(TimeSpan.Zero);
        session.RotatedAt!.Value.Offset.ShouldBe(TimeSpan.Zero);

        session.Revoke(istanbul.AddMinutes(10)).ShouldBeTrue();
        session.RevokedAt!.Value.Offset.ShouldBe(TimeSpan.Zero);
    }

    [Fact]
    public void Start_CarriesAbsoluteExpiryAndOnlyHash()
    {
        var session = Started();

        session.OrganizationId.ShouldBe(Org);
        session.UserId.ShouldBe(UserId);
        session.SessionVersion.ShouldBe(3);
        session.TokenHash.ShouldBe(Hash('a'));
        session.PreviousTokenHash.ShouldBeNull();
        session.AbsoluteExpiresAt.ShouldBe(Login.AddDays(7));
        session.CurrentTokenExpiresAt.ShouldBe(Login.AddHours(12));
        session.IsOpenAt(Login).ShouldBeTrue();
        Should.Throw<ArgumentException>(() => RefreshSession.Start(Org, UserId, 1, "kisa", Login));
    }

    [Fact]
    public void Use_CurrentToken_RotatesAndKeepsPrevious()
    {
        var session = Started();
        var at = Login.AddMinutes(14);

        session.Use(Hash('a'), Hash('b'), at).ShouldBe(RefreshOutcome.Rotated);

        session.TokenHash.ShouldBe(Hash('b'));
        session.PreviousTokenHash.ShouldBe(Hash('a'));
        session.RotatedAt.ShouldBe(at);
        session.LastUsedAt.ShouldBe(at);
        session.AbsoluteExpiresAt.ShouldBe(Login.AddDays(7), "mutlak sınır zincirle taşınır");
    }

    [Fact]
    public void RefreshSession_IdleAndAbsoluteLimits()
    {
        // 11 sa 59 dk kullanılmamış token yenilenir.
        var fresh = Started();
        fresh
            .Use(Hash('a'), Hash('b'), Login.AddHours(11).AddMinutes(59))
            .ShouldBe(RefreshOutcome.Rotated);

        // 12 sa 1 dk kullanılmamış token reddedilir; zincir değişmez.
        var idle = Started();
        idle.Use(Hash('a'), Hash('b'), Login.AddHours(12).AddMinutes(1))
            .ShouldBe(RefreshOutcome.Invalid);
        idle.TokenHash.ShouldBe(Hash('a'));
        idle.RevokedAt.ShouldBeNull();

        // Sürekli kullanılan zincir girişten 7 gün sonra reddedilir.
        var busy = Started();
        var at = Login;
        var current = 'a';
        while (at.AddHours(11) < Login.AddDays(7))
        {
            at = at.AddHours(11);
            var next = (char)(current == 'a' ? 'b' : 'a');
            busy.Use(Hash(current), Hash(next), at).ShouldBe(RefreshOutcome.Rotated, at.ToString());
            current = next;
        }

        var next7 = (char)(current == 'a' ? 'b' : 'a');
        busy.Use(Hash(current), Hash(next7), Login.AddDays(7)).ShouldBe(RefreshOutcome.Invalid);
        busy.CurrentTokenExpiresAt.ShouldBeLessThanOrEqualTo(Login.AddDays(7));
    }

    [Fact]
    public void RefreshSession_ReuseWithinGrace_NoRevoke()
    {
        var session = Started();
        var rotatedAt = Login.AddMinutes(14);
        session.Use(Hash('a'), Hash('b'), rotatedAt).ShouldBe(RefreshOutcome.Rotated);

        session.Use(Hash('a'), Hash('c'), rotatedAt.AddSeconds(30)).ShouldBe(RefreshOutcome.Grace);

        session.RevokedAt.ShouldBeNull();
        session.TokenHash.ShouldBe(Hash('b'), "toleransta yeni token üretilmez");
        session
            .Use(Hash('b'), Hash('c'), rotatedAt.AddSeconds(31))
            .ShouldBe(RefreshOutcome.Rotated);
    }

    [Fact]
    public void RefreshSession_ReuseAfterGrace_RevokesChain()
    {
        var session = Started();
        var rotatedAt = Login.AddMinutes(14);
        session.Use(Hash('a'), Hash('b'), rotatedAt).ShouldBe(RefreshOutcome.Rotated);

        session
            .Use(Hash('a'), Hash('c'), rotatedAt.AddSeconds(31))
            .ShouldBe(RefreshOutcome.ReuseRevoked);

        session.RevokedAt.ShouldBe(rotatedAt.AddSeconds(31));
        session.IsOpenAt(rotatedAt.AddSeconds(32)).ShouldBeFalse();
        session
            .Use(Hash('b'), Hash('c'), rotatedAt.AddSeconds(32))
            .ShouldBe(RefreshOutcome.Invalid, "zincirin güncel token'ı da reddedilir");
        session
            .Use(Hash('a'), Hash('c'), rotatedAt.AddSeconds(33))
            .ShouldBe(RefreshOutcome.Invalid);
    }

    [Fact]
    public void Use_UnknownHash_Invalid_NoChange()
    {
        var session = Started();

        session.Use(Hash('z'), Hash('b'), Login.AddMinutes(1)).ShouldBe(RefreshOutcome.Invalid);

        session.TokenHash.ShouldBe(Hash('a'));
        session.RevokedAt.ShouldBeNull();
    }

    [Fact]
    public void Revoke_Idempotent_ThenEveryTokenInvalid()
    {
        var session = Started();

        session.Revoke(Login.AddMinutes(5)).ShouldBeTrue();
        session.Revoke(Login.AddMinutes(6)).ShouldBeFalse();

        session.RevokedAt.ShouldBe(Login.AddMinutes(5));
        session.Use(Hash('a'), Hash('b'), Login.AddMinutes(7)).ShouldBe(RefreshOutcome.Invalid);
    }
}
