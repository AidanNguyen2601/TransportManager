using Microsoft.EntityFrameworkCore;

namespace TransportManager.SharedKernel;

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize)
{
    public int TotalPages => PageSize <= 0 ? 1 : Math.Max(1, (int)Math.Ceiling(Total / (double)PageSize));
    public bool HasPrevious => Page > 1;
    public bool HasNext => Page < TotalPages;
}

public static class PagingExtensions
{
    public const int DefaultPageSize = 20;

    public static async Task<PagedResult<T>> ToPagedAsync<T>(this IQueryable<T> query, int page, int pageSize = DefaultPageSize, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var total = await query.CountAsync(ct);
        var items = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new PagedResult<T>(items, total, page, pageSize);
    }
}

public static class ListPagingExtensions
{
    /// <summary>Phân trang danh sách đã nằm trong bộ nhớ (danh sách nhỏ tải đủ một lần, ví dụ xe, tài xế).</summary>
    public static PagedResult<T> ToPaged<T>(this IReadOnlyList<T> items, int page, int pageSize)
    {
        pageSize = Math.Clamp(pageSize, 1, 200);
        var pages = Math.Max(1, (int)Math.Ceiling(items.Count / (double)pageSize));
        page = Math.Clamp(page, 1, pages);
        return new PagedResult<T>([.. items.Skip((page - 1) * pageSize).Take(pageSize)], items.Count, page, pageSize);
    }
}
