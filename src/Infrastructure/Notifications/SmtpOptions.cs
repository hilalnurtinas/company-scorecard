using System.ComponentModel.DataAnnotations;
using MailKit.Security;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace CompanyScorecard.Infrastructure.Notifications;

/// <summary>
/// SMTP sunucusu (ADR-0013): ortamdan (<c>Smtp__*</c>); parola repoda yok. Geliştirmede Mailpit (localhost:1025,
/// <c>Smtp__Security=None</c>).
/// </summary>
public sealed class SmtpOptions
{
    public const string SectionName = "Smtp";

    public string Host { get; set; } = "localhost";

    [Range(1, 65535)]
    public int Port { get; set; } = 1025;

    public string? UserName { get; set; }

    public string? Password { get; set; }

    /// <summary>
    /// Bağlantı güvenliği (review 0038 M-1): varsayılan zorunlu STARTTLS. <see cref="SmtpSecurity.None"/> yalnız
    /// Development'ta kabul edilir ve kimlik doğrulamayla birlikte kullanılamaz.
    /// </summary>
    public SmtpSecurity Security { get; set; } = SmtpSecurity.StartTls;

    /// <summary>
    /// MailKit karşılığı. <c>StartTlsWhenAvailable</c> hiçbir zaman kullanılmaz: sunucu STARTTLS'i ilan etmezse
    /// (STRIPTLS) açık metne düşerdi.
    /// </summary>
    public static SecureSocketOptions ToSocketOptions(SmtpSecurity security) =>
        security switch
        {
            SmtpSecurity.StartTls => SecureSocketOptions.StartTls,
            SmtpSecurity.SslOnConnect => SecureSocketOptions.SslOnConnect,
            SmtpSecurity.None => SecureSocketOptions.None,
            _ => throw new ArgumentOutOfRangeException(nameof(security), security, null),
        };
}

/// <summary>SMTP bağlantı güvenliği (<c>Smtp__Security</c>).</summary>
public enum SmtpSecurity
{
    /// <summary>Düz bağlanır, STARTTLS zorunludur; sunucu desteklemezse gönderim düşer (587).</summary>
    StartTls = 0,

    /// <summary>Bağlanırken TLS (465).</summary>
    SslOnConnect = 1,

    /// <summary>Şifresiz; yalnız Development (Mailpit).</summary>
    None = 2,
}

/// <summary>
/// Başlangıç doğrulaması (review 0038 M-1): şifresiz SMTP yalnız Development'ta; şifresiz bağlantıda kimlik doğrulama
/// hiçbir ortamda yok. İleti değer içermez (ana makine, kullanıcı adı yazılmaz).
/// </summary>
public sealed class SmtpOptionsValidator(IHostEnvironment environment)
    : IValidateOptions<SmtpOptions>
{
    public ValidateOptionsResult Validate(string? name, SmtpOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!Enum.IsDefined(options.Security))
        {
            return ValidateOptionsResult.Fail(
                "Smtp:Security geçersiz (StartTls, SslOnConnect, None)."
            );
        }

        if (options.Security != SmtpSecurity.None)
        {
            return ValidateOptionsResult.Success;
        }

        if (!environment.IsDevelopment())
        {
            return ValidateOptionsResult.Fail(
                "Smtp:Security=None yalnız Development ortamında kullanılabilir; StartTls ya da SslOnConnect seçin."
            );
        }

        return string.IsNullOrEmpty(options.UserName)
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(
                "Smtp:Security=None ile kimlik doğrulama yapılmaz; Smtp:UserName boş olmalı."
            );
    }
}
