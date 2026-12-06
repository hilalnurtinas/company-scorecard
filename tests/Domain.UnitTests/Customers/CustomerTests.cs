using CompanyScorecard.Domain.Customers;

namespace CompanyScorecard.Domain.UnitTests.Customers;

/// <summary>Spec 0005, Req 2, 3, 9: boşluk düzeltmesi, anahtarlar, etiket kuralları, alan sınırları.</summary>
public sealed class CustomerTests
{
    private static readonly Guid OrganizationId = Guid.CreateVersion7();
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_Whitespace_TrimmedAndCollapsed()
    {
        var customer = Create(
            title: "  Ilgaz \t  Yapı   Ltd.  ",
            contactName: "  Ayşe   Demir ",
            email: "  ayse@ilgaz.example ",
            phone: " +90  (532)  111 22 33 ",
            tags: ["  Öncelikli   müşteri "]
        );

        customer.Title.ShouldBe("Ilgaz Yapı Ltd.");
        customer.ContactName.ShouldBe("Ayşe Demir");
        customer.Email.ShouldBe("ayse@ilgaz.example");
        customer.Phone.ShouldBe("+90 (532) 111 22 33");
        customer.Tags.ShouldBe(["Öncelikli müşteri"]);
        customer.OrganizationId.ShouldBe(OrganizationId);
        customer.CreatedAt.ShouldBe(Now);
        customer.UpdatedAt.ShouldBe(Now);
        customer.Id.Version.ShouldBe(7);
    }

    [Fact]
    public void Create_BlankOptionalFields_StoredAsNotEntered()
    {
        var customer = Create(
            title: "Boreas",
            contactName: "   ",
            email: "",
            phone: " \t ",
            tags: ["  ", ""]
        );

        customer.ContactName.ShouldBeNull();
        customer.Email.ShouldBeNull();
        customer.Phone.ShouldBeNull();
        customer.Tags.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("İLGAZ", "ilgaz")]
    [InlineData("ILGAZ", "ılgaz")]
    [InlineData("  İlgaz   Yapı ", "ilgaz yapı")]
    [InlineData("Çınar Ltd.", "çınar ltd.")]
    public void TitleKey_TurkishLowerAfterWhitespaceFix(string title, string expected) =>
        CustomerText.TitleKey(title).ShouldBe(expected);

    [Fact]
    public void TitleKey_SameTitleVariants_Equal()
    {
        var key = CustomerText.TitleKey("İlgaz Yapı");
        CustomerText.TitleKey("ilgaz yapı").ShouldBe(key);
        CustomerText.TitleKey("İLGAZ YAPI").ShouldBe(key);
        CustomerText.TitleKey("  İlgaz    Yapı  ").ShouldBe(key);
    }

    [Fact]
    public void TitleKey_PunctuationDiffers_NotEqual() =>
        CustomerText.TitleKey("Ilgaz Ltd.").ShouldNotBe(CustomerText.TitleKey("Ilgaz Ltd"));

    [Theory]
    [InlineData("Çınar Mimarlık", "cinar mimarlik")]
    [InlineData("ILGAZ", "ilgaz")]
    [InlineData("Ilgaz", "ilgaz")]
    [InlineData("İlgaz", "ilgaz")]
    [InlineData("Şeker Öğün Ütü", "seker ogun utu")]
    [InlineData("Kâğıt", "kagit")]
    public void Fold_TurkishCharactersAndCase_Folded(string text, string expected) =>
        CustomerText.Fold(text).ShouldBe(expected);

    [Fact]
    public void SearchKey_TitleContactAndTags_Folded()
    {
        var customer = Create(
            title: "Çınar Mimarlık",
            contactName: "Gülşen Işık",
            tags: ["Öncelikli"]
        );

        customer.SearchKey.ShouldContain("cinar mimarlik");
        customer.SearchKey.ShouldContain("gulsen isik");
        customer.SearchKey.ShouldContain("oncelikli");
        customer.TitleKey.ShouldBe("çınar mimarlık");
    }

    [Fact]
    public void Tags_CaseVariants_DedupedFirstSpellingKept()
    {
        var customer = Create(
            title: "Boreas",
            tags: ["İnşaat", "inşaat", "İNŞAAT", " Lojistik ", "lojistik", "Ihlamur", "ıhlamur"]
        );

        customer.Tags.ShouldBe(["İnşaat", "Lojistik", "Ihlamur"]);
    }

    [Fact]
    public void Update_AllFields_ReplacedAndKeysRecomputed()
    {
        var customer = Create(title: "Eski Unvan", contactName: "Eski Kişi", tags: ["eski"]);
        var later = Now.AddHours(1);

        customer.Update(
            " Yeni  Unvan ",
            null,
            "yeni@ornek.example",
            "0212 555 44 33",
            ["yeni"],
            later
        );

        customer.Title.ShouldBe("Yeni Unvan");
        customer.ContactName.ShouldBeNull();
        customer.Email.ShouldBe("yeni@ornek.example");
        customer.Phone.ShouldBe("0212 555 44 33");
        customer.Tags.ShouldBe(["yeni"]);
        customer.TitleKey.ShouldBe("yeni unvan");
        customer.SearchKey.ShouldNotContain("eski");
        customer.UpdatedAt.ShouldBe(later);
        customer.CreatedAt.ShouldBe(Now);
    }

    [Fact]
    public void Customer_Limits_BoundaryValuesAccepted()
    {
        var customer = Create(
            title: new string('a', Customer.TitleMaxLength),
            contactName: new string('b', Customer.ContactNameMaxLength),
            email: Email(Customer.EmailMaxLength),
            phone: new string('1', Customer.PhoneMaxLength),
            tags: Enumerable.Range(0, Customer.MaxTags).Select(i => i + new string('t', 29))
        );

        customer.Title.Length.ShouldBe(200);
        customer.ContactName!.Length.ShouldBe(100);
        customer.Email!.Length.ShouldBe(254);
        customer.Tags.Length.ShouldBe(10);
        customer.Tags.ShouldAllBe(t => t.Length == 30);
        Create(title: "x", phone: "1234567").Phone.ShouldBe("1234567");
        Create(title: "x", phone: "+90 (532) 111-22-33").Phone.ShouldBe("+90 (532) 111-22-33");
        Create(title: "x", phone: new string('1', 30)).Phone!.Length.ShouldBe(30);
    }

    [Theory]
    [InlineData("title-blank")]
    [InlineData("title-whitespace")]
    [InlineData("title-201")]
    [InlineData("contact-101")]
    [InlineData("email-255")]
    [InlineData("email-malformed")]
    [InlineData("email-no-dot")]
    [InlineData("phone-6-digits")]
    [InlineData("phone-letters")]
    [InlineData("phone-31")]
    [InlineData("tags-11")]
    [InlineData("tag-31")]
    public void Customer_Limits_ViolationRejected(string violation)
    {
        Action create = violation switch
        {
            "title-blank" => () => Create(title: ""),
            "title-whitespace" => () => Create(title: "   \t "),
            "title-201" => () => Create(title: new string('a', 201)),
            "contact-101" => () => Create(title: "x", contactName: new string('b', 101)),
            "email-255" => () => Create(title: "x", email: Email(255)),
            "email-malformed" => () => Create(title: "x", email: "ad@@alan.example"),
            "email-no-dot" => () => Create(title: "x", email: "ad@alan"),
            "phone-6-digits" => () => Create(title: "x", phone: "+(12) 34-56"),
            "phone-letters" => () => Create(title: "x", phone: "0532 ABC 1234"),
            "phone-31" => () => Create(title: "x", phone: new string('1', 31)),
            "tags-11" => () =>
                Create(title: "x", tags: Enumerable.Range(0, 11).Select(i => $"etiket{i}")),
            "tag-31" => () => Create(title: "x", tags: [new string('t', 31)]),
            _ => throw new ArgumentOutOfRangeException(nameof(violation)),
        };

        Should.Throw<ArgumentException>(create);
    }

    [Fact]
    public void Customer_Limits_WhitespaceFixAppliedBeforeLength()
    {
        var padded = "  " + new string('a', 100) + "    " + new string('a', 99) + "  ";

        Create(title: padded).Title.Length.ShouldBe(200);
    }

    [Theory]
    [InlineData("ad@alan.uzanti", true)]
    [InlineData("ad.soyad+etiket@alt.alan.example", true)]
    [InlineData("ad@alan", false)]
    [InlineData("ad alan@x.example", false)]
    [InlineData("@alan.example", false)]
    [InlineData("ad@.example", false)]
    [InlineData("ad@alan.", false)]
    public void IsValidEmail_Format(string email, bool expected) =>
        CustomerText.IsValidEmail(email).ShouldBe(expected);

    private static string Email(int length)
    {
        const string domain = "@ornek.example";
        return new string('e', length - domain.Length) + domain;
    }

    private static Customer Create(
        string title,
        string? contactName = null,
        string? email = null,
        string? phone = null,
        IEnumerable<string?>? tags = null
    ) => Customer.Create(OrganizationId, title, contactName, email, phone, tags, Now);
}
