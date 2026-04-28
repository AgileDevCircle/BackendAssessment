using BackendAssessment.Dtos;
using BackendAssessment.Options;
using BackendAssessment.Services.Interfaces;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using System.Net;

namespace BackendAssessment.Services;

public sealed class ExternalPostService(
    HttpClient httpClient,
    IMemoryCache memoryCache,
    IOptions<ExternalApiOptions> externalApiOptions,
    IOptions<CacheOptions> cacheOptions,
    ILogger<ExternalPostService> logger) : IExternalPostService
{
    private readonly ExternalApiOptions _externalApiOptions = externalApiOptions.Value;
    private readonly CacheOptions _cacheOptions = cacheOptions.Value;

    // Versioned key: bump suffix when the response shape changes to avoid serving
    // stale cached data after a deployment that changes the DTO structure.
    private const string CacheKey = "external:posts:v1";

    public async Task<IReadOnlyList<ExternalPostResponse>> GetPostsAsync(CancellationToken cancellationToken)
    {
        //const string cacheKey = "external:posts:v1";
        if (memoryCache.TryGetValue(CacheKey, out IReadOnlyList<ExternalPostResponse>? cached) && cached is not null)
        {
            logger.LogDebug("Cache hit for {CacheKey}", CacheKey);
            return cached;
        }

        using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(_externalApiOptions.TimeoutSeconds));
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

        HttpResponseMessage? response = null;
        var delayMs = _externalApiOptions.RateLimitDelayMilliseconds;

        for (var attempt = 1; attempt <= _externalApiOptions.MaxRetryAttempts; attempt++)
        {
            response = await httpClient.GetAsync("/posts", linkedCts.Token);

            if (response.IsSuccessStatusCode)
            {
                break;
            }

            if (response.StatusCode == HttpStatusCode.TooManyRequests && attempt < _externalApiOptions.MaxRetryAttempts)
            {
                // Honour Retry-After header if the server provides one; fall back to configured delay.
                var retryAfterMs = GetRetryAfterMs(response) ?? _externalApiOptions.RateLimitDelayMilliseconds;
                logger.LogWarning(
                    "External API returned 429. Waiting {DelayMs}ms. Attempt {Attempt}/{MaxAttempts}",
                    retryAfterMs, attempt, _externalApiOptions.MaxRetryAttempts);
                await Task.Delay(retryAfterMs, linkedCts.Token);
                continue;
            }


            if ((int)response.StatusCode >= 500 && attempt < _externalApiOptions.MaxRetryAttempts)
            {
                logger.LogWarning("External API transient error ({StatusCode}). Attempt {Attempt}/{MaxAttempts}",
                    (int)response.StatusCode,
                    attempt,
                    _externalApiOptions.MaxRetryAttempts);

                // Exponential backoff: 250ms, 500ms, 1000ms, ...
                // Linear backoff (250 * attempt) recovers too slowly under sustained failure.
                var backoffMs = (int)(250 * Math.Pow(2, attempt - 1));
                await Task.Delay(backoffMs, linkedCts.Token);
                continue;
            }

            break;
        }

        if (response is null || !response.IsSuccessStatusCode)
        {
            var statusCode = response is null ? 503 : (int)response.StatusCode;
            throw new HttpRequestException($"External API request failed with status code {statusCode}.");
        }

        var posts = await response.Content.ReadFromJsonAsync<List<ExternalPostResponse>>(cancellationToken: linkedCts.Token)
                    ?? [];

        memoryCache.Set(CacheKey, posts, TimeSpan.FromSeconds(_cacheOptions.ExternalPostsTtlSeconds));
        return posts;
    }

    private static int? GetRetryAfterMs(HttpResponseMessage response)
    {
        if (response.Headers.RetryAfter?.Delta is { } delta)
            return (int)delta.TotalMilliseconds;
        if (response.Headers.RetryAfter?.Date is { } date)
        {
            var diff = date - DateTimeOffset.UtcNow;
            return diff > TimeSpan.Zero ? (int)diff.TotalMilliseconds : null;
        }
        return null;
    }
}
