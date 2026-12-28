namespace MMS.Warehouse.Features.Inventory;

/// <summary>Tồn khả dụng của một lô, đủ để quyết định FIFO.</summary>
/// <param name="LotId">Khóa lô.</param>
/// <param name="LotNumber">Mã lô, để báo lỗi cho người dùng đọc được.</param>
/// <param name="ReceiptDate">Ngày nhận — thứ tự FIFO.</param>
/// <param name="AvailableQuantity">Số còn lấy được.</param>
/// <param name="UnitCost">Giá vốn, đi theo từng lô.</param>
public readonly record struct LotStock(
    int LotId,
    string LotNumber,
    DateOnly ReceiptDate,
    decimal AvailableQuantity,
    decimal UnitCost,
    DateOnly? ExpiryDate = null,
    string PickingStrategy = "FIFO");

/// <summary>Một phần của số lượng cần lấy, gán vào một lô cụ thể.</summary>
public readonly record struct LotAllocation(
    int LotId,
    string LotNumber,
    decimal Quantity,
    decimal UnitCost);

/// <summary>
/// Phân bổ số lượng cần xuất vào các lô theo FIFO hoặc FEFO (spec 7.5).
///
/// Thuần tính toán: không chạm database, không biết giờ hệ thống.
/// </summary>
public static class FifoAllocator
{
    /// <summary>
    /// Thứ tự phân bổ:
    /// - FIFO: ngày nhận cũ trước; cùng ngày thì Id nhỏ hơn trước.
    /// - FEFO: lô sắp hết hạn trước (lô không có hạn dùng xếp sau); cùng hạn dùng rơi về FIFO.
    /// </summary>
    public static IReadOnlyList<LotStock> InFifoOrder(
        IEnumerable<LotStock> lots, string? strategy = null)
    {
        var list = lots.Where(l => l.AvailableQuantity > 0).ToList();
        if (list.Count == 0)
        {
            return [];
        }

        var useFefo = string.Equals(
            strategy ?? list[0].PickingStrategy, "FEFO", StringComparison.OrdinalIgnoreCase);

        return useFefo
            ? [.. list.OrderBy(l => l.ExpiryDate is null ? 1 : 0)
                      .ThenBy(l => l.ExpiryDate)
                      .ThenBy(l => l.ReceiptDate)
                      .ThenBy(l => l.LotId)]
            : [.. list.OrderBy(l => l.ReceiptDate)
                      .ThenBy(l => l.LotId)];
    }

    /// <summary>
    /// Chia <paramref name="required"/> vào các lô theo FIFO/FEFO.
    /// Trả về danh sách rỗng khi <paramref name="required"/> ≤ 0.
    /// </summary>
    /// <exception cref="InsufficientStockException">
    /// Tổng tồn khả dụng không đủ.
    /// </exception>
    public static IReadOnlyList<LotAllocation> Allocate(
        IEnumerable<LotStock> lots, decimal required, string? strategy = null)
    {
        if (required <= 0)
        {
            return [];
        }

        var ordered   = InFifoOrder(lots, strategy);
        var available = ordered.Sum(l => l.AvailableQuantity);

        if (available < required)
        {
            throw new InsufficientStockException(required, available);
        }

        var result    = new List<LotAllocation>();
        var remaining = required;

        foreach (var lot in ordered)
        {
            if (remaining <= 0)
            {
                break;
            }

            var take = Math.Min(lot.AvailableQuantity, remaining);

            result.Add(new LotAllocation(lot.LotId, lot.LotNumber, take, lot.UnitCost));
            remaining -= take;
        }

        return result;
    }

    /// <summary>
    /// Lô bắt buộc phải lấy tiếp theo FIFO/FEFO, hoặc null khi không còn tồn.
    /// </summary>
    public static LotStock? NextLot(IEnumerable<LotStock> lots, string? strategy = null) =>
        InFifoOrder(lots, strategy) is [var first, ..] ? first : null;
}

/// <summary>Tồn không đủ để xuất (spec 10.3).</summary>
public sealed class InsufficientStockException : Exception
{
    public InsufficientStockException(decimal required, decimal available)
        : base($"Insufficient available stock. Required {required:N4}, available {available:N4}.")
    {
        Required  = required;
        Available = available;
    }

    public decimal Required { get; }
    public decimal Available { get; }
}
