using FluentValidation;

namespace MMS.Requisition.Features.Budgets;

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
