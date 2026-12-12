using CompanyScorecard.Application.Features.Expenses.Rules;
using CompanyScorecard.Domain.Common;
using FluentValidation;

namespace CompanyScorecard.Application.Features.Expenses.Commands;

/// <summary>
/// Giderler komutlarının alan doğrulayıcıları (docs/security.md: doğrulamadan geçmeyen istek handler'a ulaşmaz;
/// review round 1 M-2). Kurallar <see cref="ExpenseBusinessRules"/>'ta tek yerde; kayıt ve kategori varlığı ile
/// kuralın başlangıcına göre bitiş ayı handler'da (kayda bağlı).
/// </summary>
internal static class ExpenseValidation
{
    public static void Add<T>(
        ValidationContext<T> context,
        IEnumerable<(string Field, string Message)> errors
    )
    {
        foreach (var (field, message) in errors)
        {
            context.AddFailure(field, message);
        }
    }
}

public sealed class CreateExpenseCommandValidator : AbstractValidator<CreateExpenseCommand>
{
    public CreateExpenseCommandValidator(TimeProvider timeProvider) =>
        RuleFor(x => x)
            .Custom(
                (command, context) =>
                {
                    var today = OrganizationClock.Today(timeProvider);
                    ExpenseValidation.Add(
                        context,
                        ExpenseBusinessRules.FieldErrors(
                            command.Date,
                            command.CategoryId,
                            command.Amount,
                            command.Description,
                            today
                        )
                    );
                    if (command.RepeatMonthly && command.Date is { } first)
                    {
                        var errors = new List<(string, string)>();
                        ExpenseBusinessRules.ParseEndPeriod(
                            command.EndPeriod,
                            Period.FromDate(first),
                            today,
                            errors
                        );
                        ExpenseValidation.Add(context, errors);
                    }
                }
            );
}

public sealed class UpdateExpenseCommandValidator : AbstractValidator<UpdateExpenseCommand>
{
    public UpdateExpenseCommandValidator(TimeProvider timeProvider) =>
        RuleFor(x => x)
            .Custom(
                (command, context) =>
                    ExpenseValidation.Add(
                        context,
                        ExpenseBusinessRules.FieldErrors(
                            command.Date,
                            command.CategoryId,
                            command.Amount,
                            command.Description,
                            OrganizationClock.Today(timeProvider)
                        )
                    )
            );
}

public sealed class UpdateExpenseRecurrenceCommandValidator
    : AbstractValidator<UpdateExpenseRecurrenceCommand>
{
    public UpdateExpenseRecurrenceCommandValidator(TimeProvider timeProvider) =>
        RuleFor(x => x)
            .Custom(
                (command, context) =>
                {
                    var today = OrganizationClock.Today(timeProvider);
                    ExpenseValidation.Add(
                        context,
                        ExpenseBusinessRules.FieldErrors(
                            null,
                            command.CategoryId,
                            command.Amount,
                            command.Description,
                            today,
                            checkDate: false
                        )
                    );
                    ExpenseValidation.Add(
                        context,
                        ExpenseBusinessRules.EndPeriodFormatErrors(
                            command.EndPeriod,
                            ExpenseBusinessRules.EndPeriodField,
                            today
                        )
                    );
                }
            );
}

public sealed class EndExpenseRecurrenceCommandValidator
    : AbstractValidator<EndExpenseRecurrenceCommand>
{
    public EndExpenseRecurrenceCommandValidator(TimeProvider timeProvider) =>
        RuleFor(x => x)
            .Custom(
                (command, context) =>
                    ExpenseValidation.Add(
                        context,
                        ExpenseBusinessRules.EndPeriodFormatErrors(
                            command.Period,
                            ExpenseBusinessRules.EndPeriodField,
                            OrganizationClock.Today(timeProvider),
                            required: true
                        )
                    )
            );
}

public sealed class DeleteExpenseCommandValidator : AbstractValidator<DeleteExpenseCommand>
{
    public const string VersionRequiredMessage = "Sürüm gerekli.";

    public DeleteExpenseCommandValidator() =>
        RuleFor(x => x.Version).NotNull().WithMessage(VersionRequiredMessage);
}

public sealed class CreateExpenseCategoryCommandValidator
    : AbstractValidator<CreateExpenseCategoryCommand>
{
    public CreateExpenseCategoryCommandValidator() =>
        RuleFor(x => x.Name)
            .Must(name => Domain.Expenses.ExpenseCategoryName.TryCreate(name, out _))
            .WithMessage(ExpenseBusinessRules.NameRequiredMessage);
}

public sealed class RenameExpenseCategoryCommandValidator
    : AbstractValidator<RenameExpenseCategoryCommand>
{
    public RenameExpenseCategoryCommandValidator() =>
        RuleFor(x => x.Name)
            .Must(name => Domain.Expenses.ExpenseCategoryName.TryCreate(name, out _))
            .WithMessage(ExpenseBusinessRules.NameRequiredMessage);
}
