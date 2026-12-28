using FluentValidation;

namespace MMS.MasterData.Features.Warehouses;

public sealed class CreateWarehouseRequestValidator : AbstractValidator<CreateWarehouseRequest>
{
    public CreateWarehouseRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(32).Matches("^[A-Za-z0-9._-]+$");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(128);
        RuleFor(x => x.WarehouseType)
            .Must(t => WarehouseTypes.All.Contains(t))
            .WithMessage($"Warehouse type must be one of: {string.Join(", ", WarehouseTypes.All)}.");
        RuleFor(x => x.Description).MaximumLength(256);
    }
}

public sealed class UpdateWarehouseRequestValidator : AbstractValidator<UpdateWarehouseRequest>
{
    public UpdateWarehouseRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(128);
        RuleFor(x => x.WarehouseType)
            .Must(t => WarehouseTypes.All.Contains(t))
            .WithMessage($"Warehouse type must be one of: {string.Join(", ", WarehouseTypes.All)}.");
        RuleFor(x => x.Description).MaximumLength(256);
        RuleFor(x => x.RowVersion).NotEmpty();
    }
}

public sealed class CreateWarehouseBinRequestValidator : AbstractValidator<CreateWarehouseBinRequest>
{
    public CreateWarehouseBinRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(32).Matches("^[A-Za-z0-9._-]+$");
        RuleFor(x => x.Name).MaximumLength(128);
    }
}
