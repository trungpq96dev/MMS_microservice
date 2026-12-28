using FluentValidation;

namespace MMS.Requisition.Features.Budgets;

public sealed class OpenBudgetPeriodValidator : AbstractValidator<OpenBudgetPeriodRequest>
{
    public OpenBudgetPeriodValidator()
    {
        RuleFor(x => x.Year).InclusiveBetween(2000, 2100).WithMessage("Invalid year.");
        RuleFor(x => x.Allocations).SetValidator(new BudgetAllocationsValidator());
    }
}

public sealed class AllocateBudgetValidator : AbstractValidator<AllocateBudgetRequest>
{
    public AllocateBudgetValidator()
    {
        RuleFor(x => x.Allocations).SetValidator(new BudgetAllocationsValidator());
    }
}

public sealed class BudgetAllocationsValidator : AbstractValidator<IReadOnlyList<BudgetAllocationInput>>
{
    public BudgetAllocationsValidator()
    {
        RuleFor(x => x)
            .NotEmpty().WithMessage("At least one department allocation is required.")
            .Must(x => x.Select(a => a.DepartmentId).Distinct().Count() == x.Count)
            .WithMessage("Each department can only be allocated once per period.");

        RuleForEach(x => x).ChildRules(a =>
        {
            a.RuleFor(x => x.DepartmentId).GreaterThan(0).WithMessage("Department is required.");
            a.RuleFor(x => x.Amount).GreaterThan(0).WithMessage("Allocated amount must be greater than 0.");
        });
    }
}
