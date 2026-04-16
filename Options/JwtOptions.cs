namespace BackendAssessment.Options;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "BackendAssessment";
    public string Audience { get; set; } = "BackendAssessmentCandidates";
    public string Key { get; set; } = "ReplaceWithAtLeast32CharSigningKey";
    public int ExpirationMinutes { get; set; } = 60;
}
