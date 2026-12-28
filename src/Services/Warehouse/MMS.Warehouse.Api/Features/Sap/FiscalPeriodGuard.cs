namespace MMS.Warehouse.Features.Sap;

/// <summary>
/// Chặn ghi giao dịch kho vào kỳ kế toán đã đóng (spec 20, Inventory case 9).
///
/// Tách thành lớp riêng chứ không gắn vào <see cref="SapReconciliationService"/>
/// để <see cref="InventoryService"/> gọi được mà không kéo theo cả bộ đối
/// chiếu — và để đường phụ thuộc chỉ đi một chiều: kho hỏi kế toán, kế toán
/// không hỏi ngược lại kho.
/// </summary>
public sealed class FiscalPeriodGuard
{
    private readonly IUnitOfWork _uow;

    public FiscalPeriodGuard(IUnitOfWork uow) => _uow = uow;

    /// <summary>
    /// Ném <see cref="BusinessRuleException"/> nếu ngày này rơi vào kỳ đã đóng.
    ///
    /// Chưa mở kỳ cho tháng đó thì cho qua: kỳ chưa mở cũng là kỳ chưa đóng, và
    /// chặn ở đây chỉ làm hệ thống đứng im mỗi khi sang tháng mới mà kế toán
    /// chưa kịp mở kỳ — không bảo vệ được gì thêm.
    /// </summary>
    public async Task EnsureOpenAsync(DateTime onDate, CancellationToken ct = default)
    {
        // Giữ khóa đọc tới khi commit: không ai đóng được kỳ giữa lúc kiểm tra và lúc ghi sổ.
        var period = await _uow.QueryFirstOrDefaultAsync<PeriodState>(
            "SELECT TOP (1) PeriodCode, Status FROM dbo.FiscalPeriods WITH (REPEATABLEREAD) WHERE @onDate BETWEEN StartDate AND EndDate;",
            new { onDate = onDate.Date }, ct);

        if (period is null || period.Status != "Closed")
        {
            return;
        }

        // 409: kỳ đã đóng là xung đột trạng thái, không phải dữ liệu sai (sơ đồ v2.2 §6-§10).
        throw new ConflictException(
                WarehouseErrors.PeriodClosed,
                $"Fiscal period {period.PeriodCode} is closed; "
                + "no additional inventory transactions can be posted to this period.")
            .With("periodCode", period.PeriodCode);
    }

    private sealed record PeriodState(string PeriodCode, string Status);
}
