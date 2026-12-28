using FluentValidation;

namespace MMS.Warehouse.Features.VendorReturns;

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
