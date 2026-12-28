namespace MMS.Warehouse.Features.VendorReturns;

/// <summary>
/// Trừ tồn và ghi sổ khi hàng trả rời kho. Dòng có kiện thì trừ đúng lô của kiện; có lô thì trừ lô đó;
/// không có cả hai thì lấy hàng rời theo thứ tự FIFO/FEFO. Hàng còn nằm trong kiện thì phải chỉ rõ kiện:
/// hệ thống không thể đoán thùng nào đã rời kho.
/// </summary>
public sealed class VendorReturnPosting(
    IInventoryRepository inventory, IUnitOfWork uow, ICurrentUser user, IDateTimeProvider clock)
{
    private static readonly string[] Returnable = ["Available", "Quarantine", "Damaged"];

    public async Task PostAsync(VendorReturnDetailDto rtv, CancellationToken ct)
    {
        if (rtv.Lines.Count == 0)
        {
            throw new BusinessRuleException(ErrorCodes.ValidationFailed, "A vendor return without lines cannot be dispatched.");
        }

        // Cùng thứ tự vật tư giữa các phiếu để hai lần xuất song song không khóa chéo nhau.
        foreach (var line in rtv.Lines.OrderBy(l => l.MaterialId).ThenBy(l => l.LineNumber))
        {
            var lotId    = line.LotId;
            var fromPack = line.PackageId is not null;

            if (line.PackageId is { } packageId)
            {
                var package = await TakePackageAsync(rtv.Header, line, packageId, ct);

                // Kiện hỏng ngay lúc nhận chưa từng vào tồn nên không có gì để trừ.
                if (package.LotId is null)
                {
                    continue;
                }

                lotId = package.LotId;
            }

            await PostLineAsync(rtv.Header, line, lotId, fromPack, ct);
        }
    }

    private async Task<PackageRow> TakePackageAsync(
        VendorReturnListItemDto header, VendorReturnLineDto line, int packageId, CancellationToken ct)
    {
        var package = await uow.QueryFirstOrDefaultAsync<PackageRow>(
            "SELECT MaterialId, WarehouseId, LotId, Quantity, Status FROM dbo.Packages WITH (UPDLOCK) WHERE Id = @packageId;",
            new { packageId }, ct) ?? throw new NotFoundException("Package not found.");

        if (package.MaterialId != line.MaterialId || package.WarehouseId != header.WarehouseId
            || !Returnable.Contains(package.Status) || package.Quantity < line.ReturnQuantity
            || (line.LotId is not null && line.LotId != package.LotId))
        {
            throw new ConflictException(
                ErrorCodes.Conflict,
                $"Package {line.PackageNumber} ({package.Status}, {package.Quantity:0.####}) cannot cover this return line.");
        }

        // Trả một phần thì kiện còn lại phần kia, vẫn ở kho.
        await uow.ExecuteAsync(
            """
            UPDATE dbo.Packages
            SET Status    = CASE WHEN Quantity = @ReturnQuantity THEN N'Returned' ELSE Status END,
                Quantity  = CASE WHEN Quantity = @ReturnQuantity THEN Quantity ELSE Quantity - @ReturnQuantity END,
                UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @packageId;
            """, new { packageId, line.ReturnQuantity }, ct);

        return package;
    }

    private async Task PostLineAsync(
        VendorReturnListItemDto header, VendorReturnLineDto line, int? lotId, bool fromPack, CancellationToken ct)
    {
        var takes = new List<(int LotId, decimal Quantity)>();

        if (lotId is not null)
        {
            var stock = (await inventory.GetLotStockForUpdateAsync(line.MaterialId, header.WarehouseId, ct))
                .Where(l => l.LotId == lotId).Sum(l => l.AvailableQuantity);
            if (!fromPack && stock - await PackedAsync(lotId.Value, ct) < line.ReturnQuantity)
            {
                throw NeedsPackage(line);
            }

            takes.Add((lotId.Value, line.ReturnQuantity));
        }
        else
        {
            var left = line.ReturnQuantity;
            foreach (var lot in await inventory.GetLotStockForUpdateAsync(line.MaterialId, header.WarehouseId, ct))
            {
                var take = Math.Min(left, lot.AvailableQuantity - await PackedAsync(lot.LotId, ct));
                if (take <= 0)
                {
                    continue;
                }

                takes.Add((lot.LotId, take));
                if ((left -= take) == 0)
                {
                    break;
                }
            }

            if (left > 0)
            {
                throw NeedsPackage(line);
            }
        }

        foreach (var (id, quantity) in takes)
        {
            var lot = await inventory.GetLotByIdAsync(id, ct);
            if (lot is null || lot.MaterialId != line.MaterialId || lot.WarehouseId != header.WarehouseId
                || await inventory.ConsumeLotAsync(id, quantity, ct) == 0)
            {
                throw Insufficient(line);
            }

            var balance = await inventory.ConsumeBalanceAsync(line.MaterialId, header.WarehouseId, quantity, ct);

            await inventory.InsertLedgerAsync(new InventoryLedgerEntry
            {
                TransactionType = "ReturnToVendor",
                MaterialId      = line.MaterialId,
                WarehouseId     = header.WarehouseId,
                BinId           = lot.BinId,
                LotId           = id,
                QuantityOut     = quantity,
                BalanceAfter    = balance,
                UnitCost        = lot.UnitCost,
                ReferenceType   = "VendorReturn",
                ReferenceId     = header.Id,
                ReferenceNo     = header.ReturnNumber,
                UserId          = user.UserId,
                UserName        = user.UserName,
                Note            = line.Reason ?? header.Reason,
                CreatedAt       = clock.UtcNow
            }, ct);
        }
    }

    /// <summary>Phần của lô đang nằm trong kiện còn ở kho.</summary>
    private Task<decimal> PackedAsync(int lotId, CancellationToken ct) => uow.ExecuteScalarAsync<decimal>(
        "SELECT ISNULL(SUM(Quantity), 0) FROM dbo.Packages WHERE LotId = @lotId AND Status IN @Returnable;",
        new { lotId, Returnable }, ct);

    private static ConflictException NeedsPackage(VendorReturnLineDto line) => new(
        WarehouseErrors.InsufficientStock,
        $"Not enough loose stock of {line.MaterialCode} to return {line.ReturnQuantity:0.####}. "
        + "If the goods are in cartons, specify the package on the return line.");

    private static ConflictException Insufficient(VendorReturnLineDto line) => new(
        WarehouseErrors.InsufficientStock,
        $"Not enough stock of {line.MaterialCode} to return {line.ReturnQuantity:0.####}.");

    private sealed record PackageRow(int MaterialId, int WarehouseId, int? LotId, decimal Quantity, string Status);
}
