using System.Collections.Concurrent;
using ApiGateway.Configuration;
using Microsoft.Extensions.Options;

namespace ApiGateway.Services
{
    public enum RateLimitDimension
    {
        None,
        Ip,
        Email
    }

    public sealed record RateLimitResult(bool IsAllowed, RateLimitDimension BlockedBy, int RetryAfterSeconds);

    /// <summary>
    /// Evaluates registration rate-limit rules against IP and canonicalized email.
    /// </summary>
    public interface IRegistrationRateLimiter
    {
        RateLimitResult Check(string ipAddress, string canonicalizedEmail);
        void Record(string ipAddress, string canonicalizedEmail);
    }

    /// <summary>
    /// Thread-safe, in-memory sliding-window rate limiter.
    /// Entries auto-expire based on the configured window.
    /// Supports hot-reload of thresholds via IOptionsMonitor.
    /// </summary>
    public sealed class RegistrationRateLimiter : IRegistrationRateLimiter, IDisposable
    {
        private readonly ConcurrentDictionary<string, ConcurrentBag<DateTimeOffset>> _ipBuckets = new();
        private readonly ConcurrentDictionary<string, ConcurrentBag<DateTimeOffset>> _emailBuckets = new();
        private readonly IOptionsMonitor<RateLimitSettings> _settings;
        private readonly Timer _cleanupTimer;

        public RegistrationRateLimiter(IOptionsMonitor<RateLimitSettings> settings)
        {
            _settings = settings;
            // Periodic cleanup every 5 minutes
            _cleanupTimer = new Timer(_ => PurgeExpired(), null, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5));
        }

        public RateLimitResult Check(string ipAddress, string canonicalizedEmail)
        {
            var cfg = _settings.CurrentValue;
            var window = TimeSpan.FromSeconds(cfg.WindowSeconds);
            var cutoff = DateTimeOffset.UtcNow - window;

            if (CountRecent(_ipBuckets, NormalizeIp(ipAddress), cutoff) >= cfg.MaxAttemptsPerIp)
                return new RateLimitResult(false, RateLimitDimension.Ip, cfg.RetryAfterSeconds);

            if (CountRecent(_emailBuckets, canonicalizedEmail, cutoff) >= cfg.MaxAttemptsPerEmail)
                return new RateLimitResult(false, RateLimitDimension.Email, cfg.RetryAfterSeconds);

            return new RateLimitResult(true, RateLimitDimension.None, 0);
        }

        public void Record(string ipAddress, string canonicalizedEmail)
        {
            var now = DateTimeOffset.UtcNow;
            AddTimestamp(_ipBuckets, NormalizeIp(ipAddress), now);
            AddTimestamp(_emailBuckets, canonicalizedEmail, now);
        }

        public void Dispose()
        {
            _cleanupTimer.Dispose();
        }

        private static string NormalizeIp(string ip) => ip.Trim().ToLowerInvariant();

        private static int CountRecent(ConcurrentDictionary<string, ConcurrentBag<DateTimeOffset>> store, string key, DateTimeOffset cutoff)
        {
            if (!store.TryGetValue(key, out var bag))
                return 0;

            return bag.Count(ts => ts >= cutoff);
        }

        private static void AddTimestamp(ConcurrentDictionary<string, ConcurrentBag<DateTimeOffset>> store, string key, DateTimeOffset timestamp)
        {
            var bag = store.GetOrAdd(key, _ => new ConcurrentBag<DateTimeOffset>());
            bag.Add(timestamp);
        }

        private void PurgeExpired()
        {
            var cfg = _settings.CurrentValue;
            var cutoff = DateTimeOffset.UtcNow - TimeSpan.FromSeconds(cfg.WindowSeconds);

            PurgeBuckets(_ipBuckets, cutoff);
            PurgeBuckets(_emailBuckets, cutoff);
        }

        private static void PurgeBuckets(ConcurrentDictionary<string, ConcurrentBag<DateTimeOffset>> store, DateTimeOffset cutoff)
        {
            foreach (var key in store.Keys.ToList())
            {
                if (!store.TryGetValue(key, out var bag))
                    continue;

                var recent = bag.Where(ts => ts >= cutoff).ToList();
                if (recent.Count == 0)
                {
                    store.TryRemove(key, out _);
                }
                else
                {
                    store[key] = new ConcurrentBag<DateTimeOffset>(recent);
                }
            }
        }
    }
}
