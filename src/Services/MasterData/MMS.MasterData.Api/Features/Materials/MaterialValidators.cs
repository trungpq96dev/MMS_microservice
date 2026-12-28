using FluentValidation;

namespace MMS.MasterData.Features.Materials;

public sealed class CreateMaterialRequestValidator : AbstractValidator<CreateMaterialRequest>
{
    public CreateMaterialRequestValidator()
    {
        RuleFor(x => x.MaterialCode)
            .NotEmpty().WithMessage("Material code is required.")
            .MaximumLength(32)
            .Matches("^[A-Za-z0-9._-]+$")
            .WithMessage("Material code may only contain letters, digits, and . _ -");

        RuleFor(x => x.MaterialName)
            .NotEmpty().WithMessage("Material name is required.")
            .MaximumLength(200);

        RuleFor(x => x.Description).MaximumLength(500);
        RuleFor(x => x.CategoryId).GreaterThan(0).WithMessage("Material category is required.");
        RuleFor(x => x.UomId).GreaterThan(0).WithMessage("Unit of measure is required.");

        RuleFor(x => x.MasterMaterialSize)
            .GreaterThan(0).WithMessage("MasterMaterialSize must be greater than 0.");

        // spec 3.2: bắt buộc chia kiện thì kích thước kiện phải thực sự dùng được
        RuleFor(x => x.MasterMaterialSize)
            .GreaterThanOrEqualTo(1)
            .When(x => x.PackingRequired)
            .WithMessage("When packing is required, MasterMaterialSize must be at least 1.");

        RuleFor(x => x.StandardPrice).GreaterThanOrEqualTo(0);
        RuleFor(x => x.MinStockLevel).GreaterThanOrEqualTo(0).When(x => x.MinStockLevel.HasValue);
        RuleFor(x => x.SupplierId).GreaterThan(0).When(x => x.SupplierId.HasValue)
            .WithMessage("Invalid supplier.");
    }
}

public sealed class UpdateMaterialRequestValidator : AbstractValidator<UpdateMaterialRequest>
{
    public UpdateMaterialRequestValidator()
    {
        RuleFor(x => x.MaterialName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Description).MaximumLength(500);
        RuleFor(x => x.CategoryId).GreaterThan(0);
        RuleFor(x => x.UomId).GreaterThan(0);
        RuleFor(x => x.MasterMaterialSize).GreaterThan(0);

        RuleFor(x => x.MasterMaterialSize)
            .GreaterThanOrEqualTo(1)
            .When(x => x.PackingRequired)
            .WithMessage("When packing is required, MasterMaterialSize must be at least 1.");

        RuleFor(x => x.StandardPrice).GreaterThanOrEqualTo(0);
        RuleFor(x => x.MinStockLevel).GreaterThanOrEqualTo(0).When(x => x.MinStockLevel.HasValue);
        RuleFor(x => x.SupplierId).GreaterThan(0).When(x => x.SupplierId.HasValue)
            .WithMessage("Invalid supplier.");

        RuleFor(x => x.RowVersion)
            .NotEmpty().WithMessage("Missing rowVersion; please refresh the data and try again.");
    }
}
