namespace BackendAssessment.Tests.Helpers
{
    public sealed class ApiResponse<T>
    {
        public bool Successful { get; set; }
        public string? Message { get; set; }
        public int StatusCode { get; set; }
        public T? Data { get; set; }
    }

    public sealed class ApiPageResponse<T>
    {
        public int Page { get; set; }
        public List<T> Items { get; set; } = [];
    }
}
