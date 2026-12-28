using FluentValidation;

namespace MMS.MasterData.Features.Categories;

public sealed class CreateMaterialCategoryRequestValidator : AbstractValidator<CreateMaterialCategoryRequest>
{
    public CreateMaterialCategoryRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(32).Matches("^[A-Za-z0-9._-]+$");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(128);
    }
}

public sealed class UpdateMaterialCategoryRequestValidator : AbstractValidator<UpdateMaterialCategoryRequest>
{
    public UpdateMaterialCategoryRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(128);
    }
}
