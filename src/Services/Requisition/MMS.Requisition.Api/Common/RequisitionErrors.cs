namespace MMS.Requisition.Common;

/// <summary>Mã lỗi nghiệp vụ của Requisition. Mã chung (NOT_FOUND, FORBIDDEN...) nằm ở ErrorCodes trong BuildingBlocks.</summary>
public static class RequisitionErrors
{
    public const string BudgetInsufficient      = "BUDGET_INSUFFICIENT";
    public const string BudgetNotConfigured     = "BUDGET_NOT_CONFIGURED";
    public const string BudgetPeriodClosed      = "BUDGET_PERIOD_CLOSED";
    public const string BudgetPeriodOverlap     = "BUDGET_PERIOD_OVERLAP";
    public const string BudgetAlreadyReserved   = "BUDGET_ALREADY_RESERVED";
    public const string BudgetAlreadyRefunded   = "BUDGET_ALREADY_REFUNDED";
    public const string RequestNotEditable      = "REQUEST_NOT_EDITABLE";
    public const string RequestAlreadyDecided   = "REQUEST_ALREADY_DECIDED";
    public const string RequestEmpty            = "REQUEST_EMPTY";
    public const string MaterialInactive        = "MATERIAL_INACTIVE";
    public const string MaterialRoutingMismatch = "MATERIAL_ROUTING_MISMATCH";
    public const string NotRequestOwner         = "NOT_REQUEST_OWNER";
    public const string DepartmentMismatch      = "DEPARTMENT_MISMATCH";
}
