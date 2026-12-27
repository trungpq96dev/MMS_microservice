namespace MMS.BuildingBlocks;

/// <summary>
/// Cấu hình Redis cho cache master data / dashboard / QR, JWT logout blacklist
/// và distributed lock (QĐ-39). Tắt bằng Redis:Enabled = false để fallback sang
/// InMemory khi chạy local không Docker hoặc chạy test tích hợp.
/// </summary>
public sealed class RedisOptions
{
    public const string SectionName = "Redis";

    public bool Enabled { get; set; }

    public string ConnectionString { get; set; } = "localhost:6379";

    public string KeyPrefix { get; set; } = "mms:";

    public int DefaultTtlSeconds { get; set; } = 300;

    public int DashboardTtlSeconds { get; set; } = 20;

    public int LookupTtlSeconds { get; set; } = 900;

    public int QrTtlSeconds { get; set; } = 86400;
}
