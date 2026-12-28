namespace MMS.Notification.Features.Labels;

/// <summary>Đính kèm thư gửi NCC: phiếu tổng (PDF), bộ tem QR (PDF) và ảnh QR nhúng trong thân thư.</summary>
public sealed class QrLabelAttachmentProvider(
    IEmailNotificationRepository emails, IQrCodeGenerator qr, IPackageLabelPdfGenerator pdf) : IEmailAttachmentProvider
{
    private const int MaxLabels = 200;

    public async Task<IReadOnlyList<EmailAttachment>> GetAttachmentsAsync(EmailNotification notification, CancellationToken ct = default)
    {
        if (await emails.GetDocumentAsync(notification.Id, ct) is not { } doc)
        {
            return [];
        }

        var cards     = BuildCards(doc).Take(MaxLabels).ToList();
        var warehouse = string.IsNullOrWhiteSpace(doc.WarehouseName) ? doc.WarehouseCode ?? "" : $"{doc.WarehouseCode} — {doc.WarehouseName}";

        var result = new List<EmailAttachment>
        {
            new($"{doc.Number}-Document.pdf", "application/pdf", pdf.GenerateVoucher(BuildVoucher(doc, warehouse)),
                Caption: $"{doc.Number} — {doc.DocumentType} Document"),
            new($"{doc.Number}-Labels.pdf", "application/pdf", pdf.Generate(new PackageLabelDocument(
                    doc.DocumentType, doc.Number, doc.SupplierName, doc.SupplierCode, warehouse, doc.BinCode,
                    doc.OrderDate, doc.ExpectedDate, cards)),
                Caption: $"{doc.Number} — {cards.Count} QR label(s)")
        };

        result.AddRange(cards.Select(card => new EmailAttachment(
            $"{card.PackageNumber}.png", "image/png", qr.CreatePng(card.PackageNumber, pixelsPerModule: 6),
            ContentId: $"qr-{card.PackageNumber.ToLowerInvariant()}@mms", Caption: Caption(card, warehouse))));

        return result;
    }

    /// <summary>Mỗi kiện một tem; vật tư không chia kiện một tem hàng lẻ.</summary>
    private static IEnumerable<PackageLabelCard> BuildCards(SupplierDocument doc)
    {
        var lines = doc.Lines.ToDictionary(l => l.MaterialId);

        foreach (var group in doc.Packages.OrderBy(p => p.PackageNumber, StringComparer.OrdinalIgnoreCase).GroupBy(p => p.MaterialId))
        {
            var line  = lines[group.Key];
            var total = group.Count();
            var index = 0;

            foreach (var p in group)
            {
                yield return new PackageLabelCard(
                    p.PackageNumber, line.MaterialCode, line.MaterialName, p.Quantity,
                    line.PackSize > 0 ? line.PackSize : p.Quantity, line.UomCode, ++index, total,
                    p.WarehouseCode ?? doc.WarehouseCode, p.BinCode ?? doc.BinCode);
            }
        }

        var packed = doc.Packages.Select(p => p.MaterialId).ToHashSet();

        foreach (var l in doc.Lines.Where(l => !packed.Contains(l.MaterialId)).OrderBy(l => l.LineNumber))
        {
            yield return new PackageLabelCard(
                $"{doc.Number}-L{l.LineNumber:D2}", l.MaterialCode, l.MaterialName, l.Quantity, 0, l.UomCode, 1, 1,
                l.WarehouseCode ?? doc.WarehouseCode, l.BinCode ?? doc.BinCode, IsLoose: true);
        }
    }

    private static DocumentVoucherPdfModel BuildVoucher(SupplierDocument doc, string warehouse) => new(
        doc.DocumentType, doc.Number, "Sent", doc.SupplierName, doc.SupplierCode, doc.SupplierEmail, doc.ReferencePoNumber,
        warehouse, doc.BinCode, doc.ExpectedDate, doc.RequestedBy, doc.CreatedAt, doc.SentAt, doc.Notes,
        doc.Lines.Sum(l => l.Quantity), doc.TotalAmount,
        [.. doc.Lines.OrderBy(l => l.LineNumber).Select(l => new DocumentVoucherLine(
            l.LineNumber, l.MaterialCode, l.MaterialName, l.UomCode,
            string.IsNullOrWhiteSpace(l.BinCode ?? doc.BinCode)
                ? l.WarehouseCode ?? doc.WarehouseCode ?? "—"
                : $"{l.WarehouseCode ?? doc.WarehouseCode} · {l.BinCode ?? doc.BinCode}",
            l.Quantity, 0, l.UnitPrice, l.LineAmount,
            l.PackingRequired && l.PackSize > 0 ? $"{Math.Ceiling(l.Quantity / l.PackSize):0} pkg(s) (×{l.PackSize:0.##})" : "Loose item"))]);

    private static string Caption(PackageLabelCard c, string warehouse)
    {
        var quantity = c.IsLoose
            ? $"{c.Quantity:0.##} {c.UomCode} (Loose)"
            : c.PackSize != c.Quantity ? $"{c.Quantity:0.##}/{c.PackSize:0.##} {c.UomCode}" : $"{c.Quantity:0.##} {c.UomCode}";
        var place = (c.WarehouseCode ?? warehouse) + (string.IsNullOrWhiteSpace(c.BinCode) ? "" : $" · Bin {c.BinCode}");

        return $"{c.MaterialCode} — {c.MaterialName} | {(c.IsLoose ? "Loose item" : $"Carton {c.CartonIndex}/{c.CartonTotal}")} | Qty {quantity} | {place}";
    }
}
