# ADR 0013 — E-posta gönderimi: MailKit ile SMTP

- Status: Accepted (hilalnurtinas, plan 0038 onayıyla, 2026-12-19)
- Date: 2026-12-19

## Context
Spec 0038 ilk e-posta gönderimini getirir (haftalık karne özeti); davet e-postası gibi sonraki gönderimler aynı
altyapıyı kullanacak. Kısıtlar: Application mail kütüphanesine bağımlı olamaz (yasak 2); sırlar repoda yoktur
(`docs/security.md`); geliştirmede ve testte gerçek kişilere posta gitmemeli; e-posta adresi kişisel veridir ve
loglanmaz (KVKK).

## Decision
Application'da `IEmailSender` arayüzü (alıcı, konu, HTML ve düz metin gövde); Infrastructure'da **MailKit** ile
`SmtpEmailSender`. SMTP sunucusu, port, kimlik ve gönderen ortam değişkenlerinden (`Smtp__*`,
`WeeklySummary__From`) gelir. Geliştirmede `docker-compose` içindeki **Mailpit** (SMTP 1025, arayüz 8025) postaları
yakalar; entegrasyon testleri `FakeEmailSender` kullanır, SMTP'ye bağlanmaz. Gönderim hatası loglanırken alıcı
adresi yazılmaz.

## Consequences
- Yeni bir NuGet bağımlılığı (MailKit, MimeKit) `dependency-audit` kapsamına girer; mimari test MailKit'i
  Infrastructure'a sınırlar.
- Geliştirici, gönderilen e-postayı Mailpit arayüzünde görür; VERIFY ekran görüntüsünü buradan alır.
- Üretimde bir SMTP sağlayıcısı (ör. kurumsal SMTP ya da transactional servis) yapılandırılmalıdır; sağlayıcı
  seçimi bu ADR'nin dışında, yapılandırmadır.

## Alternatives considered
- **`System.Net.Mail.SmtpClient`:** paket gerektirmez, ama Microsoft yeni geliştirmede önermiyor (modern protokol ve
  kimlik doğrulama desteği sınırlı). Reddedildi.
- **Sağlayıcıya özgü HTTP API (SendGrid, SES SDK):** sağlayıcıya kilitler, sır ve SDK ekler; SMTP her sağlayıcıda
  vardır. Reddedildi.

## Revisit triggers
- Teslim edilebilirlik ölçümü (geri dönen posta, spam) ya da gönderim hacminin SMTP'yi zorlaması.
- Sağlayıcıya özgü bir özelliğe (şablon, olay webhook'u) gerçek ihtiyaç.
