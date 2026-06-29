namespace ApiGateway.Models
{
    public class RateLimitResponse
    {
        public string Error { get; set; } = "TooManyRequests";
        public string Message { get; set; } = string.Empty;
        public int StatusCode { get; set; } = 429;
        public int RetryAfterSeconds { get; set; }
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    }
}
