namespace CompanyScorecard.Application.Common.Notifications;

/// <summary>
/// E-posta gönderimi (ADR-0013): Infrastructure'da MailKit ile SMTP; testte sahte gönderici. Her ileti tek alıcılıdır
/// (spec 0038 Req 2). Uygulama alıcıyı, konuyu ve gövdeyi loglamaz; hata durumunda istisna fırlatır.
/// </summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}

/// <summary>Tek alıcılı ileti: HTML ve düz metin aynı bilgileri taşır (spec 0038 Req 9).</summary>
public sealed record EmailMessage(string To, string Subject, string HtmlBody, string TextBody)
{
    /// <summary>Kayıt yazdırılırsa (log, hata iletisi) alıcı ve içerik görünmez (KVKK).</summary>
    public override string ToString() => nameof(EmailMessage);
}
