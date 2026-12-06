using FluentValidation;

namespace CompanyScorecard.Application.Features.Customers.Commands.UpdateCustomer;

public sealed class UpdateCustomerCommandValidator : AbstractValidator<UpdateCustomerCommand>
{
    public UpdateCustomerCommandValidator() => Include(new CustomerFieldsValidator());
}
