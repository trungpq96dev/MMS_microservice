using FluentValidation;

namespace MMS.MasterData.Features.ShortageReasons;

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
