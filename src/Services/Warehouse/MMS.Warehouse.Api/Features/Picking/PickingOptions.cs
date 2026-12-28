namespace MMS.Warehouse.Features.Picking;

/// <summary>
/// Cấu hình job thu hồi phiên lấy hàng (OQ-06).
///
/// Thời gian claim hết hạn KHÔNG nằm ở đây mà ở bảng SystemConfig
/// (<c>Picking.ClaimTimeoutMinutes</c>): đó là tham số nghiệp vụ, người vận
/// hành đổi được lúc đang chạy. Còn nhịp chạy của job là chuyện kỹ thuật, đổi
/// nó phải khởi động lại tiến trình, nên nó thuộc về appsettings.
/// </summary>
public sealed class PickingOptions
{
    public const string SectionName = "Picking";

    /// <summary>Phiên lấy hàng không hoạt động sau ngần này phút thì tự thả.</summary>
    public int ClaimTimeoutMinutes { get; set; } = 30;

    public bool ReaperEnabled { get; set; } = true;

    public int ReaperIntervalSeconds { get; set; } = 60;

    public int ReaperBatchSize { get; set; } = 50;
}
