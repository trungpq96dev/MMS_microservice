namespace MMS.Reporting.Common;

/// <summary>
/// Policy Reporting dùng, và quyền trong DB mở được từng policy: có một quyền trong
/// danh sách là đủ. Admin đổi quyền của role trên màn Roles, không sửa code.
/// </summary>
public static class Policies
{
    public const string AuditRead = "Audit.Read";

    public static readonly PolicyPermissionMap Permissions = new(
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            [AuditRead] = ["AuditLogs.View"],
        });
}
