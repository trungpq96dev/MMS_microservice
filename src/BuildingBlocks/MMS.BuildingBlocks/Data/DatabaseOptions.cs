namespace MMS.BuildingBlocks;

/// <summary>Cấu hình kết nối và khởi tạo database (section "Database").</summary>
public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    /// <summary>Chuỗi kết nối tới SQL Server.</summary>
    public string ConnectionString { get; set; } = string.Empty;

    /// <summary>Thư mục chứa các script .sql. Để trống thì tự dò ngược lên tìm thư mục "database".</summary>
    public string? ScriptsPath { get; set; }

    /// <summary>Chạy script khi khởi động (chỉ bật ở Development).</summary>
    public bool RunMigrationsOnStartup { get; set; }

    /// <summary>Timeout mặc định cho lệnh SQL (giây).</summary>
    public int CommandTimeoutSeconds { get; set; } = 30;
}
