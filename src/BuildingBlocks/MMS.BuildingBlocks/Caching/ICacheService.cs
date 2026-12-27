namespace MMS.BuildingBlocks;

/// <summary>
/// Lớp cache trừu tượng cho Master Data, Dashboard và ảnh QR (QĐ-39).
/// Dùng Redis khi Redis:Enabled = true, fallback InMemory khi tắt.
/// </summary>
public interface ICacheService
{
    Task<T> GetOrCreateAsync<T>(
        string key,
        TimeSpan ttl,
        Func<CancellationToken, Task<T>> factory,
        CancellationToken ct = default);

    Task<byte[]> GetBytesOrCreateAsync(
        string key,
        TimeSpan ttl,
        Func<CancellationToken, Task<byte[]>> factory,
        CancellationToken ct = default);

    Task RemoveAsync(string key, CancellationToken ct = default);

    Task RemoveManyAsync(IEnumerable<string> keys, CancellationToken ct = default);
}

/// <summary>
/// Danh sách khóa cache tập trung để nơi đọc và nơi xóa cache không bao giờ lệch tên.
/// </summary>
public static class CacheKeys
{
    public const string Categories   = "lookups:categories";
    public const string Units        = "lookups:units";
    public const string Suppliers    = "lookups:suppliers";
    public const string ShortageReasons = "lookups:shortage-reasons";
    public const string Roles        = "lookups:roles";
    public const string SystemConfig = "lookups:sysconfig";
    public const string Dashboard    = "dashboard:snapshot";

    public static string Material(int id)            => $"material:{id}";
    public static string Department(int id)          => $"department:{id}";
    public static string Warehouse(int id)           => $"warehouse:{id}";
    public static string QrPng(string payload, int s) => $"qr:{s}:{payload}";
}
