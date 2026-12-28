using FluentValidation;

namespace MMS.Warehouse.Features.Stocktakes;

public sealed class CreateStocktakeRequestValidator : AbstractValidator<CreateStocktakeRequest>
{
    private static readonly string[] AllowedTypes = ["CycleCount", "FullStocktake"];

    public CreateStocktakeRequestValidator()
    {
        RuleFor(x => x.WarehouseId).GreaterThan(0);
        RuleFor(x => x.ZoneCode).MaximumLength(32);
        RuleFor(x => x.CountType).NotEmpty()
            .Must(t => AllowedTypes.Contains(t, StringComparer.OrdinalIgnoreCase))
            .WithMessage("CountType must be CycleCount or FullStocktake.");
        RuleFor(x => x.Notes).MaximumLength(1000);
    }
}

public sealed class RecordStocktakeCountRequestValidator : AbstractValidator<RecordStocktakeCountRequest>
{
    public RecordStocktakeCountRequestValidator()
    {
        RuleFor(x => x.CountedQty).GreaterThanOrEqualTo(0);
        RuleFor(x => x.AdjustmentReason).MaximumLength(500);
    }
}
