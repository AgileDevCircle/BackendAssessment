namespace BackendAssessment.Services.Interfaces
{
    public interface IIdempotencyService
    {
        /// <summary>
        /// Attempts to retrieve a cached response for the given idempotency key.
        /// Returns null if no cached record exists or if the record has expired.
        /// </summary>
        //Task<IdempotencyResult?> TryGetAsync(string idempotencyKey, string requestHash, CancellationToken ct);

        /// <summary>Persists the response for the given idempotency key.</summary>
        Task StoreAsync(string idempotencyKey, string requestHash, int statusCode, string responseBody, CancellationToken ct);
        Task<IdempotencyResult?> TryGetAsync(string idempotencyKey, string requestHash, CancellationToken ct);
    }

    public sealed record IdempotencyResult(int StatusCode, string ResponseBody, bool IsConflict);
}
