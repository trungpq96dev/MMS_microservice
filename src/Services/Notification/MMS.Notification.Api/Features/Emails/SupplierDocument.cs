namespace MMS.Notification.Features.Emails;

public sealed record SupplierDocumentLine(
    int LineNumber, int MaterialId, string MaterialCode, string MaterialName, string UomCode,
    string? WarehouseCode, string? BinCode, decimal Quantity, decimal UnitPrice, decimal LineAmount,
    bool PackingRequired, decimal PackSize);

public sealed record SupplierDocumentPackage(
    string PackageNumber, int MaterialId, decimal Quantity, string? WarehouseCode, string? BinCode);

/// <summary>
/// Đơn mua hoặc phiếu nhập gửi NCC, đã điền đủ tên gọi. Lưu cùng email để lúc
/// gửi (kể cả thử lại nhiều giờ sau) vẫn dựng được đúng tem QR đính kèm.
/// </summary>
public sealed record SupplierDocument(
    string DocumentType, int Id, string Number, string? SupplierName, string? SupplierCode, string? SupplierEmail,
    string? ReferencePoNumber, string? WarehouseCode, string? WarehouseName, string? BinCode,
    DateOnly OrderDate, DateOnly? ExpectedDate, string? RequestedBy, DateTime CreatedAt, DateTime SentAt, string? Notes,
    decimal TotalAmount, IReadOnlyList<SupplierDocumentLine> Lines, IReadOnlyList<SupplierDocumentPackage> Packages);

public sealed class IssueRequestInfo
{
    public required IssueRequestNotice Notice { get; init; }
    public string? RequesterFullName { get; init; }
    public string? DepartmentName { get; init; }
    public string? WarehouseCode { get; init; }
    public string? WarehouseName { get; init; }
    public required IReadOnlyList<IssueRequestInfoLine> Lines { get; init; }
}

public sealed record IssueRequestInfoLine(
    string? MaterialCode, string? MaterialName, string? UomCode, decimal RequestedQuantity, decimal UnitPrice, decimal TotalAmount);

public sealed class NotificationRecipient
{
    public int    UserId   { get; init; }
    public string FullName { get; init; } = "";
    public string Email    { get; init; } = "";
}
