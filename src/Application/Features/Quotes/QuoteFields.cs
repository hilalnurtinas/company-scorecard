using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Quotes;
using FluentValidation;

namespace CompanyScorecard.Application.Features.Quotes;

/// <summary>Oluşturma ve düzenlemenin ortak alanları (spec 0006, Req 1).</summary>
public interface IQuoteFields
{
    Guid CustomerId { get; }

    string Subject { get; }

    /// <summary>tr-TR biçiminde tutar metni (<c>1.250.000,50</c>).</summary>
    string Amount { get; }

    /// <summary>Teklif tarihi; oluşturmada yoksa kurumun bugünü.</summary>
    DateOnly? QuoteDate { get; }

    DateOnly? ValidUntil { get; }

    string? Note { get; }
}

/// <summary>
/// Alan kuralları (AC-3). Mesajlar Türkçedir ve girilen değeri asla içermez (<c>{PropertyValue}</c>
/// yok — KVKK, Req 11). "Bugün" kurumun takvimine göredir (<see cref="OrganizationClock"/>).
/// </summary>
internal sealed class QuoteFieldsValidator : AbstractValidator<IQuoteFields>
{
    public QuoteFieldsValidator(TimeProvider timeProvider)
    {
        RuleFor(x => x.CustomerId).NotEqual(Guid.Empty).WithMessage("Müşteri seçin.");

        RuleFor(x => x.Subject)
            .Cascade(CascadeMode.Stop)
            .Must(s => QuoteRevision.NormalizeSubject(s).Length > 0)
            .WithMessage("Konu zorunludur.")
            .Must(s => QuoteRevision.NormalizeSubject(s).Length <= QuoteRevision.SubjectMaxLength)
            .WithMessage($"Konu en çok {QuoteRevision.SubjectMaxLength} karakter olabilir.");

        RuleFor(x => x.Amount)
            .Custom(
                (amount, context) =>
                {
                    if (!QuoteAmount.TryParse(amount, out _, out var error))
                    {
                        context.AddFailure(nameof(IQuoteFields.Amount), AmountMessage(error));
                    }
                }
            );

        RuleFor(x => x.QuoteDate)
            .Must(date => date is null || date <= OrganizationClock.Today(timeProvider))
            .WithMessage("Teklif tarihi bugünden ileri olamaz.");

        RuleFor(x => x.ValidUntil)
            .Must(
                (fields, validUntil) =>
                    validUntil is null
                    || validUntil >= (fields.QuoteDate ?? OrganizationClock.Today(timeProvider))
            )
            .WithMessage("Geçerlilik tarihi teklif tarihinden önce olamaz.");

        RuleFor(x => x.Note)
            .Must(n => (QuoteRevision.NormalizeNote(n)?.Length ?? 0) <= QuoteRevision.NoteMaxLength)
            .WithMessage("Not en çok 2.000 karakter olabilir.");
    }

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
