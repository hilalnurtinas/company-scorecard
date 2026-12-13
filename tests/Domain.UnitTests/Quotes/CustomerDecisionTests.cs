using System.Reflection;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Quotes;

namespace CompanyScorecard.Domain.UnitTests.Quotes;

/// <summary>
/// Spec 0030 — karar (Req 2: ad soyad 1–100, kontrol karakteri yok; gerekçe ≤500, yalnız redde, boşluk = yok;
/// AC-1, AC-3) ve olay (Req 10: ad ve gerekçe yok, kullanıcısız; ayrı varlık türü).
/// </summary>
public sealed class CustomerDecisionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 11, 20, 0, TimeSpan.Zero);
    private static readonly Guid Org = Guid.CreateVersion7();
    private static readonly Guid Quote = Guid.CreateVersion7();
    private static readonly Guid Link = Guid.CreateVersion7();

    private static CustomerDecision Decide(
        CustomerDecisionKind kind,
        string? name,
        string? reason = null
    ) => CustomerDecision.Create(Org, Quote, 1, Link, kind, name, reason, Now);

    [Fact]
    public void Approve_records_bound_revision_and_trimmed_name()
    {
        var decision = Decide(CustomerDecisionKind.Approved, "  Can Yıldız ");

        decision.Kind.ShouldBe(CustomerDecisionKind.Approved);
        decision.Name.ShouldBe("Can Yıldız");
        decision.Reason.ShouldBeNull();
        decision.RevisionNo.ShouldBe(1);
        decision.QuoteId.ShouldBe(Quote);
        decision.ShareLinkId.ShouldBe(Link);
        decision.OrganizationId.ShouldBe(Org);
        decision.DecidedAt.ShouldBe(Now);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Can\nYıldız")]
    [InlineData("Can\r\nYıldız")]
    [InlineData("Can\tYıldız")]
    [InlineData("Can\u0000Yıldız")]
    public void Invalid_name_is_rejected(string? name)
    {
        CustomerDecision.IsValidName(name).ShouldBeFalse();
        Should.Throw<ArgumentException>(() => Decide(CustomerDecisionKind.Approved, name));
    }

    [Fact]
    public void Name_length_bounds_1_and_100_accepted_101_rejected()
    {
        Decide(CustomerDecisionKind.Approved, "Ç").Name.ShouldBe("Ç");
        Decide(CustomerDecisionKind.Approved, new string('ş', 100)).Name.Length.ShouldBe(100);
        Decide(CustomerDecisionKind.Approved, " " + new string('a', 100) + " ")
            .Name.Length.ShouldBe(100);
        Should.Throw<ArgumentException>(() =>
            Decide(CustomerDecisionKind.Approved, new string('a', 101))
        );
    }

    [Fact]
    public void Turkish_letters_and_punctuation_accepted()
    {
        Decide(CustomerDecisionKind.Approved, "Ğülşen Öztürk-İnce (Satın Alma), Dr.")
            .Name.ShouldBe("Ğülşen Öztürk-İnce (Satın Alma), Dr.");
    }

    [Fact]
    public void Reason_bounds_500_accepted_501_rejected()
    {
        Decide(CustomerDecisionKind.Rejected, "Can", new string('r', 500))
            .Reason!.Length.ShouldBe(500);
        Should.Throw<ArgumentException>(() =>
            Decide(CustomerDecisionKind.Rejected, "Can", new string('r', 501))
        );
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \n  ")]
    public void Whitespace_reason_is_stored_as_none(string? reason)
    {
        Decide(CustomerDecisionKind.Rejected, "Can", reason).Reason.ShouldBeNull();
    }

    [Fact]
    public void Reason_keeps_line_breaks_and_is_trimmed()
    {
        Decide(CustomerDecisionKind.Rejected, "Can", "  Bütçe\nyetmiyor  ")
            .Reason.ShouldBe("Bütçe\nyetmiyor");
    }

    // Review 1 L-2: satır sonu ve sekme serbest; NUL ve diğer kontrol karakterleri reddedilir.
    [Theory]
    [InlineData("a\u0000b")]
    [InlineData("a\u0007b")]
    [InlineData("a\u001bb")]
    [InlineData("a\u0085b")]
    public void Reason_with_control_characters_is_rejected(string reason)
    {
        CustomerDecision.IsValidReason(reason).ShouldBeFalse();
        Should.Throw<ArgumentException>(() => Decide(CustomerDecisionKind.Rejected, "Can", reason));
    }

    [Fact]
    public void Reason_allows_line_breaks_and_tabs()
    {
        CustomerDecision.IsValidReason("satır\r\nikinci\tsekme").ShouldBeTrue();
    }

    [Fact]
    public void Approve_takes_no_reason()
    {
        Should.Throw<ArgumentException>(() =>
            Decide(CustomerDecisionKind.Approved, "Can", "gerekçe")
        );
    }

    [Fact]
    public void Error_messages_do_not_echo_the_input()
    {
        var exception = Should.Throw<ArgumentException>(() =>
            Decide(CustomerDecisionKind.Rejected, "Gizli Ad", new string('x', 501))
        );
        exception.Message.ShouldNotContain("Gizli");
        exception.Message.ShouldNotContain("xxxx");
    }

    // AC-6, invariant 3 (birinci katman): kararda değiştiren metot ve dışarıya açık setter yoktur (review 1 L-3).
    [Fact]
    public void Decision_has_no_public_setter_or_mutating_method()
    {
        typeof(CustomerDecision)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.SetMethod is { IsPublic: true })
            .ShouldBeEmpty();
        typeof(CustomerDecision)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName)
            .ShouldBeEmpty();
    }

    [Theory]
    [InlineData(CustomerDecisionKind.Approved, EventLogType.CustomerApproved)]
    [InlineData(CustomerDecisionKind.Rejected, EventLogType.CustomerRejected)]
    public void Event_holds_quote_and_revision_without_name_reason_or_user(
        CustomerDecisionKind kind,
        EventLogType type
    )
    {
        var decision = Decide(
            kind,
            "Can Yıldız",
            kind == CustomerDecisionKind.Rejected ? "Bütçe" : null
        );

        var entry = EventLogEntry.CustomerDecided(decision);

        entry.Type.ShouldBe(type);
        entry.EntityType.ShouldBe(EventLogEntry.CustomerDecisionEntityType);
        entry.EntityId.ShouldBe(decision.Id);
        entry.RelatedEntityId.ShouldBe(Quote);
        entry.RevisionNo.ShouldBe(1);
        entry.UserId.ShouldBeNull();
        entry.OrganizationId.ShouldBe(Org);
        entry.OccurredAt.ShouldBe(Now);
        entry.ToStatus.ShouldBeNull();
    }
}
