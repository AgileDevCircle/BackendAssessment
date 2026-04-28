using Microsoft.EntityFrameworkCore;

namespace BackendAssessment.Shared
{
    public static class Pagination
    {
        public static async Task<PageResponse<T>> PaginateAsync<T>(this IQueryable<T> query, int page, int size, CancellationToken token = default)
        {
            var count = await query.CountAsync(token);
            var data = await query
                .Skip((page - 1) * size)
                .Take(size)
                .ToListAsync(token);

            return new PageResponse<T>(data, page);
        }

        public static PageResponse<T> Paginate<T>(this IEnumerable<T> items, int page)
        {
            
            return new PageResponse<T>([.. items], page);
        }
    }
}
