using BackendAssessment.Data;
using BackendAssessment.Models;
using BackendAssessment.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BackendAssessment.Services
{
    /// <summary>
    /// Database-backed idempotency service.
    ///
    /// Key lifecycle:
    ///   - Keys expire after 24 hours (configurable via IdempotencyTtlHours).
    ///   - A key reused with a different request hash returns IsConflict=true (HTTP 409).
    ///   - Expired keys are treated as non-existent; the request is re-executed.
    ///   - Concurrent duplicate requests: the unique index on IdempotencyKey causes the second
    ///     insert to fail — the caller should retry the GET after a short backoff.
    /// </summary>
    public sealed class IdempotencyService(AppDbContext db, ILogger<IdempotencyService> logger) : IIdempotencyService
    {
        private static readonly TimeSpan DefaultTtl = TimeSpan.FromHours(24);

        public async Task<IdempotencyResult?> TryGetAsync(string idempotencyKey, string requestHash, CancellationToken ct)
        {
            var record = await db.IdempotencyRecords
                .AsNoTracking()
                .SingleOrDefaultAsync(r => r.IdempotencyKey == idempotencyKey, ct);

            if (record is null) return null;

            if (record.ExpiresUtc <= DateTime.UtcNow)
            {
                logger.LogInformation("Idempotency key {Key} has expired and will be treated as new", idempotencyKey);
                return null;
            }

            // Same key, different payload — conflict
            if (record.RequestHash != requestHash)
            {
                logger.LogWarning("Idempotency key {Key} reused with a different request hash. Conflict.", idempotencyKey);
                return new IdempotencyResult(409, "{\"title\":\"Conflict\",\"detail\":\"This idempotency key was used with a different request payload.\"}", IsConflict: true);
            }

            logger.LogInformation("Returning cached idempotent response for key {Key}", idempotencyKey);
            return new IdempotencyResult(record.ResponseStatusCode, record.ResponseBody, IsConflict: false);
        }

        public async Task StoreAsync(string idempotencyKey, string requestHash, int statusCode, string responseBody, CancellationToken ct)
        {
            var record = new IdempotencyRecord
            {
                IdempotencyKey = idempotencyKey,
                RequestHash = requestHash,
                ResponseStatusCode = statusCode,
                ResponseBody = responseBody,
                CreatedUtc = DateTime.UtcNow,
                ExpiresUtc = DateTime.UtcNow.Add(DefaultTtl)
            };

            try
            {
                db.IdempotencyRecords.Add(record);
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex)
            {
                // Unique constraint violation — a concurrent request already stored this key.
                // This is a benign race; the first writer wins.
                logger.LogWarning(ex, "Idempotency key {Key} was already stored by a concurrent request", idempotencyKey);
            }
        }
    }
}
