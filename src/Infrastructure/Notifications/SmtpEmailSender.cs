using CompanyScorecard.Application.Common.Notifications;
using MailKit.Net.Smtp;
using Microsoft.Extensions.Options;
using MimeKit;

namespace CompanyScorecard.Infrastructure.Notifications;

/// <summary>
/// MailKit ile SMTP gönderimi (ADR-0013). Her ileti tek alıcılıdır; HTML ve düz metin birlikte (multipart/alternative).
/// Hiçbir şey loglamaz: alıcı, konu ve içerik log ya da hata iletisine yazılmaz (KVKK); hata istisna olarak döner ve
/// çağıran yalnız kurum ve kullanıcı kimliğiyle loglar.
/// </summary>
internal sealed class SmtpEmailSender(
    IOptions<SmtpOptions> smtpOptions,
    IOptions<WeeklySummaryOptions> summaryOptions
) : IEmailSender
{
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var smtp = smtpOptions.Value;
        using var mime = new MimeMessage();
        mime.From.Add(MailboxAddress.Parse(summaryOptions.Value.From));
        mime.To.Add(MailboxAddress.Parse(message.To));
        mime.Subject = message.Subject;
        mime.Body = new BodyBuilder
        {
            HtmlBody = message.HtmlBody,
            TextBody = message.TextBody,
        }.ToMessageBody();

        using var client = new SmtpClient();
        await client.ConnectAsync(
            smtp.Host,
            smtp.Port,
            SmtpOptions.ToSocketOptions(smtp.Security),
            cancellationToken
        );
        if (!string.IsNullOrEmpty(smtp.UserName))
        {
            // Review 0038 M-1: kimlik hiçbir zaman şifresiz bağlantıdan gönderilmez.
            if (!client.IsSecure)
            {
                throw new InvalidOperationException(
                    "SMTP bağlantısı şifreli değil; kimlik doğrulama yapılmadı."
                );
            }

            await client.AuthenticateAsync(
                smtp.UserName,
                smtp.Password ?? string.Empty,
                cancellationToken
            );
        }

        await client.SendAsync(mime, cancellationToken);
        await client.DisconnectAsync(quit: true, cancellationToken);
    }
}
