using CompanyScorecard.Infrastructure.Notifications;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace CompanyScorecard.Infrastructure.UnitTests.Notifications;

/// <summary>
/// Review 0038 M-1: SMTP TLS'e zorlanır. Varsayılan zorunlu STARTTLS; <c>StartTlsWhenAvailable</c> hiçbir seçenekte
/// yok; şifresiz bağlantı yalnız Development'ta ve kimliksiz kabul edilir.
/// </summary>
public sealed class SmtpOptionsTests
{
    [Fact]
    public void Security_Default_StartTls()
    {
        new SmtpOptions().Security.ShouldBe(SmtpSecurity.StartTls);
        Bind([]).Security.ShouldBe(SmtpSecurity.StartTls);
    }

    [Theory]
    [InlineData("StartTls", SmtpSecurity.StartTls)]
    [InlineData("SslOnConnect", SmtpSecurity.SslOnConnect)]
    [InlineData("None", SmtpSecurity.None)]
    public void Security_FromConfiguration_Binds(string value, SmtpSecurity expected) =>
        Bind(new() { ["Smtp:Security"] = value }).Security.ShouldBe(expected);

    [Theory]
    [InlineData(SmtpSecurity.StartTls, SecureSocketOptions.StartTls)]
    [InlineData(SmtpSecurity.SslOnConnect, SecureSocketOptions.SslOnConnect)]
    [InlineData(SmtpSecurity.None, SecureSocketOptions.None)]
    public void ToSocketOptions_EachValue_MapsStrict(
        SmtpSecurity security,
        SecureSocketOptions expected
    ) => SmtpOptions.ToSocketOptions(security).ShouldBe(expected);

    [Fact]
    public void ToSocketOptions_NeverStartTlsWhenAvailable()
    {
        foreach (var security in Enum.GetValues<SmtpSecurity>())
        {
            SmtpOptions
                .ToSocketOptions(security)
                .ShouldNotBe(SecureSocketOptions.StartTlsWhenAvailable);
            SmtpOptions.ToSocketOptions(security).ShouldNotBe(SecureSocketOptions.Auto);
        }
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("Testing")]
    public void Validate_NoneOutsideDevelopment_Fails(string environment)
    {
        var result = Validator(environment)
            .Validate(null, new SmtpOptions { Security = SmtpSecurity.None });

        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldContain("Development");
    }

    [Fact]
    public void Validate_NoneInDevelopment_Succeeds() =>
        Validator(Environments.Development)
            .Validate(null, new SmtpOptions { Security = SmtpSecurity.None })
            .Succeeded.ShouldBeTrue();

    [Fact]
    public void Validate_NoneWithCredentials_FailsEvenInDevelopment()
    {
        var result = Validator(Environments.Development)
            .Validate(
                null,
                new SmtpOptions
                {
                    Security = SmtpSecurity.None,
                    UserName = "kullanici",
                    Password = "gizli-deger",
                }
            );

        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldNotContain("kullanici");
        result.FailureMessage.ShouldNotContain("gizli-deger");
    }

    [Theory]
    [InlineData(SmtpSecurity.StartTls)]
    [InlineData(SmtpSecurity.SslOnConnect)]
    public void Validate_EncryptedInProduction_Succeeds(SmtpSecurity security) =>
        Validator(Environments.Production)
            .Validate(null, new SmtpOptions { Security = security, UserName = "kullanici" })
            .Succeeded.ShouldBeTrue();

    [Fact]
    public void Validate_UndefinedValue_Fails() =>
        Validator(Environments.Development)
            .Validate(null, new SmtpOptions { Security = (SmtpSecurity)99 })
            .Failed.ShouldBeTrue();

    private static SmtpOptions Bind(Dictionary<string, string?> values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build()
            .GetSection(SmtpOptions.SectionName)
            .Get<SmtpOptions>()
        ?? new SmtpOptions();

    private static SmtpOptionsValidator Validator(string environment) =>
        new(new TestHostEnvironment { EnvironmentName = environment });

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;

        public string ApplicationName { get; set; } = "test";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
