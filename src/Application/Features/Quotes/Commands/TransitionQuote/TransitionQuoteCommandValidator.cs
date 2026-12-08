using CompanyScorecard.Domain.Quotes;
using FluentValidation;

namespace CompanyScorecard.Application.Features.Quotes.Commands.TransitionQuote;

/// <summary>
/// Alan kuralları (spec 0007 Req 2, 3): kayıp nedeni <c>lost</c>'ta zorunlu; açıklama en çok 500 karakter,
/// neden "diğer" ise zorunlu. Tarih kuralı teklife bağlıdır: <c>QuoteBusinessRules</c>. Mesajlar girilen
/// değeri asla içermez (<c>{PropertyValue}</c> yok — KVKK, Req 14).
/// </summary>
public sealed class TransitionQuoteCommandValidator : AbstractValidator<TransitionQuoteCommand>
{
    public TransitionQuoteCommandValidator()
    {
        RuleFor(x => x.LossReason)
            .Must(reason => QuoteCodes.TryParseLossReason(reason, out _))
            .When(x => IsLost(x))
            .WithMessage("Kayıp nedenini seçin.");

        RuleFor(x => x.Note)
            .Must(note =>
                (QuoteTransition.NormalizeNote(note)?.Length ?? 0) <= QuoteTransition.NoteMaxLength
            )
            .WithMessage($"Açıklama en çok {QuoteTransition.NoteMaxLength} karakter olabilir.");

        // Ayrı kural: When yalnız bu zorunluluğa uygulanır (uzunluk kuralı her hedefte geçerli).
        RuleFor(x => x.Note)
            .Must(note => QuoteTransition.NormalizeNote(note) is not null)
            .When(x =>
                IsLost(x)
                && string.Equals(x.LossReason, QuoteCodes.LossReasonOther, StringComparison.Ordinal)
            )
            .WithMessage("Açıklama zorunludur.");
    }

    private static bool IsLost(TransitionQuoteCommand command) =>
        string.Equals(command.Target, QuoteCodes.TargetLost, StringComparison.Ordinal);
}
