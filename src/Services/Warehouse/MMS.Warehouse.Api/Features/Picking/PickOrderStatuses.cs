namespace MMS.Warehouse.Features.Picking;

/// <summary>Trạng thái duyệt mà kho cần biết. Vòng duyệt đầy đủ nằm ở Requisition.</summary>
public static class PickOrderApproval
{
    public const string Draft       = "Draft";
    public const string GpsApproved = "GPSApproved";
}

/// <summary>Trạng thái lấy hàng, tách khỏi phê duyệt theo gợi ý ở spec 5.3.</summary>
public static class PickOrderFulfillment
{
    public const string NotStarted      = "NotStarted";
    public const string Picking         = "Picking";
    public const string PartiallyIssued = "PartiallyIssued";
    public const string Completed       = "Completed";
}
