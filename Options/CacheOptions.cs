namespace BackendAssessment.Options;

public sealed class CacheOptions
{
    public const string SectionName = "Cache";

    public int AccountsTtlSeconds { get; set; } = 60;
    public int AccountTransactionsTtlSeconds { get; set; } = 30;
    public int ExternalPostsTtlSeconds { get; set; } = 30;
}
