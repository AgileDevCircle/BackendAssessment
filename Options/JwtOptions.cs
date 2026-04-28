// JwtOptions.cs
// ─────────────────────────────────────────────────────────────────────────────
// Strongly-typed binding for the Jwt configuration section.
//
// Non-development environments should supply Jwt:Key via an environment
// variable or secret manager rather than appsettings.json.
// ─────────────────────────────────────────────────────────────────────────────
namespace BackendAssessment.Options;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Key { get; set; } = string.Empty;
    public string Issuer { get; set; } = string.Empty;
    public string Audience { get; set; } = string.Empty;

    /// <summary>
    /// Token lifetime in minutes. Defaults to 60 if not configured.
    /// Keep short (≤60 min) in production and rely on refresh token flows
    /// for long-lived sessions.
    /// </summary>

    //public string Issuer { get; set; } = "BackendAssessment";
    //public string Audience { get; set; } = "BackendAssessmentCandidates";
    //public string Key { get; set; } = "ReplaceWithAtLeast32CharSigningKey";
    public int ExpirationMinutes { get; set; } = 60;
}
