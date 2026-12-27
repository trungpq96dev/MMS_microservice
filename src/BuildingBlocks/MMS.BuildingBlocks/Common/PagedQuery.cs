namespace MMS.BuildingBlocks;

/// <summary>Tham số phân trang/lọc/sắp xếp dùng chung cho mọi endpoint list (spec 18).</summary>
public class PagedQuery
{
    private const int MaxPageSize = 200;

    private int _page = 1;
    private int _pageSize = 20;

    public int Page
    {
        get => _page;
        set => _page = value < 1 ? 1 : value;
    }

    public int PageSize
    {
        get => _pageSize;
        set => _pageSize = value switch
        {
            < 1           => 20,
            > MaxPageSize => MaxPageSize,
            _             => value
        };
    }

    /// <summary>Từ khóa tìm kiếm tự do (mã, tên).</summary>
    public string? Search { get; set; }

    /// <summary>Tên cột sắp xếp; service whitelist để tránh SQL injection.</summary>
    public string? SortBy { get; set; }

    /// <summary>asc hoặc desc.</summary>
    public string? SortDir { get; set; }

    /// <summary>Lọc theo trạng thái hoạt động; null = tất cả.</summary>
    public bool? IsActive { get; set; }

    public int Offset => (Page - 1) * PageSize;

    public bool SortDescending =>
        string.Equals(SortDir, "desc", StringComparison.OrdinalIgnoreCase);
}
