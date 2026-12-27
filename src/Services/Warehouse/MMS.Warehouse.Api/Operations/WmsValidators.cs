using FluentValidation;

namespace MMS.Warehousing.Operations;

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

public sealed class CreateVendorReturnLineInputValidator : AbstractValidator<CreateVendorReturnLineInput>
{
    public CreateVendorReturnLineInputValidator()
    {
        RuleFor(x => x.MaterialId).GreaterThan(0);
        RuleFor(x => x.ReturnQuantity).GreaterThan(0);
        RuleFor(x => x.UnitCost).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Reason).MaximumLength(500);
    }
}

public sealed class CreateVendorReturnInputValidator : AbstractValidator<CreateVendorReturnInput>
{
    public CreateVendorReturnInputValidator()
    {
        RuleFor(x => x.SupplierId).GreaterThan(0);
        RuleFor(x => x.WarehouseId).GreaterThan(0);
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
        RuleFor(x => x.Notes).MaximumLength(1000);
        RuleForEach(x => x.Lines).SetValidator(new CreateVendorReturnLineInputValidator())
            .When(x => x.Lines is { Count: > 0 });
    }
}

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
