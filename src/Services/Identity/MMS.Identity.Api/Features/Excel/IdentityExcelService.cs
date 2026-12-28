using System.Globalization;
using static MMS.BuildingBlocks.MasterExcelCells;

namespace MMS.Identity.Features.Excel;

public sealed class IdentityExcelService(
    IMasterExcelCodec codec, MasterImportStore store, IUnitOfWork uow, IAuditService audit,
    ICurrentUser currentUser, IDateTimeProvider clock, ICacheService cache,
    IdentityEvents events, IUserRepository users, IPasswordHasher passwordHasher,
    IRefreshTokenRepository refreshTokens, DynamicPermissionService permissions) : MasterExcelServiceBase(codec, uow, audit, currentUser, clock)
{
    protected override IReadOnlySet<string> Entities { get; } = new HashSet<string> { "users", "roles" };

    protected override Task<MasterExcelExportResult> ExportCoreAsync(string entity, string stamp, CancellationToken ct) => entity switch
    {
        "users" => ExportUsersAsync(stamp, ct),
        _ => ExportRolesAsync(stamp, ct),
    };

    protected override Task<MasterImportResultDto> ImportCoreAsync(
        string entity, Guid batchId, IReadOnlyList<MasterExcelRow> rows, int? actorId, DateTime now, CancellationToken ct) => entity switch
    {
        "users" => ImportUsersAsync(batchId, rows, actorId, now, ct),
        _ => ImportRolesAsync(batchId, rows, actorId, now, ct),
    };

    protected override string KeyColumn(string entity) => entity == "users" ? "UserName" : "Code";

    protected override async Task PublishAsync(string entity, IReadOnlyCollection<string> codes, CancellationToken ct)
    {
        var (table, column) = entity == "users" ? ("dbo.Users", "UserName") : ("dbo.Roles", "Code");
        var ids = await Uow.QueryAsync<int>(
            $"SELECT Id FROM {table} WHERE {column} IN (SELECT value COLLATE DATABASE_DEFAULT FROM OPENJSON(@codes)) ORDER BY Id;",
            new { codes = System.Text.Json.JsonSerializer.Serialize(codes) }, ct);

        foreach (var id in ids.ToList())
        {
            await (entity == "users" ? events.UserChangedAsync(id, ct) : events.RoleChangedAsync(id, ct));
        }
    }

    /// <summary>Quyền cache theo role: không dọn thì người dùng còn mang quyền cũ tới khi cache hết hạn.</summary>
    protected override async Task InvalidateAsync(string entity, IReadOnlyCollection<string> codes, CancellationToken ct)
    {
        if (entity == "roles")
        {
            await cache.RemoveAsync(CacheKeys.Roles, ct);
            permissions.Invalidate();
        }
    }

    // =================================================================== USERS

    private async Task<MasterExcelExportResult> ExportUsersAsync(string stamp, CancellationToken ct)
    {
        var rows  = await AllPagesAsync(q => users.SearchAsync(q, cancellationToken: ct));
        var depts = (await Uow.QueryAsync<(int Id, string Code)>("SELECT Id, Code FROM dbo.DepartmentReplicas;", null, ct))
            .ToDictionary(d => d.Id, d => d.Code);

        string[] headers =
            ["UserName", "FullName", "Email", "DepartmentCode", "PhoneNumber", "RoleCodes", "IsActive", "Password"];

        var dataRows = rows.Select(u => (IReadOnlyList<object?>)
        [
            u.UserName,
            u.FullName,
            u.Email,
            u.DepartmentId.HasValue && depts.TryGetValue(u.DepartmentId.Value, out var dCode) ? dCode : null,
            u.PhoneNumber,
            string.Join(",", u.Roles),
            u.IsActive,
            null,
        ]).ToList();

        MasterExcelColumnGuide[] guides =
        [
            new("UserName", "Unique username (lowercase letters, digits, . _ -)", true, "staff01"),
            new("FullName", "Full name", true, "John Smith"),
            new("Email", "User email", true, "staff01@mms.demo"),
            new("DepartmentCode", "Department code (if applicable)", false, "PROD"),
            new("PhoneNumber", "Phone number", false, "0900000099"),
            new("RoleCodes", "Comma-separated list of role codes", true, "Requester"),
            new("IsActive", "Status (1 = Active, 0 = Locked)", false, "1"),
            new("Password", "Required for a NEW user; leave blank on update to keep the existing password", true, ""),
        ];

        var bytes = Codec.WriteWorkbook("Users", headers, dataRows, guides);
        return new MasterExcelExportResult(bytes, $"master_users_{stamp}.xlsx", XlsxContentType);
    }

    private async Task<MasterImportResultDto> ImportUsersAsync(
        Guid importBatchId, IReadOnlyList<MasterExcelRow> rows, int? actorId, DateTime now, CancellationToken ct)
    {
        var staged = new List<StgUserRow>(rows.Count);

        // Ai đang làm việc này. Một file Excel không được là đường để người
        // import tự khóa mình ra ngoài, hay tự gỡ role Admin của chính mình —
        // cùng lý do UpdateUserAsync đã chặn hai việc ấy từ lâu.
        var me = CurrentUser.UserName?.ToLowerInvariant();

        // Hàng cần thu hồi phiên: đổi mật khẩu hoặc chuyển sang ngừng hoạt
        // động mà refresh token cũ vẫn sống thì người bị khóa vẫn vào được
        // cho tới khi token hết hạn.
        var revoke = new List<string>();

        foreach (var row in rows)
        {
            var userName = GetText(row, "UserName")?.ToLowerInvariant();
            try
            {
                if (string.IsNullOrWhiteSpace(userName)) throw new InvalidOperationException("Missing UserName.");
                var fullName = RequireText(row, "FullName", "Full name");
                var email    = RequireText(row, "Email", "Email");
                var roleRaw  = RequireText(row, "RoleCodes", "Roles (RoleCodes)");
                var isActive = ParseBool(row, "IsActive", true);
                var password = GetText(row, "Password");
                var hasNew   = !string.IsNullOrWhiteSpace(password);

                var existing = await users.GetByUserNameAsync(userName, ct);

                // User mới mà không có mật khẩu: trước đây lặng lẽ nhận một
                // mật khẩu mặc định ai cũng biết, nên mọi tài khoản tạo bằng
                // Excel đều mở sẵn cho tới lần đăng nhập đầu.
                if (existing is null && !hasNew)
                {
                    throw new InvalidOperationException(
                        "Password is required when the Excel row creates a new user.");
                }

                if (existing is not null && me is not null
                    && string.Equals(existing.UserName, me, StringComparison.OrdinalIgnoreCase))
                {
                    if (!isActive)
                    {
                        throw new InvalidOperationException(
                            "You cannot deactivate your own account through an Excel import.");
                    }

                    var keepsAdmin = roleRaw
                        .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .Any(r => string.Equals(r, RoleCodes.Admin, StringComparison.OrdinalIgnoreCase));

                    var hadAdmin = existing.Roles.Any(r =>
                        string.Equals(r, RoleCodes.Admin, StringComparison.OrdinalIgnoreCase));

                    if (hadAdmin && !keepsAdmin)
                    {
                        throw new InvalidOperationException(
                            "You cannot remove the Admin role from your own account through an Excel import.");
                    }
                }

                if (existing is not null && (hasNew || (!isActive && existing.IsActive)))
                {
                    revoke.Add(userName);
                }

                staged.Add(new StgUserRow(
                    row.RowNumber, userName, hasNew ? passwordHasher.Hash(password!) : null, fullName, email,
                    GetText(row, "DepartmentCode")?.ToUpperInvariant(),
                    GetText(row, "PhoneNumber"), roleRaw,
                    isActive, !hasNew, hasNew, true, null));
            }
            catch (Exception ex)
            {
                staged.Add(new StgUserRow(
                    row.RowNumber, userName, null, null, null, null, null, null,
                    true, false, false, false, ex.Message));
            }
        }

        var result = await store.StageAndMergeAsync(
            "users", "dbo.Stg_MasterUsers", "dbo.usp_MasterImport_MergeUsers", importBatchId, staged, actorId, now, ct);

        foreach (var userName in revoke.Distinct(StringComparer.Ordinal))
        {
            var user = await users.GetByUserNameAsync(userName, ct);

            if (user is not null)
            {
                await refreshTokens.RevokeAllForUserAsync(user.Id, "MasterExcelImport", now, ct);
            }
        }

        return result;
    }

    // =================================================================== ROLES

    private async Task<MasterExcelExportResult> ExportRolesAsync(string stamp, CancellationToken ct)
    {
        var roles = await users.ListAllRolesAsync(ct);
        string[] headers = ["Code", "Name", "Description", "IsActive"];
        var dataRows = roles.Select(r => (IReadOnlyList<object?>)
            [r.Code, r.Name, r.Description, r.IsActive]).ToList();
        MasterExcelColumnGuide[] guides =
        [
            new("Code", "System role code (Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM)", true, "Leader"),
            new("Name", "Role display name", true, "Department Leader"),
            new("Description", "Business role description", false, "Approves department issue requests"),
            new("IsActive", "Status (1 = Active, 0 = Inactive)", false, "1"),
        ];

        var bytes = Codec.WriteWorkbook("Roles", headers, dataRows, guides);
        return new MasterExcelExportResult(bytes, $"master_roles_{stamp}.xlsx", XlsxContentType);
    }

    private Task<MasterImportResultDto> ImportRolesAsync(
        Guid importBatchId, IReadOnlyList<MasterExcelRow> rows, int? actorId, DateTime now, CancellationToken ct)
    {
        var staged = new List<StgRoleRow>(rows.Count);
        foreach (var row in rows)
        {
            var code = GetText(row, "Code");
            try
            {
                if (string.IsNullOrWhiteSpace(code)) throw new InvalidOperationException("Missing Code.");
                var name     = RequireText(row, "Name", "Role name");
                var isActive = ParseBool(row, "IsActive", true);

                // Tắt role Admin là khóa cửa rồi ném chìa vào trong: không còn
                // ai bật lại được nó, kể cả người vừa bấm import.
                if (!isActive && string.Equals(code, RoleCodes.Admin, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        "The Admin role cannot be deactivated: nobody would be left able to re-enable it.");
                }

                staged.Add(new StgRoleRow(row.RowNumber, code, name, GetText(row, "Description"), isActive, true, null));
            }
            catch (Exception ex)
            {
                staged.Add(new StgRoleRow(row.RowNumber, code, null, null, true, false, ex.Message));
            }
        }

        return store.StageAndMergeAsync(
            "roles", "dbo.Stg_MasterRoles", "dbo.usp_MasterImport_MergeRoles", importBatchId, staged, actorId, now, ct);
    }
}
