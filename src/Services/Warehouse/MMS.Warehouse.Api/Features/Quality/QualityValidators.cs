using FluentValidation;

namespace MMS.Warehouse.Features.Quality;

public sealed class CreateIqcRequestValidator : AbstractValidator<CreateIqcRequest>
{
    public CreateIqcRequestValidator()
    {
        RuleFor(x => x.WarehouseId).GreaterThan(0);
        RuleFor(x => x.MaterialId).GreaterThan(0);
        RuleFor(x => x.InspectedQty).GreaterThan(0);
        RuleFor(x => x.Notes).MaximumLength(1000);
    }
}

public sealed class CompleteIqcRequestValidator : AbstractValidator<CompleteIqcRequest>
{
    public CompleteIqcRequestValidator()
    {
        RuleFor(x => x.PassedQty).GreaterThanOrEqualTo(0);
        RuleFor(x => x.RejectedQty).GreaterThanOrEqualTo(0);
        RuleFor(x => x.ScrapQty).GreaterThanOrEqualTo(0);
        RuleFor(x => x.DefectReason).MaximumLength(500);
        RuleFor(x => x.Notes).MaximumLength(1000);
    }
}

public sealed class CompletePutAwayRequestValidator : AbstractValidator<CompletePutAwayRequest>
{
    public CompletePutAwayRequestValidator()
    {
        RuleFor(x => x.ToBinId).GreaterThan(0);
        RuleFor(x => x.MovedQty).GreaterThan(0);
        RuleFor(x => x.Notes).MaximumLength(500);
    }
}
