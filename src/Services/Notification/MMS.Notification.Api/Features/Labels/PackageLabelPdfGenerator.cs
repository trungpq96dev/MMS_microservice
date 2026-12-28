using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace MMS.Notification.Features.Labels;

/// <summary>
/// Tạo file PDF khổ A4 chứa toàn bộ tem QR chi tiết từng kiện hàng (2 cột/trang)
/// để đính kèm email gửi nhà cung cấp hoặc tải xuống in dán lên từng thùng.
/// </summary>
public sealed class PackageLabelPdfGenerator : IPackageLabelPdfGenerator
{
    static PackageLabelPdfGenerator()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    private readonly IQrCodeGenerator _qr;

    public PackageLabelPdfGenerator(IQrCodeGenerator qr) => _qr = qr;

    public byte[] Generate(PackageLabelDocument doc)
    {
        var docQrBytes = _qr.CreatePng(doc.DocumentNumber, pixelsPerModule: 6);
        var labelQrs = doc.Labels
            .Select(l => (Card: l, Qr: _qr.CreatePng(l.PackageNumber, pixelsPerModule: 6)))
            .ToList();

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(12, Unit.Millimetre);
                page.DefaultTextStyle(x => x.FontSize(9).FontColor("#0F172A"));

                page.Header().PaddingBottom(8).Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(left =>
                        {
                            left.Item().Text("MATERIAL MANAGEMENT SYSTEM")
                                .FontSize(8).Bold().FontColor("#475569").LetterSpacing(0.08f);
                            left.Item().PaddingTop(2).Text($"Package QR Labels — {doc.DocumentType}")
                                .FontSize(15).Bold().FontColor("#0F172A");
                            left.Item().PaddingTop(2).Text(doc.DocumentNumber)
                                .FontSize(12).Bold().FontColor("#1D4ED8");

                            left.Item().PaddingTop(4).Text(text =>
                            {
                                text.Span("Supplier: ").Bold().FontColor("#475569");
                                text.Span(FormatSupplier(doc.SupplierName, doc.SupplierCode));
                                text.Span("   |   Deliver to: ").Bold().FontColor("#475569");
                                text.Span(FormatWarehouse(doc.WarehouseLabel, doc.BinCode));
                            });

                            left.Item().PaddingTop(2).Text(text =>
                            {
                                if (doc.OrderDate is { } od)
                                {
                                    text.Span("Order date: ").Bold().FontColor("#475569");
                                    text.Span(od.ToString("dd/MM/yyyy"));
                                    text.Span("   |   ");
                                }

                                if (doc.ExpectedDate is { } ed)
                                {
                                    text.Span("Expected delivery: ").Bold().FontColor("#475569");
                                    text.Span(ed.ToString("dd/MM/yyyy"));
                                    text.Span("   |   ");
                                }

                                text.Span("Total cartons: ").Bold().FontColor("#475569");
                                text.Span(doc.Labels.Count.ToString());
                            });
                        });

                        row.ConstantItem(68).AlignRight().Column(right =>
                        {
                            right.Item().Width(58).Height(58).Image(docQrBytes);
                            right.Item().PaddingTop(2).AlignCenter()
                                .Text("Document QR").FontSize(7).FontColor("#475569");
                        });
                    });

                    col.Item().PaddingTop(6).LineHorizontal(1.2f).LineColor("#0F172A");
                });

                page.Content().PaddingTop(6).Table(table =>
                {
                    table.ColumnsDefinition(columns =>
                    {
                        columns.RelativeColumn();
                        columns.ConstantColumn(8, Unit.Millimetre);
                        columns.RelativeColumn();
                    });

                    for (var i = 0; i < labelQrs.Count; i += 2)
                    {
                        var left = labelQrs[i];
                        var hasRight = i + 1 < labelQrs.Count;

                        table.Cell().PaddingBottom(6, Unit.Millimetre).Element(c => RenderCard(c, doc, left.Card, left.Qr));
                        table.Cell().PaddingBottom(6, Unit.Millimetre);

                        if (hasRight)
                        {
                            var right = labelQrs[i + 1];
                            table.Cell().PaddingBottom(6, Unit.Millimetre).Element(c => RenderCard(c, doc, right.Card, right.Qr));
                        }
                        else
                        {
                            table.Cell().PaddingBottom(6, Unit.Millimetre);
                        }
                    }
                });

                page.Footer().PaddingTop(4).Row(row =>
                {
                    row.RelativeItem()
                        .Text("Attach one label per carton. Warehouse staff scan these exact QR codes at receiving.")
                        .FontSize(7.5f).FontColor("#64748B");
                    row.ConstantItem(80).AlignRight().Text(text =>
                    {
                        text.DefaultTextStyle(s => s.FontSize(7.5f).FontColor("#64748B"));
                        text.Span("Page ");
                        text.CurrentPageNumber();
                        text.Span(" / ");
                        text.TotalPages();
                    });
                });
            });
        }).GeneratePdf();
    }

    private static void RenderCard(IContainer container, PackageLabelDocument doc, PackageLabelCard card, byte[] qrBytes)
    {
        container
            .ShowEntire()
            .Border(1)
            .BorderColor("#64748B")
            .Background("#FFFFFF")
            .Padding(8)
            .Column(col =>
            {
                // Header strip: PackageNumber + Carton X/Y (or Loose)
                col.Item().PaddingBottom(5).Row(head =>
                {
                    head.RelativeItem().Text(card.PackageNumber)
                        .FontSize(10).Bold().FontColor("#0F172A");
                    head.ConstantItem(64).AlignRight()
                        .Background(card.IsLoose ? "#FEF3C7" : "#E2E8F0").PaddingVertical(2).PaddingHorizontal(5)
                        .AlignCenter()
                        .Text(card.IsLoose ? "Loose" : $"Carton {card.CartonIndex}/{card.CartonTotal}")
                        .FontSize(7.5f).Bold().FontColor(card.IsLoose ? "#B45309" : "#1E293B");
                });

                col.Item().LineHorizontal(0.5f).LineColor("#CBD5E1");

                // Body: QR left + details right
                col.Item().PaddingTop(6).Row(body =>
                {
                    body.ConstantItem(78).PaddingRight(8).AlignMiddle().Column(qrCol =>
                    {
                        qrCol.Item().Width(70).Height(70).Image(qrBytes);
                    });

                    body.RelativeItem().Column(info =>
                    {
                        info.Item().Row(partRow =>
                        {
                            partRow.AutoItem()
                                .Background("#1E293B").PaddingVertical(2).PaddingHorizontal(5)
                                .Text(card.MaterialCode).FontSize(8.5f).Bold().FontColor("#FFFFFF");
                        });

                        info.Item().PaddingTop(3).Text(card.MaterialName)
                            .FontSize(9).Bold().FontColor("#0F172A").ClampLines(2);

                        info.Item().PaddingTop(4).Text(text =>
                        {
                            text.Span("Qty: ").Bold().FontColor("#475569");
                            var qtyText = card.PackSize > 0 && card.PackSize != card.Quantity
                                ? $"{card.Quantity:0.##} / {card.PackSize:0.##}"
                                : $"{card.Quantity:0.##}";
                            text.Span($"{qtyText} {card.UomCode}").FontSize(10).Bold().FontColor("#1D4ED8");
                        });

                        info.Item().PaddingTop(2).Text(text =>
                        {
                            text.Span("Doc: ").Bold().FontColor("#64748B").FontSize(7.5f);
                            text.Span(doc.DocumentNumber).FontSize(7.5f);
                        });

                        if (!string.IsNullOrWhiteSpace(doc.SupplierName))
                        {
                            info.Item().Text(text =>
                            {
                                text.Span("Supplier: ").Bold().FontColor("#64748B").FontSize(7.5f);
                                text.Span(doc.SupplierName).FontSize(7.5f);
                            });
                        }

                        var wh = string.IsNullOrWhiteSpace(card.WarehouseCode) ? doc.WarehouseLabel : card.WarehouseCode;
                        var bin = string.IsNullOrWhiteSpace(card.BinCode) ? doc.BinCode : card.BinCode;
                        info.Item().Text(text =>
                        {
                            text.Span("Dest: ").Bold().FontColor("#64748B").FontSize(7.5f);
                            text.Span(string.IsNullOrWhiteSpace(bin) ? wh : $"{wh} · Bin {bin}").FontSize(7.5f);
                        });

                        if (doc.ExpectedDate is { } ed)
                        {
                            info.Item().Text(text =>
                            {
                                text.Span("Expected: ").Bold().FontColor("#64748B").FontSize(7.5f);
                                text.Span(ed.ToString("dd/MM/yyyy")).FontSize(7.5f);
                            });
                        }
                    });
                });
            });
    }

    public byte[] GenerateVoucher(DocumentVoucherPdfModel v)
    {
        var docQrBytes = _qr.CreatePng(v.DocumentNumber, pixelsPerModule: 6);

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(14, Unit.Millimetre);
                page.DefaultTextStyle(x => x.FontSize(9).FontColor("#0F172A"));

                page.Header().PaddingBottom(8).Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(left =>
                        {
                            left.Item().Text("MATERIAL MANAGEMENT SYSTEM")
                                .FontSize(8.5f).Bold().FontColor("#475569").LetterSpacing(0.08f);
                            left.Item().PaddingTop(2).Text(v.DocumentType)
                                .FontSize(18).Bold().FontColor("#0F172A");
                            left.Item().PaddingTop(2).Text(v.DocumentNumber)
                                .FontSize(13).Bold().FontColor("#1D4ED8");
                            left.Item().PaddingTop(2).Text($"Status: {v.StatusLabel}")
                                .FontSize(9).FontColor("#334155");
                        });

                        row.ConstantItem(84).AlignRight().Column(right =>
                        {
                            right.Item().AlignCenter().Width(70).Height(70).Image(docQrBytes);
                            right.Item().PaddingTop(2).AlignCenter()
                                .Text(v.DocumentNumber).FontSize(7.5f).Bold().FontColor("#0F172A");
                            right.Item().AlignCenter()
                                .Text("Request QR · attach to slip").FontSize(6.5f).FontColor("#64748B");
                        });
                    });

                    col.Item().PaddingTop(8).LineHorizontal(1.4f).LineColor("#0F172A");
                });

                page.Content().PaddingTop(4).Column(col =>
                {
                    // Metadata 3-column grid
                    col.Item().PaddingBottom(10).Table(meta =>
                    {
                        meta.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn();
                            c.RelativeColumn();
                            c.RelativeColumn();
                        });

                        void MetaCell(string label, string? val) =>
                            meta.Cell().PaddingBottom(4).PaddingRight(6).Text(t =>
                            {
                                t.Span($"{label}: ").FontColor("#475569").FontSize(8.5f);
                                t.Span(string.IsNullOrWhiteSpace(val) ? "—" : val).Bold().FontSize(8.5f);
                            });

                        MetaCell("Supplier", FormatSupplier(v.SupplierName, v.SupplierCode));
                        MetaCell("Supplier email", v.SupplierEmail);
                        MetaCell("Reference PO", v.ReferencePoNumber);

                        MetaCell("Deliver to", FormatWarehouse(v.WarehouseLabel, v.BinCode));
                        MetaCell("Expected date", v.ExpectedDate?.ToString("dd/MM/yyyy"));
                        MetaCell("Requested by", v.RequestedBy);

                        MetaCell("Created", v.CreatedAt?.ToString("dd/MM/yyyy HH:mm"));
                        MetaCell("Sent to supplier", v.SentAt?.ToString("dd/MM/yyyy HH:mm"));
                        MetaCell("Total Qty", $"{v.TotalQuantity:N0}");
                    });

                    if (!string.IsNullOrWhiteSpace(v.Notes))
                    {
                        col.Item().PaddingBottom(8).Text(t =>
                        {
                            t.Span("Purpose / Notes: ").FontColor("#475569").FontSize(8.5f);
                            t.Span(v.Notes).Bold().FontSize(8.5f);
                        });
                    }

                    // Material table
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(20);  // #
                            c.ConstantColumn(52);  // Code
                            c.RelativeColumn(2.4f); // Name
                            c.ConstantColumn(32);  // UoM
                            c.ConstantColumn(56);  // Wh/Bin
                            c.ConstantColumn(44);  // Req
                            c.ConstantColumn(40);  // Recv
                            c.ConstantColumn(52);  // Unit cost
                            c.ConstantColumn(58);  // Amount
                            c.ConstantColumn(54);  // Packages
                        });

                        static IContainer HeaderCell(IContainer cell) =>
                            cell.Border(0.6f).BorderColor("#334155").Background("#F1F5F9")
                                .PaddingVertical(4).PaddingHorizontal(4);

                        static IContainer DataCell(IContainer cell) =>
                            cell.Border(0.5f).BorderColor("#94A3B8")
                                .PaddingVertical(4).PaddingHorizontal(4);

                        table.Header(h =>
                        {
                            h.Cell().Element(HeaderCell).AlignCenter().Text("#").Bold().FontSize(8);
                            h.Cell().Element(HeaderCell).Text("Material code").Bold().FontSize(8);
                            h.Cell().Element(HeaderCell).Text("Material name").Bold().FontSize(8);
                            h.Cell().Element(HeaderCell).AlignCenter().Text("UoM").Bold().FontSize(8);
                            h.Cell().Element(HeaderCell).Text("Warehouse / bin").Bold().FontSize(8);
                            h.Cell().Element(HeaderCell).AlignRight().Text("Requested").Bold().FontSize(8);
                            h.Cell().Element(HeaderCell).AlignRight().Text("Received").Bold().FontSize(8);
                            h.Cell().Element(HeaderCell).AlignRight().Text("Unit cost").Bold().FontSize(8);
                            h.Cell().Element(HeaderCell).AlignRight().Text("Amount").Bold().FontSize(8);
                            h.Cell().Element(HeaderCell).AlignCenter().Text("Packages").Bold().FontSize(8);
                        });

                        foreach (var l in v.Lines)
                        {
                            table.Cell().Element(DataCell).AlignCenter().Text(l.LineNumber.ToString()).FontSize(8);
                            table.Cell().Element(DataCell).Text(l.MaterialCode).Bold().FontSize(8);
                            table.Cell().Element(DataCell).Text(l.MaterialName).FontSize(8);
                            table.Cell().Element(DataCell).AlignCenter().Text(l.UomCode).FontSize(8);
                            table.Cell().Element(DataCell).Text(l.WarehouseBin).FontSize(7.5f);
                            table.Cell().Element(DataCell).AlignRight().Text($"{l.RequestedQuantity:0.##}").FontSize(8);
                            table.Cell().Element(DataCell).AlignRight().Text($"{l.ReceivedQuantity:0.##}").FontSize(8);
                            table.Cell().Element(DataCell).AlignRight().Text($"{l.UnitCost:N0}").FontSize(8);
                            table.Cell().Element(DataCell).AlignRight().Text($"{l.LineAmount:N0}").FontSize(8);
                            table.Cell().Element(DataCell).AlignCenter().Text(l.PackagesLabel).FontSize(7.5f);
                        }

                        // Total row
                        table.Cell().ColumnSpan(5).Element(HeaderCell).AlignRight().Text("Total").Bold().FontSize(8.5f);
                        table.Cell().Element(HeaderCell).AlignRight().Text($"{v.TotalQuantity:0.##}").Bold().FontSize(8.5f);
                        table.Cell().Element(HeaderCell).AlignRight().Text("0").Bold().FontSize(8.5f);
                        table.Cell().Element(HeaderCell).AlignRight().Text("Total (VND)").Bold().FontSize(8);
                        table.Cell().Element(HeaderCell).AlignRight().Text($"{v.TotalAmount:N0}").Bold().FontSize(8.5f);
                        table.Cell().Element(HeaderCell).Text("");
                    });

                    // Signatures
                    col.Item().PaddingTop(28).Row(sign =>
                    {
                        void SignBox(string title, string? name) =>
                            sign.RelativeItem().PaddingHorizontal(6).Column(sc =>
                            {
                                sc.Item().AlignCenter().Text(title).Bold().FontSize(8.5f);
                                sc.Item().PaddingTop(36).LineHorizontal(0.6f).LineColor("#334155");
                                sc.Item().PaddingTop(3).AlignCenter().Text(name ?? "").FontSize(8).FontColor("#475569");
                            });

                        SignBox("Requested by", v.RequestedBy);
                        SignBox("Supplier / deliverer", v.SupplierName);
                        SignBox("Warehouse (received by)", "");
                        SignBox("GPS / PM", "");
                    });
                });

                page.Footer().PaddingTop(6).Row(row =>
                {
                    row.RelativeItem()
                        .Text("QR codes carry identifiers only; quantities are verified by the server when scanned.")
                        .FontSize(7.5f).FontColor("#64748B");
                    row.ConstantItem(80).AlignRight().Text(text =>
                    {
                        text.DefaultTextStyle(s => s.FontSize(7.5f).FontColor("#64748B"));
                        text.Span("Page ");
                        text.CurrentPageNumber();
                        text.Span(" / ");
                        text.TotalPages();
                    });
                });
            });
        }).GeneratePdf();
    }

    private static string FormatSupplier(string? name, string? code)
    {
        if (string.IsNullOrWhiteSpace(name)) return "—";
        return string.IsNullOrWhiteSpace(code) ? name : $"{name} ({code})";
    }

    private static string FormatWarehouse(string warehouse, string? binCode) =>
        string.IsNullOrWhiteSpace(binCode) ? warehouse : $"{warehouse} · Bin {binCode}";
}
