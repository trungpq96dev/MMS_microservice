using FluentValidation;

namespace MMS.Warehouse.Features.Inventory;

public sealed class SplitPackageRequestValidator : AbstractValidator<SplitPackageRequest>
{
    public SplitPackageRequestValidator()
    {
        RuleFor(x => x.SplitQty).GreaterThan(0);
        RuleFor(x => x.NewBinId!.Value).GreaterThan(0).When(x => x.NewBinId.HasValue);
    }
}
