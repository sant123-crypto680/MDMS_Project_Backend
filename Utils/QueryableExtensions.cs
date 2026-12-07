using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Models.Common;

namespace MDMS_PRoject_Backend.Utils;

/// <summary>
/// Shared EF Core pagination helper to keep table queries DRY and bounded across all controllers/services.
/// </summary>
public static class QueryableExtensions
{
    /// <summary>Applies bounded Skip/Take pagination and total row count directly on the IQueryable source.</summary>
    public static async Task<PagedResult<T>> ToPagedResultAsync<T>(
        this IQueryable<T> query,
        int page,
        int pageSize,
        int maxPageSize = 100)
    {
        int pg = Math.Max(1, page);
        int size = Math.Clamp(pageSize, 1, maxPageSize);
        int total = await query.CountAsync();
        var items = await query.Skip((pg - 1) * size).Take(size).ToListAsync();

        return new PagedResult<T>
        {
            Page = pg,
            PageSize = size,
            TotalCount = total,
            Items = items
        };
    }
}
