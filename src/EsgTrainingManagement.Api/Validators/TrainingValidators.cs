using EsgTrainingManagement.Api.DTOs;
using FluentValidation;

namespace EsgTrainingManagement.Api.Validators;

public class CreateTrainingValidator : AbstractValidator<CreateTrainingRequest>
{
    public CreateTrainingValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(TrainingRules.TitleLength);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(TrainingRules.DescriptionLength);
        RuleFor(x => x.EsgPillar).IsInEnum();
        RuleFor(x => x.DurationHours).GreaterThan(0);
        RuleFor(x => x.ValidityMonths).InclusiveBetween(0, TrainingRules.MaximumValidityMonths);
    }
}

public class UpdateTrainingValidator : AbstractValidator<UpdateTrainingRequest>
{
    public UpdateTrainingValidator()
    {
        RuleFor(x => x).Must(x => x.Title is not null || x.Description is not null || x.EsgPillar.HasValue ||
                                 x.DurationHours.HasValue || x.ValidityMonths.HasValue)
            .WithMessage("Provide at least one editable training property.");
        RuleFor(x => x.Title).NotEmpty().MaximumLength(TrainingRules.TitleLength).When(x => x.Title is not null);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(TrainingRules.DescriptionLength)
            .When(x => x.Description is not null);
        RuleFor(x => x.EsgPillar).IsInEnum().When(x => x.EsgPillar.HasValue);
        RuleFor(x => x.DurationHours).GreaterThan(0).When(x => x.DurationHours.HasValue);
        RuleFor(x => x.ValidityMonths).InclusiveBetween(0, TrainingRules.MaximumValidityMonths)
            .When(x => x.ValidityMonths.HasValue);
    }
}

public class TrainingQueryValidator : PaginationValidator<TrainingQuery>
{
    public TrainingQueryValidator()
    {
        RuleFor(x => x.EsgPillar).IsInEnum();
        RuleFor(x => x.Title).MaximumLength(TrainingRules.TitleLength);
    }
}

internal static class TrainingRules
{
    internal const int TitleLength = 150;
    internal const int DescriptionLength = 500;
    internal const int MaximumValidityMonths = 1200;
}
