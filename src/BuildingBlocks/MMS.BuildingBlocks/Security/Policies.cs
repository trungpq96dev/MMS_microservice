namespace MMS.BuildingBlocks;

/// <summary>
/// Policy authorization (QĐ-08). Dùng policy thay vì rải [Authorize(Roles=...)]
/// để quy tắc phân quyền nằm một chỗ và đổi được mà không sửa controller.
/// Backend luôn kiểm tra quyền, không chỉ ẩn nút ở Frontend (spec 2.2).
/// </summary>
public static class Policies
{
    public const string MasterDataRead      = "MasterData.Read";
    public const string MasterDataWrite     = "MasterData.Write";
    public const string MaterialsCreate     = "Materials.Create";
    public const string MaterialsUpdate     = "Materials.Update";
    public const string MaterialsImport     = "Materials.Import";
    public const string ApprovalMatrixRead  = "ApprovalMatrix.View";
    public const string ApprovalMatrixWrite = "ApprovalMatrix.Update";
    public const string AuditRead           = "Audit.Read";
    public const string UserManage          = "User.Manage";

    /* Quản trị người dùng tách theo việc, không gộp một chỗ.

       Gộp lại thì một role chỉ có Users.View cũng gọi được reset-password của
       Admin: policy đạt khi có BẤT KỲ quyền nào trong nhóm, nên quyền xem mở
       luôn cửa quyền sửa (C16). */
    public const string UserRead            = "User.Read";
    public const string UserCreate          = "User.Create";
    public const string UserUpdate          = "User.Update";

    // --- Phase 2: ngân sách và yêu cầu xuất ---
    public const string BudgetRead     = "Budget.Read";
    public const string BudgetAdjust   = "Budget.Adjust";
    public const string RequestCreate        = "Request.Create";
    public const string InboundRequestCreate = "InboundRequest.Create";
    public const string RequestRead          = "Request.Read";
    public const string ApproveLeader  = "Approval.Leader";
    public const string ApproveGps     = "Approval.GPS";
    public const string EmailRead      = "Email.Read";
    public const string EmailManage    = "Email.Manage";

    // --- Phase 3: kho và lấy hàng trên tablet ---

    /// <summary>Xem tồn kho, lô và sổ cái kho.</summary>
    public const string InventoryRead = "Inventory.Read";

    /// <summary>Xem Stock nhập kho và Stock xuất kho chuyên biệt.</summary>
    public const string StockMovementRead = "Inventory.StockMovementRead";

    /// <summary>Lấy hàng trên tablet: nhận yêu cầu, quét, hoàn tất.</summary>
    public const string Picking = "Picking";

    /// <summary>Cưỡng chế thu hồi phiên lấy hàng của người khác (OQ-06).</summary>
    public const string PickingForceRelease = "Picking.ForceRelease";

    // --- Phase 4: đơn mua hàng và nhận hàng ---

    /// <summary>Xem đơn mua và lịch sử nhận hàng.</summary>
    public const string PurchaseOrderRead = "PurchaseOrder.Read";

    /// <summary>Tạo, sửa, trình và gửi đơn mua cho nhà cung cấp.</summary>
    public const string PurchaseOrderWrite = "PurchaseOrder.Write";

    /// <summary>Tạo và sửa yêu cầu đặt hàng (PR).</summary>
    public const string PurchaseRequestCreate = "PurchaseRequest.Create";

    /// <summary>Duyệt yêu cầu đặt hàng (PR) và chuyển thành PO / quản trị kế hoạch PO Month.</summary>
    public const string PurchaseRequestApprove = "PurchaseRequest.Approve";

    /// <summary>Quét kiện và xác nhận nhận hàng vào kho.</summary>
    public const string Receiving = "Receiving";

    // --- Phase 6: đối chiếu SAP ---

    /// <summary>Xem kỳ kế toán, lô nạp SAP và kết quả đối chiếu.</summary>
    public const string SapRead = "Sap.Read";

    /// <summary>Nạp file, chạy đối chiếu, mở kỳ.</summary>
    public const string SapWrite = "Sap.Write";

    /// <summary>Điều chỉnh của kế toán, kể cả cấp thêm ngân sách.</summary>
    public const string SapAdjust = "Sap.Adjust";

    /// <summary>Đóng kỳ kế toán. Tách riêng vì đóng rồi là chặn sửa giao dịch.</summary>
    public const string SapClose = "Sap.Close";

    // --- WMS Phase 2-5 (Scripts 78-81) ---
    public const string IqcView              = "Iqc.View";
    public const string IqcInspect           = "Iqc.Inspect";
    public const string PutAwayView          = "PutAway.View";
    public const string PutAwayOperate       = "PutAway.Operate";
    public const string VendorReturnsView    = "VendorReturns.View";
    public const string VendorReturnsCreate  = "VendorReturns.Create";
    public const string VendorReturnsApprove = "VendorReturns.Approve";
    public const string VendorReturnsDispatch = "VendorReturns.Dispatch";
    public const string StocktakeView        = "Stocktake.View";
    public const string StocktakeCount       = "Stocktake.Count";
    public const string StocktakeApprove     = "Stocktake.Approve";

    /// <summary>Policy -> các role được phép. Api đọc map này để đăng ký authorization.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> RoleMap =
        new Dictionary<string, string[]>
        {
            [MasterDataRead] =
            [
                RoleCodes.Admin, RoleCodes.Requester, RoleCodes.Leader, RoleCodes.Gps,
                RoleCodes.WarehouseStaff, RoleCodes.Accounting, RoleCodes.Pm
            ],
            [MasterDataWrite] = [RoleCodes.Admin],
            [AuditRead]       = [RoleCodes.Admin, RoleCodes.Pm],
            [UserManage]      = [RoleCodes.Admin],
            [UserRead]        = [RoleCodes.Admin],
            [UserCreate]      = [RoleCodes.Admin],
            [UserUpdate]      = [RoleCodes.Admin],

            // Ai cũng xem được ngân sách để biết còn bao nhiêu trước khi xin,
            // nhưng chỉ kế toán và admin mới điều chỉnh được.
            [BudgetRead] =
            [
                RoleCodes.Admin, RoleCodes.Requester, RoleCodes.Leader, RoleCodes.Gps,
                RoleCodes.WarehouseStaff, RoleCodes.Accounting, RoleCodes.Pm
            ],
            [BudgetAdjust]  = [RoleCodes.Admin, RoleCodes.Accounting],

            [RequestCreate]        = [RoleCodes.Admin, RoleCodes.Requester],
            [InboundRequestCreate] = [RoleCodes.Admin, RoleCodes.Requester, RoleCodes.WarehouseStaff, RoleCodes.Gps, RoleCodes.Pm],
            [RequestRead] =
            [
                RoleCodes.Admin, RoleCodes.Requester, RoleCodes.Leader, RoleCodes.Gps,
                RoleCodes.WarehouseStaff, RoleCodes.Accounting, RoleCodes.Pm
            ],

            // Leader duyệt bước một, GPS duyệt bước hai. Admin có cả hai để demo
            // chạy được một mình khi cần.
            [ApproveLeader] = [RoleCodes.Admin, RoleCodes.Leader],
            [ApproveGps]    = [RoleCodes.Admin, RoleCodes.Gps],

            // Hàng đợi email là chuyện vận hành, không phải nghiệp vụ kho; chỉ
            // Admin và PM cần nhìn, và chỉ Admin được bấm gửi lại.
            [EmailRead]     = [RoleCodes.Admin, RoleCodes.Pm],
            [EmailManage]   = [RoleCodes.Admin],

            // Tồn kho ai cũng xem được: người yêu cầu cần biết còn hàng không
            // trước khi xin, kế toán cần đối soát.
            [InventoryRead] =
            [
                RoleCodes.Admin, RoleCodes.Requester, RoleCodes.Leader, RoleCodes.Gps,
                RoleCodes.WarehouseStaff, RoleCodes.Accounting, RoleCodes.Pm
            ],

            // Stock nhập kho & xuất kho dành cho khối kho, điều phối, mua hàng và kế toán.
            [StockMovementRead] =
            [
                RoleCodes.Admin, RoleCodes.WarehouseStaff, RoleCodes.Gps,
                RoleCodes.Pm, RoleCodes.Accounting
            ],

            // Lấy hàng là việc của nhân viên kho. GPS có mặt vì OQ-12 cho họ
            // đóng thiếu hàng, và Admin để demo chạy được một mình.
            [Picking]             = [RoleCodes.Admin, RoleCodes.WarehouseStaff, RoleCodes.Gps],
            [PickingForceRelease] = [RoleCodes.Admin, RoleCodes.Gps],

            // Đơn mua: ai cũng xem được tiến độ hàng về vì nó quyết định bao giờ
            // yêu cầu xuất của họ có hàng.
            [PurchaseOrderRead] =
            [
                RoleCodes.Admin, RoleCodes.Requester, RoleCodes.Leader, RoleCodes.Gps,
                RoleCodes.WarehouseStaff, RoleCodes.Accounting, RoleCodes.Pm
            ],

            // Mua hàng là việc của PM và GPS; Admin để demo chạy được một mình.
            [PurchaseOrderWrite]     = [RoleCodes.Admin, RoleCodes.Pm, RoleCodes.Gps],
            [PurchaseRequestCreate]  = [RoleCodes.Admin, RoleCodes.Pm, RoleCodes.Gps, RoleCodes.WarehouseStaff, RoleCodes.Leader],
            [PurchaseRequestApprove] = [RoleCodes.Admin, RoleCodes.Pm, RoleCodes.Gps],

            // Nhận hàng là việc của nhân viên kho, cùng nhóm với lấy hàng.
            [Receiving] = [RoleCodes.Admin, RoleCodes.WarehouseStaff, RoleCodes.Gps],

            // Đối soát là việc của kế toán. PM đọc được vì bước cuối là PM tải
            // file lên SAP, nên họ cần nhìn thấy số trước khi xuất.
            [SapRead]   = [RoleCodes.Admin, RoleCodes.Accounting, RoleCodes.Pm],
            [SapWrite]  = [RoleCodes.Admin, RoleCodes.Accounting],
            [SapAdjust] = [RoleCodes.Admin, RoleCodes.Accounting],

            // Đóng kỳ tách riêng khỏi SapWrite: nạp file sai còn nạp lại được,
            // còn đóng kỳ thì chặn mọi giao dịch của cả tháng và không có nút
            // mở lại trong demo này.
            [SapClose]  = [RoleCodes.Admin, RoleCodes.Accounting],

            [IqcView] = [RoleCodes.Admin, RoleCodes.Gps, RoleCodes.WarehouseStaff, RoleCodes.Accounting, RoleCodes.Pm],
            [IqcInspect] = [RoleCodes.Admin, RoleCodes.Gps, RoleCodes.WarehouseStaff],
            [PutAwayView] = [RoleCodes.Admin, RoleCodes.Gps, RoleCodes.WarehouseStaff, RoleCodes.Accounting, RoleCodes.Pm],
            [PutAwayOperate] = [RoleCodes.Admin, RoleCodes.Gps, RoleCodes.WarehouseStaff],
            [VendorReturnsView] = [RoleCodes.Admin, RoleCodes.Gps, RoleCodes.WarehouseStaff, RoleCodes.Accounting, RoleCodes.Pm],
            [VendorReturnsCreate] = [RoleCodes.Admin, RoleCodes.Gps, RoleCodes.WarehouseStaff],
            [VendorReturnsApprove] = [RoleCodes.Admin, RoleCodes.Gps],
            [VendorReturnsDispatch] = [RoleCodes.Admin, RoleCodes.Gps, RoleCodes.WarehouseStaff],
            [StocktakeView] = [RoleCodes.Admin, RoleCodes.Gps, RoleCodes.WarehouseStaff, RoleCodes.Accounting, RoleCodes.Pm],
            [StocktakeCount] = [RoleCodes.Admin, RoleCodes.Gps, RoleCodes.WarehouseStaff],
            [StocktakeApprove] = [RoleCodes.Admin, RoleCodes.Gps, RoleCodes.Accounting]
        };

    /// <summary>
    /// Ánh xạ Policy trên Controller -> danh sách Permission.Code động trong DB (bất kỳ quyền nào khớp đều hợp lệ).
    /// Cho phép Admin chỉnh sửa trực tiếp từng Menu &amp; Nút bấm của mỗi Role mà không cần sửa code.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string[]> PolicyPermissions =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            [MasterDataRead]         = ["Materials.View", "Categories.View", "Uoms.View", "Suppliers.View", "Warehouses.View", "Departments.View", "ShortageReasons.View"],
            [MasterDataWrite]        = ["Departments.Create", "Departments.Update"],
            [MaterialsCreate]        = ["Materials.Create"],
            [MaterialsUpdate]        = ["Materials.Update"],
            [MaterialsImport]        = ["Materials.Import"],
            [ApprovalMatrixRead]     = ["ApprovalMatrix.View"],
            [ApprovalMatrixWrite]    = ["ApprovalMatrix.Create", "ApprovalMatrix.Update", "ApprovalMatrix.Delete"],
            [AuditRead]              = ["AuditLogs.View"],
            [UserManage]             = ["Users.View", "Users.Create", "Users.Update", "Roles.View", "Roles.Create", "Roles.Update"],
            [UserRead]               = ["Users.View"],
            [UserCreate]             = ["Users.Create"],
            [UserUpdate]             = ["Users.Update"],

            [BudgetRead]             = ["Budgets.View"],
            [BudgetAdjust]           = ["Budgets.Adjust"],

            [RequestCreate]          = ["IssueRequests.Create"],
            [InboundRequestCreate]   = ["InboundRequests.Create"],
            [RequestRead]            = ["IssueRequests.View", "InboundRequests.View"],

            [ApproveLeader]          = ["Approvals.Leader"],
            [ApproveGps]             = ["Approvals.GPS"],

            [EmailRead]              = ["Emails.View"],
            [EmailManage]            = ["Emails.Manage"],

            [InventoryRead]          = ["Inventory.View"],
            [StockMovementRead]      = ["OutboundStock.View", "InboundStock.View"],

            [Picking]                = ["Picking.Operate"],
            [PickingForceRelease]    = ["Picking.ForceRelease"],

            [PurchaseOrderRead]      = ["PurchaseOrders.View", "PurchaseRequests.View", "PoMonth.View", "GoodsReceipts.View"],
            [PurchaseOrderWrite]     = ["PurchaseOrders.Create"],
            [PurchaseRequestCreate]  = ["PurchaseRequests.Create", "PoMonth.Create"],
            [PurchaseRequestApprove] = ["PurchaseRequests.Approve", "PoMonth.Approve"],
            [Receiving]              = ["PoReceiving.Operate", "InboundRequests.Operate"],

            [SapRead]                = ["Sap.View"],
            [SapWrite]               = ["Sap.Write"],
            [SapAdjust]              = ["Sap.Adjust"],
            [SapClose]               = ["Sap.Close"],

            [IqcView]                = ["Iqc.View", "Menu.Iqc", "Iqc.Inspect"],
            [IqcInspect]             = ["Iqc.Inspect"],
            [PutAwayView]            = ["PutAway.View", "Menu.PutAway", "PutAway.Operate"],
            [PutAwayOperate]         = ["PutAway.Operate"],
            [VendorReturnsView]      = ["VendorReturns.View", "Menu.VendorReturns", "VendorReturns.Create"],
            [VendorReturnsCreate]    = ["VendorReturns.Create"],
            [VendorReturnsApprove]   = ["VendorReturns.Approve"],
            [VendorReturnsDispatch]  = ["VendorReturns.Dispatch"],
            [StocktakeView]          = ["Stocktake.View", "Menu.Stocktake"],
            [StocktakeCount]         = ["Stocktake.Count"],
            [StocktakeApprove]       = ["Stocktake.Approve"],
        };
}
