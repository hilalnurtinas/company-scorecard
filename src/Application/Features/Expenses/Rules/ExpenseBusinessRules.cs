using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Expenses;
using NArchitecture.Core.Application.Rules;
using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Features.Expenses.Rules;

/// <summary>Bir gider formunun doğrulanmış değerleri.</summary>
public sealed record ExpenseFields(
    DateOnly Date,
    Guid CategoryId,
    decimal Amount,
    string? Description
);

/// <summary>
/// Giderler modülünün kuralları (spec 0019): oturum, seçilebilir ay (geçen yılın başı – gelecek yılın sonu,
/// kurumun takvimine göre; plan R6) ve form alanları. Alan mesajları spec metniyledir ve girilen değeri içermez
/// (açıklama kişisel veri olabilir; plan R9). Tüm alan hataları tek <see cref="ValidationException"/>'da döner.
/// </summary>
public sealed class ExpenseBusinessRules(ITenantContext tenantContext) : BaseBusinessRules
{
    public const string DateField = "Date";
    public const string CategoryField = "CategoryId";
    public const string AmountField = "Amount";
    public const string DescriptionField = "Description";
    public const string EndPeriodField = "EndPeriod";
    public const string PeriodField = "Period";
    public const string NameField = "Name";

    public const string DateRequiredMessage = "Tarih seçin.";
    public const string DateRangeMessage =
        "Tarih geçen yılın başından gelecek yılın sonuna kadar olabilir.";
    public const string CategoryRequiredMessage = "Kategori seçin.";
    public const string AmountInvalidMessage =
        "Tutar 0'dan büyük, en çok iki ondalıklı bir tutar olmalı.";
    public const string AmountTooLargeMessage = "Tutar en fazla ₺999.999.999.999,99 olabilir.";
    public const string DescriptionTooLongMessage = "Açıklama en fazla 200 karakter olabilir.";
    public const string EndPeriodBeforeStartMessage = "Bitiş ayı başlangıçtan önce olamaz.";
    public const string EndPeriodRangeMessage =
        "Bitiş ayı en geç gelecek yılın Aralık ayı olabilir.";
    public const string PeriodInvalidMessage = "Ay geçersiz.";
    public const string NameRequiredMessage = "Kategori adı 1–60 karakter olmalı.";
    public const string NotFoundMessage = "Kayıt bulunamadı.";

    /// <summary>Kurum ve kullanıcı yalnız oturumdan gelir (yasak 6); oturum yoksa 401.</summary>
    public (Guid OrganizationId, Guid UserId) EnsureSession()
    {
        if (
            tenantContext.OrganizationId is not { } organizationId
            || tenantContext.UserId is not { } userId
        )
        {
            throw new UnauthenticatedException();
        }

        return (organizationId, userId);
    }

    /// <summary>Ay metni (<c>YYYY-AA</c>) ve seçilebilir aralık; aksi 404 (Req 1).</summary>
    public static Period EnsureSelectablePeriod(string? text, DateOnly today)
    {
        if (!Period.TryParse(text, out var period) || !ExpensePeriods.IsSelectable(period, today))
        {
            throw new NotFoundException(NotFoundMessage);
        }

        return period;
    }

    /// <summary>
    /// Form alanlarının hataları (Req 4) — doğrulayıcılar ve <see cref="EnsureFields"/> aynı kuralı kullanır.
    /// <paramref name="checkDate"/> false ise tarih alanı sorulmaz (tekrar kuralının tarihi yoktur).
    /// </summary>
    public static List<(string Field, string Message)> FieldErrors(
        DateOnly? date,
        Guid? categoryId,
        string? amountText,
        string? descriptionText,
        DateOnly today,
        bool checkDate = true
    )
    {
        var errors = new List<(string, string)>();
        if (checkDate && date is null)
        {
            errors.Add((DateField, DateRequiredMessage));
        }
        else if (checkDate && !ExpensePeriods.IsSelectable(Period.FromDate(date!.Value), today))
        {
            errors.Add((DateField, DateRangeMessage));
        }

        if (categoryId is null || categoryId == Guid.Empty)
        {
            errors.Add((CategoryField, CategoryRequiredMessage));
        }

        if (!ExpenseAmount.TryParse(amountText, out _, out var amountError))
        {
            errors.Add(
                (
                    AmountField,
                    amountError == ExpenseAmountError.TooLarge
                        ? AmountTooLargeMessage
                        : AmountInvalidMessage
                )
            );
        }

        if (!ExpenseDescription.TryNormalize(descriptionText, out _))
        {
            errors.Add((DescriptionField, DescriptionTooLongMessage));
        }

        return errors;
    }

    /// <summary>Bitiş ayı metninin biçim ve üst sınır hataları (başlangıca göre denetim kayda bağlıdır).</summary>
    public static List<(string Field, string Message)> EndPeriodFormatErrors(
        string? text,
        string field,
        DateOnly today,
        bool required = false
    )
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return required ? [(field, PeriodInvalidMessage)] : [];
        }

        if (!Period.TryParse(text.Trim(), out var end))
        {
            return [(field, PeriodInvalidMessage)];
        }

        return end > ExpensePeriods.To(today) ? [(field, EndPeriodRangeMessage)] : [];
    }

    /// <summary>Form alanları (Req 4): eksik ya da kurala uymayan her alan kendi mesajıyla.</summary>
    public static ExpenseFields EnsureFields(
        DateOnly? date,
        Guid? categoryId,
        string? amountText,
        string? descriptionText,
        DateOnly today,
        List<(string Field, string Message)>? errors = null
    )
    {
        errors ??= [];
        if (date is null)
        {
            errors.Add((DateField, DateRequiredMessage));
        }
        else if (!ExpensePeriods.IsSelectable(Period.FromDate(date.Value), today))
        {
            errors.Add((DateField, DateRangeMessage));
        }

        if (categoryId is null || categoryId == Guid.Empty)
        {
            errors.Add((CategoryField, CategoryRequiredMessage));
        }

        decimal amount = 0m;
        if (!ExpenseAmount.TryParse(amountText, out amount, out var amountError))
        {
            errors.Add(
                (
                    AmountField,
                    amountError == ExpenseAmountError.TooLarge
                        ? AmountTooLargeMessage
                        : AmountInvalidMessage
                )
            );
        }

        if (!ExpenseDescription.TryNormalize(descriptionText, out var description))
        {
            errors.Add((DescriptionField, DescriptionTooLongMessage));
        }

        ThrowIfAny(errors);
        return new ExpenseFields(date!.Value, categoryId!.Value, amount, description);
    }

    /// <summary>
    /// İsteğe bağlı bitiş ayı (Req 6): boş = bitiş yok; <paramref name="start"/>'tan önce olamaz, en geç gelecek
    /// yılın Aralık'ı.
    /// </summary>
    public static Period? ParseEndPeriod(
        string? text,
        Period start,
        DateOnly today,
        List<(string Field, string Message)> errors
    )
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (!Period.TryParse(text.Trim(), out var end))
        {
            errors.Add((EndPeriodField, PeriodInvalidMessage));
            return null;
        }

        if (end < start)
        {
            errors.Add((EndPeriodField, EndPeriodBeforeStartMessage));
        }
        else if (end > ExpensePeriods.To(today))
        {
            errors.Add((EndPeriodField, EndPeriodRangeMessage));
        }

        return end;
    }

    public static ExpenseCategoryName EnsureCategoryName(string? text)
    {
        if (!ExpenseCategoryName.TryCreate(text, out var name))
        {
            ThrowIfAny([(NameField, NameRequiredMessage)]);
        }

        return name;
    }

    public static void ThrowIfAny(IReadOnlyCollection<(string Field, string Message)> errors)
    {
        if (errors.Count == 0)
        {
            return;
        }

        throw new ValidationException([
            .. errors
                .GroupBy(e => e.Field, StringComparer.Ordinal)
                .Select(g => new ValidationExceptionModel
                {
                    Property = g.Key,
                    Errors = [.. g.Select(e => e.Message)],
                }),
        ]);
    }

    /// <summary>Kategori kurumun mu (kiracı filtresi altında); değilse 404.</summary>
    public static async Task EnsureCategoryExistsAsync(
        IExpenseRepository expenses,
        Guid categoryId,
        CancellationToken cancellationToken
    )
    {
        if (!await expenses.CategoryExistsAsync(categoryId, cancellationToken))
        {
            throw new NotFoundException(NotFoundMessage);
        }
    }

    public static T EnsureFound<T>(T? value)
        where T : class => value ?? throw new NotFoundException(NotFoundMessage);
}
