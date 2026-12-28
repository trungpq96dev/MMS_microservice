namespace MMS.MasterData.Features.ShortageReasons;

public interface IShortageReasonRepository
{

    // --- ShortageReasons (master lý do thiếu hàng, dùng cho Picking & Receiving) ---
    Task<IReadOnlyList<ShortageReason>> ListAllShortageReasonsAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ShortageReason>> ListActiveShortageReasonsAsync(string? scope, CancellationToken cancellationToken = default);
    Task<ShortageReason?> GetShortageReasonByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<string> NextShortageReasonCodeAsync(CancellationToken cancellationToken = default);
    Task<int> InsertShortageReasonAsync(ShortageReason reason, CancellationToken cancellationToken = default);
    Task<int> UpdateShortageReasonAsync(int id, string nameEn, string nameVi, string scope, int sortOrder, bool isActive, CancellationToken cancellationToken = default);
}
