using CompanyScorecard.Application.Features.Quotes.Commands.WinQuote;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Customers;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Quotes;
using FluentValidation;

namespace CompanyScorecard.Application.Features.Jobs;

/// <summary>
/// Teklifsiz iş açılışı ve önizlemesinin ortak alanları (spec 0036 Req 3, 5): kazanma sihirbazının dağıtım alanları
/// (<see cref="IWinFields"/>; <see cref="IWinFields.Date"/> burada sözleşme tarihidir) ve girilen tutar.
/// </summary>
public interface IDirectJobFields : IWinFields
{
    /// <summary>tr-TR biçiminde tutar metni (<c>45.000,00</c>); aylık tekrarlıda aylık bedel.</summary>
    string Amount { get; }
}

/// <summary>Açılışın adım 1 alanları: müşteri ve konu (önizlemede yok).</summary>
public interface ICreateDirectJobFields : IDirectJobFields
{
    Guid CustomerId { get; }

    string Subject { get; }
}

/// <summary>
/// Adım 1 ve dağıtım biçim kuralları (spec 0036 Req 3, 7): sözleşme tarihi (<see cref="ContractDate"/>, kurumun bugünü),
/// tutar (teklif tutarının ayrıştırması ve mesajları — <c>QuoteFields</c> ile aynı metinler) ve kazanma sihirbazının
/// şablon/dönem biçimi. Dağıtım kuralları sözleşme ayına bağlıdır: <c>JobBusinessRules</c> (çapa
/// <see cref="Rules.AllocationAnchor.ContractMonth"/>). Mesajlar girilen değeri içermez.
/// </summary>
internal sealed class DirectJobFieldsValidator : AbstractValidator<IDirectJobFields>
{
    public const string DateInFutureMessage = "Sözleşme tarihi bugünden ileri olamaz.";

    public const string DateTooOldMessage = "Sözleşme tarihi en fazla 24 ay geriye gidebilir.";

    public DirectJobFieldsValidator(TimeProvider timeProvider)
    {
        Include(new WinFieldsValidator());

        RuleFor(x => x.Date)
            .Custom(
                (date, context) =>
                {
                    var error = ContractDate.Validate(date, OrganizationClock.Today(timeProvider));
                    if (error is not null)
                    {
                        context.AddFailure(
                            nameof(IWinFields.Date),
                            error == ContractDateError.Future
                                ? DateInFutureMessage
                                : DateTooOldMessage
                        );
                    }
                }
            );

        RuleFor(x => x.Amount)
            .Custom(
                (amount, context) =>
                {
                    if (!QuoteAmount.TryParse(amount, out _, out var error))
                    {
                        context.AddFailure(nameof(IDirectJobFields.Amount), AmountMessage(error));
                    }
                }
            );
    }

    /// <summary>Teklif tutarının mesajları (<c>QuoteFieldsValidator</c>; spec 0036 Req 3: aynı kurallar ve mesajlar).</summary>
    private static string AmountMessage(QuoteAmountError? error) =>
        error switch
        {
            QuoteAmountError.Empty => "Tutar zorunludur.",
            QuoteAmountError.TooManyDecimals => "Tutar en çok 2 ondalık basamak içerebilir.",
            QuoteAmountError.NotPositive => "Tutar 0'dan büyük olmalı.",
            QuoteAmountError.TooLarge => "Tutar en çok 999.999.999.999,99 olabilir.",
            _ => "Tutarı 1.250.000,50 biçiminde girin.",
        };
}

/// <summary>
/// Açılışın ek alanları (spec 0036 Req 3): müşteri seçili; konu teklif konusuyla aynı kural ve mesajlarla (kırpılır,
/// ardışık boşluk teke iner, 1–200).
/// </summary>
internal sealed class CreateDirectJobFieldsValidator : AbstractValidator<ICreateDirectJobFields>
{
    public CreateDirectJobFieldsValidator(TimeProvider timeProvider)
    {
        Include(new DirectJobFieldsValidator(timeProvider));

        RuleFor(x => x.CustomerId).NotEqual(Guid.Empty).WithMessage("Müşteri seçin.");

        RuleFor(x => x.Subject)
            .Cascade(CascadeMode.Stop)
            .Must(s => CustomerText.Normalize(s).Length > 0)
            .WithMessage("Konu zorunludur.")
            .Must(s => CustomerText.Normalize(s).Length <= Job.SubjectMaxLength)
            .WithMessage($"Konu en çok {Job.SubjectMaxLength} karakter olabilir.");
    }
}

/// <summary>Doğrulanmış tutar (doğrulayıcı biçimi denetlemiştir).</summary>
internal static class DirectJobAmount
{
    public static decimal Parse(IDirectJobFields fields) =>
        QuoteAmount.TryParse(fields.Amount, out var amount, out _)
            ? amount.Value
            : throw new InvalidOperationException("Teklifsiz iş alanları doğrulanmamış.");
}
