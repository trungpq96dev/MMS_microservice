namespace MMS.BuildingBlocks;

/// <summary>Kết quả phân trang chuẩn cho mọi endpoint list.</summary>
public sealed class PagedResult<T>
{
    public PagedResult() { }

    public PagedResult(IReadOnlyList<T> items, int page, int pageSize, int totalCount)
    {
        Items      = items;
        Page       = page;
        PageSize   = pageSize;
        TotalCount = totalCount;
    }

    public IReadOnlyList<T> Items { get; init; } = [];
    public int Page { get; init; }
    public int PageSize { get; init; }
    public int TotalCount { get; init; }

    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
    public bool HasPrevious => Page > 1;
    public bool HasNext => Page < TotalPages;

    /// <summary>Đổi entity sang DTO mà vẫn giữ nguyên thông tin phân trang.</summary>
    public PagedResult<TResult> Map<TResult>(Func<T, TResult> selector) =>
        new([.. Items.Select(selector)], Page, PageSize, TotalCount);
}
