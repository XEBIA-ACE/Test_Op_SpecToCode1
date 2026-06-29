namespace ApiGateway.Configuration
{
    public class RateLimitSettings
    {
        public const string SectionName = "RegistrationRateLimit";

        /// <summary>Maximum registration attempts per IP within the window.</summary>
        public int MaxAttemptsPerIp { get; set; } = 5;

        /// <summary>Maximum registration attempts per canonicalized email within the window.</summary>
        public int MaxAttemptsPerEmail { get; set; } = 3;

        /// <summary>Sliding window size in seconds.</summary>
        public int WindowSeconds { get; set; } = 3600;

        /// <summary>Seconds the client should wait before retrying (returned in 429 Retry-After).</summary>
        public int RetryAfterSeconds { get; set; } = 60;
    }
}
