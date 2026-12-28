namespace MMS.Identity.Common;

/// <summary>
/// Policy Identity dùng, và quyền trong DB mở được từng policy: có một quyền trong
/// danh sách là đủ. Admin đổi quyền của role trên màn Roles, không sửa code.
/// </summary>
public static class Policies
{
    public const string MasterDataRead = "MasterData.Read";

    /// <summary>Import Excel dùng, qua MasterExcelControllerBase.</summary>
    public const string MasterDataWrite = "MasterData.Write";

    public const string UserManage     = "User.Manage";
    public const string UserRead       = "User.Read";
    public const string UserCreate     = "User.Create";
    public const string UserUpdate     = "User.Update";

    public static readonly PolicyPermissionMap Permissions = new(
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            [MasterDataRead] = ["Materials.View", "Categories.View", "Uoms.View", "Suppliers.View", "Warehouses.View", "Departments.View", "ShortageReasons.View"],
            [MasterDataWrite] = ["Departments.Create", "Departments.Update"],
            [UserManage]     = ["Users.View", "Users.Create", "Users.Update", "Roles.View", "Roles.Create", "Roles.Update"],
            [UserRead]       = ["Users.View"],
            [UserCreate]     = ["Users.Create"],
            [UserUpdate]     = ["Users.Update"],
        });
}
