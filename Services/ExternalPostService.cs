using System.Net;
using System.Net.Http.Json;
using BackendAssessment.Dtos;
using BackendAssessment.Options;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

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

    public async Task<IReadOnlyList<ExternalPostResponse>> GetPostsAsync(CancellationToken cancellationToken)
    {
        const string cacheKey = "external:posts:v1";
        if (memoryCache.TryGetValue(cacheKey, out IReadOnlyList<ExternalPostResponse>? cached) && cached is not null)
        {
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
                logger.LogWarning("External API returned 429. Attempt {Attempt}/{MaxAttempts}", attempt, _externalApiOptions.MaxRetryAttempts);
                await Task.Delay(delayMs, linkedCts.Token);
                continue;
            }

            if ((int)response.StatusCode >= 500 && attempt < _externalApiOptions.MaxRetryAttempts)
            {
                logger.LogWarning("External API transient error ({StatusCode}). Attempt {Attempt}/{MaxAttempts}",
                    (int)response.StatusCode,
                    attempt,
                    _externalApiOptions.MaxRetryAttempts);
                await Task.Delay(250 * attempt, linkedCts.Token);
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

        memoryCache.Set(cacheKey, posts, TimeSpan.FromSeconds(_cacheOptions.ExternalPostsTtlSeconds));
        return posts;
    }
}
