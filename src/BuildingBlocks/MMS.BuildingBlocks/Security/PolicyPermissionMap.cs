namespace MMS.BuildingBlocks;

/// <summary>Policy -> các quyền trong DB mở được nó. Mỗi service đăng ký bảng của mình.</summary>
public sealed record PolicyPermissionMap(IReadOnlyDictionary<string, string[]> Policies);
