using EsgTrainingManagement.Api.DTOs;
using EsgTrainingManagement.Api.Enums;
using FluentValidation;

namespace EsgTrainingManagement.Api.Validators;

public class PaginationValidator<T> : AbstractValidator<T> where T : PaginationParams
{
    public PaginationValidator()
    {
        RuleFor(x => x.PageNumber).InclusiveBetween(1, int.MaxValue / 50);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 50);
    }
}

public class EmployeeQueryValidator : PaginationValidator<EmployeeQuery>
{
    public EmployeeQueryValidator() => RuleFor(x => x.JobRoleId)
        .Must(x => x is null || Enum.IsDefined((JobRoleType)x.Value)).WithMessage("Unknown job role.");
}

public class CreateEmployeeValidator : AbstractValidator<CreateEmployeeRequest>
{
    public CreateEmployeeValidator(TimeProvider clock)
    {
        RuleFor(x => x.Name).EmployeeName();
        RuleFor(x => x.EmployeeNumber).RegistrationNumber();
        RuleFor(x => x.Email).EmployeeEmail();
        RuleFor(x => x.JobRole).IsInEnum();
        RuleFor(x => x.HireDate).Must(date => EmployeeRules.IsValidHireDate(date, clock))
            .WithMessage(EmployeeRules.InvalidHireDate);
    }
}

public class UpdateEmployeeValidator : AbstractValidator<UpdateEmployeeRequest>
{
    public UpdateEmployeeValidator(TimeProvider clock)
    {
        RuleFor(x => x).Must(x => x.Name is not null || x.EmployeeNumber is not null || x.Email is not null ||
                                 x.HireDate.HasValue || x.IsActive.HasValue || x.JobRole.HasValue)
            .WithMessage("Provide at least one editable employee property.");
        RuleFor(x => x.Name!).EmployeeName().When(x => x.Name is not null);
        RuleFor(x => x.EmployeeNumber!).RegistrationNumber().When(x => x.EmployeeNumber is not null);
        RuleFor(x => x.Email!).EmployeeEmail().When(x => x.Email is not null);
        RuleFor(x => x.JobRole).IsInEnum().When(x => x.JobRole.HasValue);
        RuleFor(x => x.HireDate)
            .Must(date => date.HasValue && EmployeeRules.IsValidHireDate(date.Value, clock))
            .WithMessage(EmployeeRules.InvalidHireDate).When(x => x.HireDate.HasValue);
    }
}

internal static class EmployeeRules
{
    internal const string InvalidHireDate = "Hire date must be a nonfuture UTC timestamp.";

    internal static IRuleBuilderOptions<T, string> EmployeeName<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().MaximumLength(150);

    internal static IRuleBuilderOptions<T, string> RegistrationNumber<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().MaximumLength(30);

    internal static IRuleBuilderOptions<T, string> EmployeeEmail<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().EmailAddress().MaximumLength(150);

    internal static bool IsValidHireDate(DateTime date, TimeProvider clock) =>
        date.Kind == DateTimeKind.Utc && date <= clock.GetUtcNow().UtcDateTime && date > DateTime.MinValue;
}
