namespace ApiGateway.Services
{
    public class RateLimitResult
    {
        public bool IsAllowed { get; init; }
        public int RetryAfterSeconds { get; init; }
        public string? LimitType { get; init; }
    }

    public interface IRegistrationRateLimiter
    {
        RateLimitResult CheckAndIncrement(string ipAddress, string canonicalizedEmail);
    }
}
