using FluentValidation;

namespace MMS.Requisition;

/// <summary>Quy tắc chung cho dòng vật tư của yêu cầu xuất.</summary>
public sealed class IssueRequestLineInputValidator : AbstractValidator<IssueRequestLineInput>
{
    public IssueRequestLineInputValidator()
    {
        RuleFor(x => x.MaterialId)
            .GreaterThan(0).WithMessage("Material is required.");

        RuleFor(x => x.RequestedQuantity)
            .GreaterThan(0).WithMessage("Requested quantity must be greater than 0.")
            // Chặn số vô lý ngay từ đầu vào thay vì để tràn khi nhân với đơn giá.
            .LessThanOrEqualTo(1_000_000).WithMessage("Requested quantity exceeds the allowed limit.");

        RuleFor(x => x.Note)
            .MaximumLength(500);
    }
}

public sealed class CreateIssueRequestValidator : AbstractValidator<CreateIssueRequestRequest>
{
    public CreateIssueRequestValidator()
    {
        RuleFor(x => x.WarehouseId)
            .GreaterThan(0).WithMessage("Source warehouse is required.");

        RuleFor(x => x.Purpose)
            .NotEmpty().WithMessage("Purpose is required.")
            .MaximumLength(500);

        RuleFor(x => x.Notes).MaximumLength(1000);

        RuleFor(x => x.Lines)
            .NotEmpty().WithMessage("Request must contain at least one material line.");

        RuleForEach(x => x.Lines).SetValidator(new IssueRequestLineInputValidator());
    }
}

public sealed class UpdateIssueRequestValidator : AbstractValidator<UpdateIssueRequestRequest>
{
    public UpdateIssueRequestValidator()
    {
        RuleFor(x => x.WarehouseId).GreaterThan(0).WithMessage("Source warehouse is required.");

        RuleFor(x => x.Purpose)
            .NotEmpty().WithMessage("Purpose is required.")
            .MaximumLength(500);

        RuleFor(x => x.Notes).MaximumLength(1000);

        RuleFor(x => x.Lines)
            .NotEmpty().WithMessage("Request must contain at least one material line.");

        RuleForEach(x => x.Lines).SetValidator(new IssueRequestLineInputValidator());

        RuleFor(x => x.RowVersion)
            .NotEmpty().WithMessage("Missing rowVersion for concurrency validation.");
    }
}

/// <summary>
/// Lý do từ chối không bắt buộc ở đây vì approve và reject dùng chung DTO;
/// service kiểm tra riêng cho nhánh reject (spec 4.3).
/// </summary>
public sealed class ApprovalDecisionValidator : AbstractValidator<ApprovalDecisionRequest>
{
    public ApprovalDecisionValidator()
    {
        RuleFor(x => x.Comment).MaximumLength(500);
    }
}

public sealed class CancelIssueRequestValidator : AbstractValidator<CancelIssueRequestRequest>
{
    public CancelIssueRequestValidator()
    {
        RuleFor(x => x.Reason)
            .NotEmpty().WithMessage("Cancellation reason is required.")
            .MaximumLength(500);
    }
}

public sealed class AdjustBudgetValidator : AbstractValidator<AdjustBudgetRequest>
{
    public AdjustBudgetValidator()
    {
        RuleFor(x => x.DepartmentId).GreaterThan(0).WithMessage("Department is required.");
        RuleFor(x => x.BudgetPeriodId).GreaterThan(0).WithMessage("Budget period is required.");

        RuleFor(x => x.Amount)
            .NotEqual(0).WithMessage("Adjustment amount must be non-zero.");

        RuleFor(x => x.Reason)
            .NotEmpty().WithMessage("Budget adjustment reason is required.")
            .MaximumLength(500);
    }
}
