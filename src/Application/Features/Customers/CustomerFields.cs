using CompanyScorecard.Domain.Customers;
using FluentValidation;

namespace CompanyScorecard.Application.Features.Customers;

/// <summary>Oluşturma ve düzenlemenin ortak alanları (spec 0005, Req 2).</summary>
public interface ICustomerFields
{
    string Title { get; }

    string? ContactName { get; }

    string? Email { get; }

    string? Phone { get; }

    IReadOnlyList<string?>? Tags { get; }
}

/// <summary>
/// Alan kuralları boşluk düzeltmesinden sonra uygulanır. Mesajlar Türkçedir ve girilen değeri asla
/// içermez (<c>{PropertyValue}</c> yok — KVKK, spec 0005 Req 11).
/// </summary>
internal sealed class CustomerFieldsValidator : AbstractValidator<ICustomerFields>
{
    public CustomerFieldsValidator()
    {
        RuleFor(x => x.Title)
            .Cascade(CascadeMode.Stop)
            .Must(t => CustomerText.Normalize(t).Length > 0)
            .WithMessage("Unvan zorunludur.")
            .Must(t => CustomerText.Normalize(t).Length <= Customer.TitleMaxLength)
            .WithMessage($"Unvan en çok {Customer.TitleMaxLength} karakter olabilir.");

        RuleFor(x => x.ContactName)
            .Must(c => CustomerText.Normalize(c).Length <= Customer.ContactNameMaxLength)
            .WithMessage($"Yetkili kişi en çok {Customer.ContactNameMaxLength} karakter olabilir.");

        RuleFor(x => CustomerText.Normalize(x.Email))
            .Cascade(CascadeMode.Stop)
            .MaximumLength(Customer.EmailMaxLength)
            .WithMessage($"E-posta en çok {Customer.EmailMaxLength} karakter olabilir.")
            .Must(CustomerText.IsValidEmail)
            .WithMessage("Geçerli bir e-posta girin (ad@alan.uzantı).")
            .When(x => CustomerText.Normalize(x.Email).Length > 0)
            .OverridePropertyName(nameof(ICustomerFields.Email));

        RuleFor(x => CustomerText.Normalize(x.Phone))
            .Cascade(CascadeMode.Stop)
            .MaximumLength(Customer.PhoneMaxLength)
            .WithMessage($"Telefon en çok {Customer.PhoneMaxLength} karakter olabilir.")
            .Must(p => p.All(c => char.IsAsciiDigit(c) || c is ' ' or '+' or '(' or ')' or '-'))
            .WithMessage("Telefon yalnız rakam, boşluk, +, (, ) ve - içerebilir.")
            .Must(p => p.Count(char.IsAsciiDigit) >= Customer.PhoneMinDigits)
            .WithMessage($"Telefon en az {Customer.PhoneMinDigits} rakam içermeli.")
            .When(x => CustomerText.Normalize(x.Phone).Length > 0)
            .OverridePropertyName(nameof(ICustomerFields.Phone));

        RuleFor(x => CustomerText.NormalizeTags(x.Tags))
            .Cascade(CascadeMode.Stop)
            .Must(tags => tags.Length <= Customer.MaxTags)
            .WithMessage($"En çok {Customer.MaxTags} etiket girilebilir.")
            .Must(tags => tags.All(t => t.Length <= Customer.TagMaxLength))
            .WithMessage($"Her etiket en çok {Customer.TagMaxLength} karakter olabilir.")
            .OverridePropertyName(nameof(ICustomerFields.Tags));
    }
}
