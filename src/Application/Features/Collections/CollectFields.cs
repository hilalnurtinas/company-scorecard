using CompanyScorecard.Application.Features.Collections.Rules;
using CompanyScorecard.Domain.Jobs;
using FluentValidation;

namespace CompanyScorecard.Application.Features.Collections;

/// <summary>Tahsilat ve önizlemenin ortak alanları (spec 0012 Req 6).</summary>
public interface ICollectFields
{
    /// <summary>Tahsil edilen tutar, değişmez kültür (<c>250000.00</c>).</summary>
    string Amount { get; }

    /// <summary>Tahsilat tarihi (kurum takvimi).</summary>
    DateOnly Date { get; }
}

/// <summary>
/// Biçim kuralı: tutar girilmiş ve sayı. Tutar sınırları ve tarih aralığı satıra, işin kazanma tarihine ve
/// bugüne bağlıdır: <see cref="CollectionBusinessRules.EnsureCollection"/>. Mesajlar girilen değeri içermez.
/// </summary>
internal sealed class CollectFieldsValidator : AbstractValidator<ICollectFields>
{
    public const string AmountRequiredMessage = "Tahsil edilen tutarı girin.";

    public const string AmountFormatMessage = "Tutarı geçerli bir sayı olarak girin.";

    public CollectFieldsValidator()
    {
        RuleFor(x => x.Amount)
            .Cascade(CascadeMode.Stop)
            .Must(amount => !string.IsNullOrWhiteSpace(amount))
            .WithMessage(AmountRequiredMessage)
            .Must(amount => CollectionCodes.TryParseAmount(amount, out _))
            .WithMessage(AmountFormatMessage);
    }

    /// <summary>Not kırpıldıktan sonra en çok 500 karakter.</summary>
    public static bool IsNoteValid(string? note) =>
        RevenueLine.NormalizeNote(note) is not { Length: > RevenueLine.NoteMaxLength };
}
