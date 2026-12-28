namespace MMS.Requisition.Features.IssueRequests;

/// <summary>
/// Một dòng vật tư của yêu cầu xuất (bảng dbo.IssueRequestDetails, spec 5.2).
/// Các cờ nghiệp vụ là ảnh chụp lúc tạo request: master data đổi về sau không
/// được làm thay đổi cách một request cũ đã được duyệt.
/// </summary>
public sealed class IssueRequestDetail
{
    public int     Id { get; set; }
    public int     IssueRequestId { get; set; }
    public int     LineNumber { get; set; }

    public int     MaterialId { get; set; }
    public string? MaterialCode { get; set; }
    public string? MaterialName { get; set; }
    public string? UomCode { get; set; }

    public int     WarehouseId { get; set; }
    public string? WarehouseCode { get; set; }

    public decimal RequestedQuantity { get; set; }
    public decimal IssuedQuantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal TotalAmount { get; set; }
    public DateOnly? RequiredDate { get; set; }

    public bool    BudgetRequired { get; set; }
    public bool    PackingRequired { get; set; }
    public bool    FifoRequired { get; set; }
    public decimal MasterMaterialSize { get; set; }

    public string? Note { get; set; }

    /// <summary>
    /// Lý do thiếu hàng đã chọn cho dòng này (master dbo.ShortageReasons).
    /// Có giá trị nghĩa là người lấy hàng đã giải thích phần thiếu, phiếu chốt
    /// được dù chưa lấy đủ.
    /// </summary>
    public int? ShortageReasonId { get; set; }

    public DateTime  CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public byte[]    RowVersion { get; set; } = [];

    /// <summary>Số lượng còn phải xuất.</summary>
    public decimal RemainingQuantity => RequestedQuantity - IssuedQuantity;
}
