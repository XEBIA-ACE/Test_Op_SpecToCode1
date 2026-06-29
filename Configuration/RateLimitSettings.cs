namespace ApiGateway.Configuration
{
    /// <summary>
    /// Configurable thresholds for registration rate-limiting.
    /// Bound from "RateLimiting:Registration" in appsettings.
    /// </summary>
    public sealed class RateLimitSettings
    {
        public const string SectionName = "RateLimiting:Registration";

        /// <summary>Maximum registration attempts per IP within the window.</summary>
        public int MaxAttemptsPerIp { get; set; } = 10;

        /// <summary>Maximum registration attempts per canonicalized email within the window.</summary>
        public int MaxAttemptsPerEmail { get; set; } = 5;

        /// <summary>Sliding window duration in seconds.</summary>
        public int WindowSeconds { get; set; } = 3600;

        /// <summary>Seconds the client should wait before retrying (sent in Retry-After header).</summary>
        public int RetryAfterSeconds { get; set; } = 60;
    }
}
