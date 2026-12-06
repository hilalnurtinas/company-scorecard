using FluentValidation;

namespace CompanyScorecard.Application.Features.Customers.Commands.CreateCustomer;

public sealed class CreateCustomerCommandValidator : AbstractValidator<CreateCustomerCommand>
{
    public CreateCustomerCommandValidator() => Include(new CustomerFieldsValidator());
}
