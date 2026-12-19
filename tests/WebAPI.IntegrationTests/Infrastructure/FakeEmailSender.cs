using System.Collections.Concurrent;
using CompanyScorecard.Application.Common.Notifications;

namespace CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

/// <summary>
/// Sahte e-posta göndericisi (ADR-0013, spec 0038): SMTP'ye bağlanmaz; gönderilen iletileri bellekte tutar. Bir adres
/// için hata verdirilebilir (posta sunucusu hatası: yeniden deneme ve "bir alıcının hatası diğerlerini durdurmaz"
/// testleri). İstisna iletisi adresi taşır — uygulama bunu loglamamalıdır (KVKK testi).
/// </summary>
public sealed class FakeEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<EmailMessage> _sent = new();
    private readonly ConcurrentDictionary<string, int> _failures = new(StringComparer.Ordinal);

    public IReadOnlyList<EmailMessage> Sent => [.. _sent];

    /// <summary>Bu adrese giden iletiler, gönderilme sırasıyla.</summary>
    public IReadOnlyList<EmailMessage> To(string email) =>
        [.. _sent.Where(m => string.Equals(m.To, email, StringComparison.Ordinal))];

    /// <summary>Bu adrese gönderim <paramref name="times"/> kez hata verir (sonra başarılı olur).</summary>
    public void FailFor(string email, int times = int.MaxValue) => _failures[email] = times;

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (_failures.TryGetValue(message.To, out var remaining) && remaining > 0)
        {
            _failures[message.To] = remaining - 1;
            throw new InvalidOperationException(
                $"Posta sunucusu reddetti: <{message.To}> · {message.Subject}"
            );
        }

        _sent.Enqueue(message);
        return Task.CompletedTask;
    }
}
