using EsgTrainingManagement.Api.DTOs;
using FluentValidation;

namespace EsgTrainingManagement.Api.Validators;

public class JobRoleQueryValidator : PaginationValidator<JobRoleQuery>;

public class CreateRequirementValidator : AbstractValidator<CreateRequirementRequest>
{
    public CreateRequirementValidator() =>
        RuleFor(x => x.DaysAfterHire).InclusiveBetween(0, RequirementRules.MaximumDaysAfterHire);
}

public class UpdateRequirementValidator : AbstractValidator<UpdateRequirementRequest>
{
    public UpdateRequirementValidator()
    {
        RuleFor(x => x).Must(x => x.DaysAfterHire.HasValue || x.IsMandatory.HasValue)
            .WithMessage("Provide at least one editable requirement property.");
        RuleFor(x => x.DaysAfterHire).InclusiveBetween(0, RequirementRules.MaximumDaysAfterHire)
            .When(x => x.DaysAfterHire.HasValue);
    }
}

internal static class RequirementRules
{
    internal const int MaximumDaysAfterHire = 36500;
}
