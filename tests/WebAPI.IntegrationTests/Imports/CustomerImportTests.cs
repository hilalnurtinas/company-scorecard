using System.Net;
using System.Text.Json;
using CompanyScorecard.Application.Common.Import;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.Infrastructure.Import;
using CompanyScorecard.TestSupport.Import;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

namespace CompanyScorecard.WebAPI.IntegrationTests.Imports;

/// <summary>
/// Spec 0021 — Excel'den müşteri aktarımı: AC-1 (şablon), AC-2 (önizleme yazmaz, aktarım normalleşmiş kartlar ve
/// tek olay), AC-3 (hep-ya-hiç, önizlemeden sonra alınan unvan), AC-4 (alan kuralları, benzersizlik, hücre adresi),
/// AC-5 (dosya reddi), AC-6 (formül), AC-7 (hücre türleri, boş satır, tanınmayan sütun). Her test kendi kurumunda.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class CustomerImportTests(ApiFactory factory)
{
    private async Task<(TestTenant Tenant, string Owner)> TenantAsync(string name)
    {
        var tenant = await factory.AddTenantAsync(
            $"Aktarım {name} {CustomerRequests.NewToken()}",
            UserRole.Owner
        );
        using var client = factory.CreateClient();
        return (tenant, await client.TokenForAsync(factory, tenant));
    }

    private static byte[] File(params IReadOnlyList<object?>[] rows) =>
        XlsxBuilder.Build([ImportRequests.Headers, .. rows]);

    [Fact]
    public async Task Template_HasFiveHeaders_RoundTrips()
    {
        using var client = factory.CreateClient();
        var (_, owner) = await TenantAsync("Şablon");

        using var response = await client.TemplateAsync(owner);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe(ImportRequests.XlsxType);
        response.Content.Headers.ContentDisposition!.FileNameStar.ShouldBe("musteri-sablonu.xlsx");
        var bytes = await response.Content.ReadAsByteArrayAsync();
        using var stream = new MemoryStream(bytes);
        var read = new OpenXmlSpreadsheetReader().Read(stream, SpreadsheetLimits.Default);
        read.Header!.Cells.Values.Select(c => c.Text).ShouldBe(ImportRequests.Headers);
        read.Rows.ShouldBeEmpty();

        // Şablonun başlıklarıyla doldurulan dosya tanınır.
        var preview = await client.PreviewOkAsync(
            owner,
            File(["Şablon Otel", null, null, null, null])
        );
        preview.GetProperty("valid").GetBoolean().ShouldBeTrue();
        preview.GetProperty("ignoredColumns").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Preview_ValidFile_WritesNothing()
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await TenantAsync("Önizleme");

        var preview = await client.PreviewOkAsync(
            owner,
            File(
                [
                    "  Altınoluk   Otel ",
                    "Nur Altın",
                    "nur@altinoluk.example",
                    "0266 555 11 11",
                    "turizm, ege, Turizm",
                ],
                ["Bereket Un San.", null, null, 3325551212L, "gıda"],
                ["Defne Eczanesi", null, "defne@eczane.example", null, null]
            )
        );

        preview.GetProperty("valid").GetBoolean().ShouldBeTrue();
        preview.GetProperty("customerCount").GetInt32().ShouldBe(3);
        preview.Errors().ShouldBeEmpty();
        var first = preview.GetProperty("sample")[0];
        first.GetProperty("title").GetString().ShouldBe("Altınoluk Otel");
        first.Tags().ShouldBe(["turizm", "ege"]);
        preview.GetProperty("sample")[1].GetProperty("phone").GetString().ShouldBe("3325551212");
        (await factory.CustomerCountAsync(tenant)).ShouldBe(0);
        (await factory.ImportEventsAsync(tenant)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Import_ValidFile_CreatesNormalizedCustomersAndOneEvent()
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await TenantAsync("Aktar");

        using var response = await client.ImportAsync(
            owner,
            File(
                [
                    "  Altınoluk   Otel ",
                    "Nur Altın",
                    "nur@altinoluk.example",
                    "0266 555 11 11",
                    "turizm, ege, Turizm",
                ],
                ["Bereket Un San.", null, null, 3325551212L, "gıda"],
                ["Defne Eczanesi", null, "defne@eczane.example", null, null]
            )
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var result = await response.ReadElementAsync();
        result.GetProperty("imported").GetBoolean().ShouldBeTrue();
        result.GetProperty("importedCount").GetInt32().ShouldBe(3);
        var page = await client.ListCustomersOkAsync(owner);
        page.Titles().ShouldBe(["Altınoluk Otel", "Bereket Un San.", "Defne Eczanesi"]);
        var altinoluk = page.GetProperty("items")[0];
        altinoluk.Tags().ShouldBe(["turizm", "ege"]);
        altinoluk.OptionalString("contactName").ShouldBe("Nur Altın");
        page.GetProperty("items")[1].OptionalString("phone").ShouldBe("3325551212");

        var events = await factory.ImportEventsAsync(tenant);
        var only = events.ShouldHaveSingleItem();
        only.Type.ShouldBe(EventLogType.CustomersImported);
        only.ItemCount.ShouldBe(3);
        only.UserId.ShouldBe(tenant.UserId);
    }

    [Fact]
    public async Task Import_OneInvalidRow_WritesNothing()
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await TenantAsync("Hep Ya Hiç");
        var rows = Enumerable
            .Range(1, 100)
            .Select(i =>
                (IReadOnlyList<object?>)
                    [
                        $"Müşteri {i:D3}",
                        null,
                        i == 57 ? "bozuk-adres" : $"m{i}@ornek.example",
                        null,
                        null,
                    ]
            )
            .ToArray();

        var preview = await client.PreviewOkAsync(owner, File(rows));
        preview.GetProperty("valid").GetBoolean().ShouldBeFalse();
        preview.GetProperty("customerCount").GetInt32().ShouldBe(0);
        preview.GetProperty("sample").GetArrayLength().ShouldBe(0);
        preview.Errors().ShouldBe(["C58: Geçerli bir e-posta girin (ad@alan.uzantı)."]);

        using var response = await client.ImportAsync(owner, File(rows));
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var result = await response.ReadElementAsync();
        result.GetProperty("imported").GetBoolean().ShouldBeFalse();
        result.Errors().ShouldBe(["C58: Geçerli bir e-posta girin (ad@alan.uzantı)."]);
        (await factory.CustomerCountAsync(tenant)).ShouldBe(0);
        (await factory.ImportEventsAsync(tenant)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Import_TitleTakenAfterPreview_WritesNothing()
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await TenantAsync("Arada Alınan");
        var file = File(["Karayel Lojistik"], ["Poyraz Elektrik"], ["Lodos Gıda"]);
        (await client.PreviewOkAsync(owner, file)).GetProperty("valid").GetBoolean().ShouldBeTrue();

        // Önizlemeden sonra başka bir kullanıcı aynı unvanı (Türkçe harf farkıyla) açar.
        _ = await client.CreateCustomerOkAsync(owner, new { title = "POYRAZ ELEKTRİK" });

        using var response = await client.ImportAsync(owner, file);

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await response.ReadElementAsync())
            .Errors()
            .ShouldBe(["A3: Bu unvanla bir müşteri zaten var."]);
        (await factory.CustomerCountAsync(tenant)).ShouldBe(1);
        (await factory.ImportEventsAsync(tenant)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Preview_FieldRulesAndUniqueness_ReportCellAddresses()
    {
        using var client = factory.CreateClient();
        var (_, owner) = await TenantAsync("Kurallar");
        _ = await client.CreateCustomerOkAsync(owner, new { title = "Mevcut Kart A.Ş." });

        // Başka kurumdaki aynı unvan engel değildir (Req 12).
        var (_, other) = await TenantAsync("Kurallar Başka");
        _ = await client.CreateCustomerOkAsync(other, new { title = "Başka Kurumun Kartı" });

        var preview = await client.PreviewOkAsync(
            owner,
            File(
                [null, "Sahipsiz Yetkili", null, null, null],
                [new string('U', 201), null, null, null, null],
                ["E-postası Bozuk", null, "ad@alan", null, null],
                ["Telefonu Bozuk", null, null, "12 34", null],
                [
                    "Etiketi Çok",
                    null,
                    null,
                    null,
                    string.Join(',', Enumerable.Range(1, 11).Select(i => $"e{i}")),
                ],
                ["İLGAZ Tarım", null, null, null, null],
                ["ilgaz tarım", null, null, null, null],
                ["mevcut kart a.ş.", null, null, null, null],
                ["Başka Kurumun Kartı", null, null, null, null]
            )
        );

        preview.GetProperty("valid").GetBoolean().ShouldBeFalse();
        preview
            .Errors()
            .ShouldBe([
                "A2: Unvan zorunludur.",
                "A3: Unvan en çok 200 karakter olabilir.",
                "C4: Geçerli bir e-posta girin (ad@alan.uzantı).",
                "D5: Telefon en az 7 rakam içermeli.",
                "E6: En çok 10 etiket girilebilir.",
                "A8: Bu unvan 7. satırda da var.",
                "A9: Bu unvanla bir müşteri zaten var.",
            ]);
        preview.GetProperty("moreErrorCount").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task Preview_RejectedFiles_WriteNothing()
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await TenantAsync("Ret");
        const string unreadable =
            "Dosya okunamadı. Yalnız .xlsx biçiminde, makrosuz Excel dosyası yükleyin.";
        var valid = File(["Geçerli"]);
        var tooManyRows = XlsxBuilder.Build([
            ImportRequests.Headers,
            .. Enumerable.Range(1, 10_001).Select(i => (IReadOnlyList<object?>)[$"M{i}"]),
        ]);
        var big = new byte[(5 * 1024 * 1024) + 1];
        Random.Shared.NextBytes(big);
        (byte[] File, string Message)[] cases =
        [
            (XlsxBuilder.WithMacro(valid), unreadable),
            ("Unvan;E-posta\nAltın;a@b.co\n"u8.ToArray(), unreadable),
            ([0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0, 0, 0, 0], unreadable),
            (valid[..(valid.Length / 2)], unreadable),
            (XlsxBuilder.WithBomb(valid, 60L * 1024 * 1024), unreadable),
            (big, "Dosya 5 MB'tan büyük."),
            (tooManyRows, "Dosyada 10.000'den fazla satır var."),
            (
                XlsxBuilder.Build([
                    ["Ad", "E-posta"],
                    ["Altın", "a@b.co"],
                ]),
                "Başlık satırında Unvan sütunu yok."
            ),
            (
                XlsxBuilder.Build([
                    ["Unvan", "unvan "],
                    ["Altın", "x"],
                ]),
                "Başlık satırında 'Unvan' iki kez geçiyor."
            ),
            (XlsxBuilder.Build([ImportRequests.Headers]), "Dosyada aktarılacak satır yok."),
            // Yalnız tanınmayan sütunu dolu satır müşteri sayılmaz (Req 5).
            (
                XlsxBuilder.Build([
                    ["Unvan", "Not"],
                    [null, "yalnız not"],
                ]),
                "Dosyada aktarılacak satır yok."
            ),
        ];

        foreach (var (file, message) in cases)
        {
            using var preview = await client.PreviewAsync(owner, file);
            var problem = await preview.ShouldBeProblemAsync(
                HttpStatusCode.BadRequest,
                "import.file_rejected"
            );
            problem.GetProperty("title").GetString().ShouldBe(message);
        }

        using var import = await client.ImportAsync(owner, XlsxBuilder.WithMacro(valid));
        (await import.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "import.file_rejected"))
            .GetProperty("title")
            .GetString()
            .ShouldBe(unreadable);
        (await factory.CustomerCountAsync(tenant)).ShouldBe(0);
        (await factory.ImportEventsAsync(tenant)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Import_FormulaCellRejected_PrefixedTextStoredAsText()
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await TenantAsync("Formül");

        var withFormula = File(
            ["Formüllü", new XlsxFormula("CONCAT(\"A\",\"B\")", "AB"), null, null, null],
            [new XlsxFormula("HYPERLINK(\"http://x\",\"tıkla\")", "tıkla"), null, null, null, null]
        );
        var preview = await client.PreviewOkAsync(owner, withFormula);
        preview
            .Errors()
            .ShouldBe([
                "B2: Formül içeren hücre kabul edilmez.",
                "A3: Formül içeren hücre kabul edilmez.",
            ]);
        using (var rejected = await client.ImportAsync(owner, withFormula))
        {
            rejected.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        }

        (await factory.CustomerCountAsync(tenant)).ShouldBe(0);

        // Önekli metin formül değildir: aynen saklanır (Req 6).
        using var response = await client.ImportAsync(
            owner,
            File([
                "=HYPERLINK(\"http://x\",\"tıkla\")",
                "@Ali Veli",
                null,
                "+90 532 123 45 67",
                "-indirim, +öncelik",
            ])
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var card = (await client.ListCustomersOkAsync(owner)).GetProperty("items")[0];
        card.GetProperty("title").GetString().ShouldBe("=HYPERLINK(\"http://x\",\"tıkla\")");
        card.OptionalString("contactName").ShouldBe("@Ali Veli");
        card.OptionalString("phone").ShouldBe("+90 532 123 45 67");
        card.Tags().ShouldBe(["-indirim", "+öncelik"]);
    }

    [Fact]
    public async Task Preview_CellTypesBlankRowsAndUnknownColumns()
    {
        using var client = factory.CreateClient();
        var (_, owner) = await TenantAsync("Hücreler");

        // Başlık sırası ve yazımı serbest; tanınmayan sütunlar okunmaz; boş satırlar atlanır.
        var preview = await client.PreviewOkAsync(
            owner,
            XlsxBuilder.Build([
                ["Not", " TELEFON ", "unvan", "Bölge", "e-posta"],
                ["iç not", 5321234567L, "Sayılı Telefon", "Ege", null],
                [null, null, null, null, null],
                ["yalnız not", null, null, "Marmara", null],
                [null, null, new XlsxInline("Satır İçi Dize"), null, "a@b.co"],
                [null, true, "Mantıksal", null, null],
            ])
        );

        preview.Errors().ShouldBe(["B6: Telefon yalnız rakam, boşluk, +, (, ) ve - içerebilir."]);
        preview
            .GetProperty("ignoredColumns")
            .EnumerateArray()
            .Select(c => c.GetString())
            .ShouldBe(["Not", "Bölge"]);

        var fixedPreview = await client.PreviewOkAsync(
            owner,
            XlsxBuilder.Build([
                ["Not", " TELEFON ", "unvan", "Bölge", "e-posta"],
                ["iç not", 5321234567L, "Sayılı Telefon", "Ege", null],
                [null, null, null, null, null],
                ["yalnız not", null, null, "Marmara", null],
                [null, null, new XlsxInline("Satır İçi Dize"), null, "a@b.co"],
            ])
        );
        fixedPreview.GetProperty("valid").GetBoolean().ShouldBeTrue();
        fixedPreview.GetProperty("customerCount").GetInt32().ShouldBe(2);
        var sample = fixedPreview.GetProperty("sample");
        sample[0].GetProperty("phone").GetString().ShouldBe("5321234567");
        sample[1].GetProperty("title").GetString().ShouldBe("Satır İçi Dize");
        sample[1].GetProperty("email").GetString().ShouldBe("a@b.co");
    }

    // Review 1 L-6: okunmayan sütun listesi ilk 20 ad ve kalan sayısıyla sınırlı.
    [Fact]
    public async Task Preview_ManyUnknownColumns_ListCapped()
    {
        using var client = factory.CreateClient();
        var (_, owner) = await TenantAsync("Çok Sütun");
        IReadOnlyList<object?> header =
        [
            "Unvan",
            .. Enumerable.Range(1, 25).Select(i => (object?)$"Ek {i}"),
        ];

        var preview = await client.PreviewOkAsync(
            owner,
            XlsxBuilder.Build([header, ["Tek Satır"]])
        );

        var ignored = preview
            .GetProperty("ignoredColumns")
            .EnumerateArray()
            .Select(c => c.GetString())
            .ToList();
        ignored.Count.ShouldBe(21);
        ignored[0].ShouldBe("Ek 1");
        ignored[^1].ShouldBe("ve 5 sütun daha");
    }
}
