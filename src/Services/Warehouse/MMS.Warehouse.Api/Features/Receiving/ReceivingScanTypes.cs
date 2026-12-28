namespace MMS.Warehouse.Features.Receiving;

/// <summary>Loại thao tác khi nhận hàng, giống cách picking phân loại.</summary>
public static class ReceivingScanTypes
{
    /// <summary>Quét một kiện đã sinh QR từ lúc tạo PO.</summary>
    public const string Package = "Package";

    /// <summary>Nhập số lượng lẻ cho vật tư không bắt buộc chia kiện.</summary>
    public const string Loose = "Loose";
}
