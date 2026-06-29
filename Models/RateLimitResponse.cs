namespace ApiGateway.Models
{
    /// <summary>
    /// Standardised 429 response body for rate-limited registration attempts.
    /// </summary>
    public class RateLimitResponse
    {
        public string Error { get; set; } = "TooManyRequests";
        public string Message { get; set; } = "Too many registration attempts. Please try again later.";
        public int StatusCode { get; set; } = 429;
        public int RetryAfterSeconds { get; set; }
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    }
}
