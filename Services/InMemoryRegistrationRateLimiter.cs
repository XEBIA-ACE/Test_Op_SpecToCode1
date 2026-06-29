using System.Collections.Concurrent;
using ApiGateway.Configuration;
using Microsoft.Extensions.Options;

namespace ApiGateway.Services
{
    public class InMemoryRegistrationRateLimiter : IRegistrationRateLimiter
    {
        private readonly ConcurrentDictionary<string, ConcurrentBag<long>> _ipAttempts = new();
        private readonly ConcurrentDictionary<string, ConcurrentBag<long>> _emailAttempts = new();
        private readonly IOptionsMonitor<RegistrationRateLimitOptions> _optionsMonitor;

        public InMemoryRegistrationRateLimiter(IOptionsMonitor<RegistrationRateLimitOptions> optionsMonitor)
        {
            _optionsMonitor = optionsMonitor;
        }

        public RateLimitResult CheckAndIncrement(string ipAddress, string canonicalizedEmail)
        {
            var options = _optionsMonitor.CurrentValue;
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var windowStart = now - options.WindowInSeconds;

            var ipCount = CountAndPrune(_ipAttempts, ipAddress, windowStart);
            if (ipCount >= options.MaxAttemptsPerIp)
            {
                return new RateLimitResult
                {
                    IsAllowed = false,
                    RetryAfterSeconds = options.RetryAfterInSeconds,
                    LimitType = "ip"
                };
            }

            var emailCount = CountAndPrune(_emailAttempts, canonicalizedEmail, windowStart);
            if (emailCount >= options.MaxAttemptsPerEmail)
            {
                return new RateLimitResult
                {
                    IsAllowed = false,
                    RetryAfterSeconds = options.RetryAfterInSeconds,
                    LimitType = "email"
                };
            }

            Record(_ipAttempts, ipAddress, now);
            Record(_emailAttempts, canonicalizedEmail, now);

            return new RateLimitResult { IsAllowed = true };
        }

        private static int CountAndPrune(
            ConcurrentDictionary<string, ConcurrentBag<long>> store,
            string key,
            long windowStart)
        {
            if (!store.TryGetValue(key, out var bag))
                return 0;

            var recent = bag.Where(t => t >= windowStart).ToList();

            // Replace with pruned list
            store[key] = new ConcurrentBag<long>(recent);

            return recent.Count;
        }

        private static void Record(
            ConcurrentDictionary<string, ConcurrentBag<long>> store,
            string key,
            long timestamp)
        {
            store.AddOrUpdate(
                key,
                _ => new ConcurrentBag<long>(new[] { timestamp }),
                (_, existing) =>
                {
                    existing.Add(timestamp);
                    return existing;
                });
        }
    }
}
