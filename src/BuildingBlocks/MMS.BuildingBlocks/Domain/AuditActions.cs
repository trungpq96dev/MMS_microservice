namespace MMS.BuildingBlocks;

/// <summary>
/// Các hành động phải ghi audit (spec 13.2).
/// Phase 1 dùng nhóm Auth và MasterData; các nhóm sau bổ sung theo phase.
/// </summary>
public static class AuditActions
{
    // Auth
    public const string Login        = "Login";
    public const string LoginFailed  = "LoginFailed";
    public const string Logout       = "Logout";
    public const string TokenRefresh = "TokenRefresh";

    // Master data
    public const string Create = "Create";
    public const string Update = "Update";
    public const string Delete = "Delete";
    public const string Activate   = "Activate";
    public const string Deactivate = "Deactivate";

    // Issue Request & Budget (spec 13.2)
    public const string Submit          = "Submit";
    public const string Approve         = "Approve";
    public const string Reject          = "Reject";
    public const string Cancel          = "Cancel";
    public const string BudgetReserve   = "BudgetReserve";
    public const string BudgetConsume   = "BudgetConsume";
    public const string BudgetRefund    = "BudgetRefund";
    public const string BudgetAdjust    = "BudgetAdjust";

    // Picking & kho (spec 13.2)
    public const string PickingClaim        = "PickingClaim";
    public const string PickingRelease      = "PickingRelease";
    public const string PickingForceRelease = "PickingForceRelease";
    public const string PickingAutoRelease  = "PickingAutoRelease";
    public const string PickingScan         = "PickingScan";
    public const string PickingScanVoid     = "PickingScanVoid";
    public const string CompleteIssue       = "CompleteIssue";
    public const string CloseShort          = "CloseShort";

    // --- Phase 4: đơn mua hàng và nhận hàng ---
    public const string PoSend              = "PoSend";
    public const string PackagesGenerated   = "PackagesGenerated";
    public const string ReceivingScan       = "ReceivingScan";
    public const string ReceivingScanVoid   = "ReceivingScanVoid";
    public const string ConfirmReceiving    = "ConfirmReceiving";

    // --- Phase 5: chuyển kho ---
    public const string TransferDispatch = "TransferDispatch";
    public const string TransferScan     = "TransferScan";
    public const string TransferScanVoid = "TransferScanVoid";
    public const string TransferReceive  = "TransferReceive";

    // --- Phase 6: đối chiếu SAP & kiểm soát chất lượng ---
    public const string SapImport       = "SapImport";
    public const string SapReconcile    = "SapReconcile";
    public const string SapAdjust       = "SapAdjust";
    public const string SapExport       = "SapExport";
    public const string PeriodOpen           = "PeriodOpen";
    public const string PeriodClose          = "PeriodClose";
    public const string PeriodReopen         = "PeriodReopen";
    public const string ReceivingDiscrepancy = "ReceivingDiscrepancy";
    public const string PickingException     = "PickingException";

    // --- WMS Phase 1-5 (Scripts 77-81) ---
    public const string IqcComplete          = "IqcComplete";
    public const string PutAwayComplete      = "PutAwayComplete";
    public const string VendorReturnDispatch = "VendorReturnDispatch";
    public const string VendorReturnComplete = "VendorReturnComplete";
    public const string StocktakeCount       = "StocktakeCount";
    public const string StocktakeApprove     = "StocktakeApprove";
    public const string PackageSplit         = "PackageSplit";
}
