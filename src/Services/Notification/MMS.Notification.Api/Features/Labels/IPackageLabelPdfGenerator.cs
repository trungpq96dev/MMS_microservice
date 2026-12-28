namespace MMS.Notification.Features.Labels;

/// <summary>Thông tin một tem nhãn kiện hàng chi tiết để in PDF / đính kèm email NCC.</summary>
public sealed record PackageLabelCard(
    string PackageNumber,
    string MaterialCode,
    string MaterialName,
    decimal Quantity,
    decimal PackSize,
    string UomCode,
    int CartonIndex,
    int CartonTotal,
    string? WarehouseCode,
    string? BinCode,
    bool IsLoose = false);

/// <summary>Toàn bộ dữ liệu cho một bộ tem nhãn PDF của PO hoặc Inbound Request.</summary>
public sealed record PackageLabelDocument(
    string DocumentType,
    string DocumentNumber,
    string? SupplierName,
    string? SupplierCode,
    string WarehouseLabel,
    string? BinCode,
    DateOnly? OrderDate,
    DateOnly? ExpectedDate,
    IReadOnlyList<PackageLabelCard> Labels);

/// <summary>Một dòng vật tư trong file PDF phiếu tổng (Inbound Request / PO).</summary>
public sealed record DocumentVoucherLine(
    int LineNumber,
    string MaterialCode,
    string MaterialName,
    string UomCode,
    string WarehouseBin,
    decimal RequestedQuantity,
    decimal ReceivedQuantity,
    decimal UnitCost,
    decimal LineAmount,
    string PackagesLabel);

/// <summary>Dữ liệu sinh file PDF phiếu tổng khổ A4 (giống mẫu in chuẩn).</summary>
public sealed record DocumentVoucherPdfModel(
    string DocumentType,
    string DocumentNumber,
    string StatusLabel,
    string? SupplierName,
    string? SupplierCode,
    string? SupplierEmail,
    string? ReferencePoNumber,
    string WarehouseLabel,
    string? BinCode,
    DateOnly? ExpectedDate,
    string? RequestedBy,
    DateTime? CreatedAt,
    DateTime? SentAt,
    string? Notes,
    decimal TotalQuantity,
    decimal TotalAmount,
    IReadOnlyList<DocumentVoucherLine> Lines);

/// <summary>Sinh file PDF tem QR từng kiện và file PDF phiếu tổng gửi NCC.</summary>
public interface IPackageLabelPdfGenerator
{
    byte[] Generate(PackageLabelDocument document);

    byte[] GenerateVoucher(DocumentVoucherPdfModel voucher);
}
