using System.Net;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

namespace CompanyScorecard.WebAPI.IntegrationTests.Customers;

/// <summary>
/// Spec 0005 — AC-9 (KVKK): oluşturma, düzenleme ve reddedilen isteklerde yetkili kişi, e-posta ve
/// telefon ne uygulama loglarında (her kategori, <c>Trace</c> düzeyi) ne de hata yanıtlarında geçer.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class CustomerPersonalDataLogTests(ApiFactory factory)
{
    [Fact]
    public async Task CustomerRequests_PersonalData_NotLogged()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var digits = string.Concat(token.Take(7).Select(c => (char)('0' + (c % 10))));
        var personal = new List<string>();

        (string Contact, string Email, string Phone) Distinct(int n)
        {
            var values = (
                $"Zebercet Kılınçarslan{n} {token}",
                $"zebercet{n}.{token}@kvkk-izi.example",
                $"+90 (599) {n}{digits}"
            );
            personal.AddRange([values.Item1, values.Item2, values.Item3]);
            return values;
        }

        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var sales = await client.TokenForAsync(factory, factory.TenantASales);
        var title = $"KVKK Kart {token}";
        var errorBodies = new List<string>();

        // 1. Geçerli oluşturma.
        var v1 = Distinct(1);
        var created = await client.CreateCustomerOkAsync(
            owner,
            new
            {
                title,
                contactName = v1.Contact,
                email = v1.Email,
                phone = v1.Phone,
            }
        );
        var openedBySales = await client.GetCustomerOkAsync(sales, created.Id());

        // 2. Geçerli düzenleme.
        var v2 = Distinct(2);
        using (
            var updated = await client.UpdateCustomerAsync(
                owner,
                created.Id(),
                new
                {
                    title,
                    contactName = v2.Contact,
                    email = v2.Email,
                    phone = v2.Phone,
                    version = created.Version(),
                }
            )
        )
        {
            updated.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        // 3. Geçersiz oluşturma: biçimsiz e-posta, harfli telefon, aşırı uzun yetkili.
        var v3 = Distinct(3);
        var badEmail = $"zebercet3@@{token}.kvkk-izi.example";
        var badPhone = $"0599 ZEB {digits}";
        var longContact = $"Zebercet Uzun {token} " + new string('z', 100);
        personal.AddRange([badEmail, badPhone, longContact]);
        foreach (
            var invalid in new object[]
            {
                new
                {
                    title = $"KVKK Hatalı {token}",
                    contactName = v3.Contact,
                    email = badEmail,
                    phone = v3.Phone,
                },
                new
                {
                    title = $"KVKK Hatalı {token}",
                    contactName = v3.Contact,
                    email = v3.Email,
                    phone = badPhone,
                },
                new { title = $"KVKK Hatalı {token}", contactName = longContact },
            }
        )
        {
            using var rejected = await client.CreateCustomerAsync(owner, invalid);
            rejected.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            errorBodies.Add(await rejected.Content.ReadAsStringAsync());
        }

        // 4. Aynı unvan.
        var v4 = Distinct(4);
        using (
            var duplicate = await client.CreateCustomerAsync(
                sales,
                new
                {
                    title = $"kvkk kart {token}",
                    contactName = v4.Contact,
                    email = v4.Email,
                    phone = v4.Phone,
                }
            )
        )
        {
            duplicate.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            errorBodies.Add(await duplicate.Content.ReadAsStringAsync());
        }

        // 5. Eski sürümle düzenleme (çakışma).
        var v5 = Distinct(5);
        using (
            var stale = await client.UpdateCustomerAsync(
                sales,
                created.Id(),
                new
                {
                    title,
                    contactName = v5.Contact,
                    email = v5.Email,
                    phone = v5.Phone,
                    version = openedBySales.Version(),
                }
            )
        )
        {
            stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            errorBodies.Add(await stale.Content.ReadAsStringAsync());
        }

        var logs = factory.CapturedLogs;
        logs.ShouldContain(
            line => line.Contains("/api/customers", StringComparison.Ordinal),
            "log yakalayıcı müşteri isteklerini görmeli"
        );
        personal.Count.ShouldBe(18);
        foreach (var value in personal.Distinct(StringComparer.Ordinal))
        {
            logs.ShouldNotContain(
                line => line.Contains(value, StringComparison.OrdinalIgnoreCase),
                "kişisel veri loga yazılmamalı"
            );
            errorBodies.ShouldNotContain(
                body => body.Contains(value, StringComparison.OrdinalIgnoreCase),
                "kişisel veri hata yanıtına yazılmamalı"
            );
        }

        // Ayırt edici parçalar da (ör. yalnız yerel kısım, yalnız rakamlar) hiçbir satırda yok.
        foreach (var fragment in new[] { "Kılınçarslan", "kvkk-izi.example", $"(599) " })
        {
            logs.ShouldNotContain(line => line.Contains(fragment, StringComparison.Ordinal));
        }
    }
}
