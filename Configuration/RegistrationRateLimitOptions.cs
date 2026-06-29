namespace ApiGateway.Configuration
{
    public class RegistrationRateLimitOptions
    {
        public const string SectionName = "RegistrationRateLimit";

        public int MaxAttemptsPerIp { get; set; } = 10;
        public int MaxAttemptsPerEmail { get; set; } = 5;
        public int WindowInSeconds { get; set; } = 3600;
        public int RetryAfterInSeconds { get; set; } = 60;
    }
}
