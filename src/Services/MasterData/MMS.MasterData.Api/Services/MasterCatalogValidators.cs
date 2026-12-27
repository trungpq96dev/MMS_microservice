using FluentValidation;

namespace MMS.MasterData;

public sealed class CreateSupplierRequestValidator : AbstractValidator<CreateSupplierRequest>
{
    public CreateSupplierRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(32).Matches("^[A-Za-z0-9._-]+$");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.ContactName).MaximumLength(128);
        RuleFor(x => x.Email).MaximumLength(256).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.Phone).MaximumLength(32);
        RuleFor(x => x.Address).MaximumLength(500);
    }
}

public sealed class UpdateSupplierRequestValidator : AbstractValidator<UpdateSupplierRequest>
{
    public UpdateSupplierRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.ContactName).MaximumLength(128);
        RuleFor(x => x.Email).MaximumLength(256).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.Phone).MaximumLength(32);
        RuleFor(x => x.Address).MaximumLength(500);
        RuleFor(x => x.RowVersion).NotEmpty();
    }
}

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

public sealed class CreateUnitOfMeasureRequestValidator : AbstractValidator<CreateUnitOfMeasureRequest>
{
    public CreateUnitOfMeasureRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(16).Matches("^[A-Za-z0-9._-]+$");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(64);
        RuleFor(x => x.DecimalPlaces).InclusiveBetween((byte)0, (byte)4);
    }
}

public sealed class UpdateUnitOfMeasureRequestValidator : AbstractValidator<UpdateUnitOfMeasureRequest>
{
    public UpdateUnitOfMeasureRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(64);
        RuleFor(x => x.DecimalPlaces).InclusiveBetween((byte)0, (byte)4);
    }
}

public sealed class CreateShortageReasonRequestValidator : AbstractValidator<CreateShortageReasonRequest>
{
    public CreateShortageReasonRequestValidator()
    {
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(128);
        RuleFor(x => x.NameVi).NotEmpty().MaximumLength(128);
        RuleFor(x => x.Scope).NotEmpty().Must(ShortageReasonScopes.IsValid)
            .WithMessage("Scope must be Picking, Receiving, or Both.");
        RuleFor(x => x.SortOrder!.Value).InclusiveBetween(0, 9999).When(x => x.SortOrder.HasValue);
    }
}

public sealed class UpdateShortageReasonRequestValidator : AbstractValidator<UpdateShortageReasonRequest>
{
    public UpdateShortageReasonRequestValidator()
    {
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(128);
        RuleFor(x => x.NameVi).NotEmpty().MaximumLength(128);
        RuleFor(x => x.Scope).NotEmpty().Must(ShortageReasonScopes.IsValid)
            .WithMessage("Scope must be Picking, Receiving, or Both.");
        RuleFor(x => x.SortOrder).InclusiveBetween(0, 9999);
    }
}
