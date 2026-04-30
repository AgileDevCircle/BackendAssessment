using Microsoft.Extensions.Caching.Memory;

namespace BackendAssessment.Shared.Helpers
{
    public static class CacheExtensions
    {
        public static void Invalidate(this IMemoryCache cache,string key, int id)
        {
            cache.Remove($"{key}:{id}");

            cache.Remove($"{key}:list:");
            cache.Remove($"accounts:{id}:transactions:p1:s50");

            for (var p = 1; p <= 5; p++)
                for (var s = 1; s <= 3; s++)
                    cache.Remove($"{key}:{id}:transactions:p{p}:s{(new[] { 50, 100, 200 })[s - 1]}");
        }
    }
}
