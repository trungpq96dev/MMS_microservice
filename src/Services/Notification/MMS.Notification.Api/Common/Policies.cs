namespace MMS.Notification.Common;

/// <summary>
/// Policy Notification dùng, và quyền trong DB mở được từng policy: có một quyền trong
/// danh sách là đủ. Admin đổi quyền của role trên màn Roles, không sửa code.
/// </summary>
public static class Policies
{
    public const string EmailRead   = "Email.Read";
    public const string EmailManage = "Email.Manage";

    public static readonly PolicyPermissionMap Permissions = new(
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            [EmailRead]   = ["Emails.View"],
            [EmailManage] = ["Emails.Manage"],
        });
}
