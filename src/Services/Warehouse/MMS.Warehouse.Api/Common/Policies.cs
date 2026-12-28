namespace MMS.Warehouse.Common;

/// <summary>
/// Policy Warehouse dùng, và quyền trong DB mở được từng policy: có một quyền trong
/// danh sách là đủ. Admin đổi quyền của role trên màn Roles, không sửa code.
/// </summary>
public static class Policies
{
    public const string MasterDataRead        = "MasterData.Read";
    public const string RequestRead           = "Request.Read";
    /// <summary>Xem tồn kho, lô và sổ cái kho.</summary>
    public const string InventoryRead         = "Inventory.Read";
    /// <summary>Xem Stock nhập kho và Stock xuất kho chuyên biệt.</summary>
    public const string StockMovementRead     = "Inventory.StockMovementRead";
    /// <summary>Lấy hàng trên tablet: nhận yêu cầu, quét, hoàn tất.</summary>
    public const string Picking               = "Picking";
    /// <summary>Cưỡng chế thu hồi phiên lấy hàng của người khác (OQ-06).</summary>
    public const string PickingForceRelease   = "Picking.ForceRelease";
    /// <summary>Xem đơn mua và lịch sử nhận hàng.</summary>
    public const string PurchaseOrderRead     = "PurchaseOrder.Read";
    /// <summary>Quét kiện và xác nhận nhận hàng vào kho.</summary>
    public const string Receiving             = "Receiving";
    /// <summary>Xem kỳ kế toán, lô nạp SAP và kết quả đối chiếu.</summary>
    public const string SapRead               = "Sap.Read";
    /// <summary>Nạp file, chạy đối chiếu, mở kỳ.</summary>
    public const string SapWrite              = "Sap.Write";
    /// <summary>Điều chỉnh của kế toán, kể cả cấp thêm ngân sách.</summary>
    public const string SapAdjust             = "Sap.Adjust";
    /// <summary>Đóng kỳ kế toán. Tách riêng vì đóng rồi là chặn sửa giao dịch.</summary>
    public const string SapClose              = "Sap.Close";
    public const string IqcView               = "Iqc.View";
    public const string IqcInspect            = "Iqc.Inspect";
    public const string PutAwayView           = "PutAway.View";
    public const string PutAwayOperate        = "PutAway.Operate";
    public const string VendorReturnsView     = "VendorReturns.View";
    public const string VendorReturnsCreate   = "VendorReturns.Create";
    public const string VendorReturnsApprove  = "VendorReturns.Approve";
    public const string VendorReturnsDispatch = "VendorReturns.Dispatch";
    public const string StocktakeView         = "Stocktake.View";
    public const string StocktakeCount        = "Stocktake.Count";
    public const string StocktakeApprove      = "Stocktake.Approve";

    public static readonly PolicyPermissionMap Permissions = new(
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            [MasterDataRead]        = ["Materials.View", "Categories.View", "Uoms.View", "Suppliers.View", "Warehouses.View", "Departments.View", "ShortageReasons.View"],
            [RequestRead]           = ["IssueRequests.View", "InboundRequests.View"],
            [InventoryRead]         = ["Inventory.View"],
            [StockMovementRead]     = ["OutboundStock.View", "InboundStock.View"],
            [Picking]               = ["Picking.Operate"],
            [PickingForceRelease]   = ["Picking.ForceRelease"],
            [PurchaseOrderRead]     = ["PurchaseOrders.View", "PurchaseRequests.View", "PoMonth.View", "GoodsReceipts.View"],
            [Receiving]             = ["PoReceiving.Operate", "InboundRequests.Operate"],
            [SapRead]               = ["Sap.View"],
            [SapWrite]              = ["Sap.Write"],
            [SapAdjust]             = ["Sap.Adjust"],
            [SapClose]              = ["Sap.Close"],
            [IqcView]               = ["Iqc.View", "Menu.Iqc", "Iqc.Inspect"],
            [IqcInspect]            = ["Iqc.Inspect"],
            [PutAwayView]           = ["PutAway.View", "Menu.PutAway", "PutAway.Operate"],
            [PutAwayOperate]        = ["PutAway.Operate"],
            [VendorReturnsView]     = ["VendorReturns.View", "Menu.VendorReturns", "VendorReturns.Create"],
            [VendorReturnsCreate]   = ["VendorReturns.Create"],
            [VendorReturnsApprove]  = ["VendorReturns.Approve"],
            [VendorReturnsDispatch] = ["VendorReturns.Dispatch"],
            [StocktakeView]         = ["Stocktake.View", "Menu.Stocktake"],
            [StocktakeCount]        = ["Stocktake.Count"],
            [StocktakeApprove]      = ["Stocktake.Approve"],
        });
}
