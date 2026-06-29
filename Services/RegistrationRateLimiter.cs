using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using ApiGateway.Configuration;

namespace ApiGateway.Services
{
    public enum RateLimitDimension
    {
        Ip,
        Email
    }

    public class RateLimitResult
    {
        public bool IsAllowed { get; init; }
        public RateLimitDimension? DeniedBy { get; init; }
        public int RetryAfterSeconds { get; init; }
    }

    public interface IRegistrationRateLimiter
    {
        RateLimitResult Check(string ipAddress, string canonicalizedEmail);

        void RecordAttempt(string ipAddress, string canonicalizedEmail);
    }

    public class RegistrationRateLimiter : IRegistrationRateLimiter, IDisposable
    {
        private readonly ConcurrentDictionary<string, ConcurrentBag<long>> _ipAttempts = new();
        private readonly ConcurrentDictionary<string, ConcurrentBag<long>> _emailAttempts = new();
        private readonly IOptionsMonitor<RateLimitSettings> _settingsMonitor;
        private readonly Timer _cleanupTimer;

        public RegistrationRateLimiter(IOptionsMonitor<RateLimitSettings> settingsMonitor)
        {
            _settingsMonitor = settingsMonitor;
            // Periodic cleanup every 5 minutes
            _cleanupTimer = new Timer(_ => Cleanup(), null, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5));
        }

        private RateLimitSettings Settings => _settingsMonitor.CurrentValue;

        public RateLimitResult Check(string ipAddress, string canonicalizedEmail)
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var settings = Settings;
            var windowStart = now - settings.WindowSeconds;

            if (CountRecent(_ipAttempts, ipAddress, windowStart) >= settings.MaxAttemptsPerIp)
            {
                return new RateLimitResult
                {
                    IsAllowed = false,
                    DeniedBy = RateLimitDimension.Ip,
                    RetryAfterSeconds = settings.RetryAfterSeconds
                };
            }

            if (CountRecent(_emailAttempts, canonicalizedEmail, windowStart) >= settings.MaxAttemptsPerEmail)
            {
                return new RateLimitResult
                {
                    IsAllowed = false,
                    DeniedBy = RateLimitDimension.Email,
                    RetryAfterSeconds = settings.RetryAfterSeconds
                };
            }

            return new RateLimitResult { IsAllowed = true };
        }

        public void RecordAttempt(string ipAddress, string canonicalizedEmail)
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            _ipAttempts.GetOrAdd(ipAddress, _ => new ConcurrentBag<long>()).Add(now);
            _emailAttempts.GetOrAdd(canonicalizedEmail, _ => new ConcurrentBag<long>()).Add(now);
        }

        private static int CountRecent(ConcurrentDictionary<string, ConcurrentBag<long>> store, string key, long windowStart)
        {
            if (!store.TryGetValue(key, out var timestamps))
                return 0;

            return timestamps.Count(t => t >= windowStart);
        }

        private void Cleanup()
        {
            var windowStart = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - Settings.WindowSeconds;
            PruneStore(_ipAttempts, windowStart);
            PruneStore(_emailAttempts, windowStart);
        }

        private static void PruneStore(ConcurrentDictionary<string, ConcurrentBag<long>> store, long windowStart)
        {
            foreach (var key in store.Keys.ToList())
            {
                if (!store.TryGetValue(key, out var bag))
                    continue;

                var recent = bag.Where(t => t >= windowStart).ToList();
                if (recent.Count == 0)
                {
                    store.TryRemove(key, out _);
                }
                else
                {
                    store[key] = new ConcurrentBag<long>(recent);
                }
            }
        }

        public void Dispose()
        {
            _cleanupTimer.Dispose();
        }
    }
}
