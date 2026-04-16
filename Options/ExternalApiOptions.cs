namespace BackendAssessment.Options;

public sealed class ExternalApiOptions
{
    public const string SectionName = "ExternalApi";

    public string BaseUrl { get; set; } = "https://jsonplaceholder.typicode.com";
    public int TimeoutSeconds { get; set; } = 10;
    public int RateLimitDelayMilliseconds { get; set; } = 1500;
    public int MaxRetryAttempts { get; set; } = 3;
}
