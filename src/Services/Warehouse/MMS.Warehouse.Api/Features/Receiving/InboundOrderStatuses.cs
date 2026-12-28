namespace MMS.Warehouse.Features.Receiving;

/// <summary>Trạng thái phiếu nhập mà kho cần biết. Vòng đời đầy đủ nằm ở Procurement.</summary>
public static class InboundOrderStatuses
{
    public const string Draft     = "Draft";
    public const string Cancelled = "Cancelled";
}
