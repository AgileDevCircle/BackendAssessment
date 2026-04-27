namespace BackendAssessment.Models
{
    public sealed class IdempotencyRecord
    {
        public int Id { get; set; }
        public string IdempotencyKey { get; set; } = string.Empty;
        public string RequestHash { get; set; } = string.Empty;
        public int ResponseStatusCode { get; set; }
        public string ResponseBody { get; set; } = string.Empty;
        public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
        public DateTime ExpiresUtc { get; set; }
    }
}
