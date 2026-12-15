using CompanyScorecard.Application.Features.Jobs;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Jobs;
using FluentValidation;

namespace CompanyScorecard.Application.Features.Quotes.Commands.WinQuote;

/// <summary>Kazanma ve önizlemenin ortak sihirbaz alanları (spec 0011 Req 2, 4, 5; spec 0032 Req 1–6).</summary>
public interface IWinFields
{
    /// <summary>Kazanma tarihi (kurum takvimi).</summary>
    DateOnly Date { get; }

    /// <summary>
    /// <c>one_time</c> · <c>equal_installments</c> · <c>recurring</c> · <c>manual</c> · <c>recurring_open_ended</c>.
    /// </summary>
    string Template { get; }

    /// <summary>
    /// Eşit taksitte taksit sayısı (2–12), aylık tekrarlıda ay sayısı (2–24); diğerlerinde (süresiz dahil) dikkate
    /// alınmaz.
    /// </summary>
    int? Installments { get; }

    /// <summary>Başlangıç dönemi, <c>YYYY-AA</c>; elle şablonda dikkate alınmaz.</summary>
    string? StartPeriod { get; }

    /// <summary>Yalnız elle şablonda: satırlar (dönem, tr-TR tutar); diğerlerinde dikkate alınmaz.</summary>
    IReadOnlyList<ManualLineRequest>? Lines { get; }
}

/// <summary>
/// Biçim kuralları: şablon kodu tanımlı, başlangıç dönemi <c>YYYY-AA</c> (elle şablon dışında). Tarih ve
/// dağıtım kuralları (elle satırların biçimi dahil)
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
            .When(x => !JobCodes.IsManual(x.Template))
            .WithMessage("Başlangıç dönemini seçin.");
    }
}

/// <summary>Doğrulanmış alanlardan şablon ve (elle şablon dışında) başlangıç dönemi.</summary>
internal static class WinFieldsParser
{
    public static (AllocationTemplate Template, Period? StartPeriod) Parse(IWinFields fields)
    {
        // Doğrulayıcı şablon kodunu ve (elle şablon dışında) dönem biçimini doğrulamıştır.
        if (!JobCodes.TryParseTemplate(fields.Template, out var template))
        {
            throw new InvalidOperationException("Kazanma alanları doğrulanmamış.");
        }

        if (template == AllocationTemplate.Manual)
        {
            return (template, null);
        }

        return Period.TryParse(fields.StartPeriod, out var startPeriod)
            ? (template, startPeriod)
            : throw new InvalidOperationException("Kazanma alanları doğrulanmamış.");
    }
}
