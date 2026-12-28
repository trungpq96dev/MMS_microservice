namespace MMS.MasterData.Features.ShortageReasons;

/// <summary>Lý do thiếu hàng (Master Shortage Reason) dùng cho Picking &amp; Receiving.</summary>
public sealed record ShortageReasonDto(
    int Id,
    string Code,
    string NameEn,
    string NameVi,
    string Scope,
    int SortOrder,
    bool IsActive,
    DateTime CreatedAt);

public sealed record CreateShortageReasonRequest(
    string NameEn,
    string NameVi,
    string Scope,
    int? SortOrder);

public sealed record UpdateShortageReasonRequest(
    string NameEn,
    string NameVi,
    string Scope,
    int SortOrder,
    bool IsActive);
