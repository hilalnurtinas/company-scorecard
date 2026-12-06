using System.Globalization;
using CompanyScorecard.Tests;

namespace CompanyScorecard.Domain.UnitTests.Common;

public sealed class TestEnvironmentTests
{
    [Fact]
    public void TestEnvironment_CultureAndTimeZone_Fixed()
    {
        CultureInfo.CurrentCulture.Name.ShouldBe(TestEnvironment.CultureName);
        CultureInfo.CurrentUICulture.Name.ShouldBe(TestEnvironment.CultureName);
        TimeZoneInfo.Local.Id.ShouldBe(TestEnvironment.TimeZoneId);
    }
}
