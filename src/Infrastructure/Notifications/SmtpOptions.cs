using System.ComponentModel.DataAnnotations;

namespace CompanyScorecard.Infrastructure.Notifications;

/// <summary>
/// SMTP sunucusu (ADR-0013): ortamdan (<c>Smtp__*</c>); parola repoda yok. Geliştirmede Mailpit (localhost:1025).
/// </summary>
public sealed class SmtpOptions
{
    public const string SectionName = "Smtp";

    public string Host { get; set; } = "localhost";

    [Range(1, 65535)]
    public int Port { get; set; } = 1025;

    public string? UserName { get; set; }

    public string? Password { get; set; }
}
