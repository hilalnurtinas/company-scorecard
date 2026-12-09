using CompanyScorecard.Application.Features.Jobs;
using CompanyScorecard.Domain.Common;
using FluentValidation;

namespace CompanyScorecard.Application.Features.Quotes.Commands.WinQuote;

/// <summary>Kazanma ve önizlemenin ortak sihirbaz alanları (spec 0011 Req 2, 4, 5).</summary>
public interface IWinFields
{
    /// <summary>Kazanma tarihi (kurum takvimi).</summary>
    DateOnly Date { get; }

    /// <summary><c>one_time</c> · <c>equal_installments</c>.</summary>
    string Template { get; }

    /// <summary>Eşit taksitte taksit sayısı (2–12); tek seferlikte dikkate alınmaz.</summary>
    int? Installments { get; }

    /// <summary>Başlangıç dönemi, <c>YYYY-AA</c>.</summary>
    string StartPeriod { get; }
}

/// <summary>
/// Biçim kuralları: şablon kodu tanımlı, başlangıç dönemi <c>YYYY-AA</c>. Tarih ve dağıtım kuralları
/// teklife ve kazanma tarihine bağlıdır: <c>QuoteBusinessRules</c>, <c>JobBusinessRules</c>. Mesajlar
/// girilen değeri içermez.
/// </summary>
internal sealed class WinFieldsValidator : AbstractValidator<IWinFields>
{
    public WinFieldsValidator()
    {
        RuleFor(x => x.Template)
            .Must(template => JobCodes.TryParseTemplate(template, out _))
            .WithMessage("Dağıtım şablonunu seçin.");
        RuleFor(x => x.StartPeriod)
            .Must(period => Period.TryParse(period, out _))
            .WithMessage("Başlangıç dönemini seçin.");
    }
}
