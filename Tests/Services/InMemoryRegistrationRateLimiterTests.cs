using Xunit;
using ApiGateway.Configuration;
using ApiGateway.Services;
using Microsoft.Extensions.Options;

namespace ApiGateway.Tests.Services
{
    public class InMemoryRegistrationRateLimiterTests
    {
        private static IOptionsMonitor<RegistrationRateLimitOptions> CreateMonitor(
            RegistrationRateLimitOptions? options = null)
        {
            options ??= new RegistrationRateLimitOptions
            {
                MaxAttemptsPerIp = 3,
                MaxAttemptsPerEmail = 2,
                WindowInSeconds = 3600,
                RetryAfterInSeconds = 60
            };

            var monitor = new TestOptionsMonitor<RegistrationRateLimitOptions>(options);
            return monitor;
        }

        [Fact]
        public void FirstRequest_IsAllowed()
        {
            var limiter = new InMemoryRegistrationRateLimiter(CreateMonitor());

            var result = limiter.CheckAndIncrement("1.2.3.4", "user@example.com");

            Assert.True(result.IsAllowed);
        }

        [Fact]
        public void ExceedingIpLimit_BlocksRequest()
        {
            var limiter = new InMemoryRegistrationRateLimiter(CreateMonitor());

            for (int i = 0; i < 3; i++)
                limiter.CheckAndIncrement("1.2.3.4", $"user{i}@example.com");

            var result = limiter.CheckAndIncrement("1.2.3.4", "another@example.com");

            Assert.False(result.IsAllowed);
            Assert.Equal("ip", result.LimitType);
            Assert.Equal(60, result.RetryAfterSeconds);
        }

        [Fact]
        public void ExceedingEmailLimit_BlocksRequest()
        {
            var limiter = new InMemoryRegistrationRateLimiter(CreateMonitor());

            for (int i = 0; i < 2; i++)
                limiter.CheckAndIncrement($"10.0.0.{i}", "same@example.com");

            var result = limiter.CheckAndIncrement("10.0.0.99", "same@example.com");

            Assert.False(result.IsAllowed);
            Assert.Equal("email", result.LimitType);
        }

        [Fact]
        public void DifferentIpsAndEmails_AreAllowed()
        {
            var limiter = new InMemoryRegistrationRateLimiter(CreateMonitor());

            for (int i = 0; i < 3; i++)
            {
                var result = limiter.CheckAndIncrement($"10.0.0.{i}", $"user{i}@example.com");
                Assert.True(result.IsAllowed);
            }
        }

        [Fact]
        public void ConfigurationChange_AppliesDynamically()
        {
            var opts = new RegistrationRateLimitOptions
            {
                MaxAttemptsPerIp = 2,
                MaxAttemptsPerEmail = 10,
                WindowInSeconds = 3600,
                RetryAfterInSeconds = 30
            };
            var monitor = new TestOptionsMonitor<RegistrationRateLimitOptions>(opts);
            var limiter = new InMemoryRegistrationRateLimiter(monitor);

            limiter.CheckAndIncrement("1.1.1.1", "a@b.com");
            limiter.CheckAndIncrement("1.1.1.1", "c@d.com");

            // Should be blocked with limit of 2
            var blocked = limiter.CheckAndIncrement("1.1.1.1", "e@f.com");
            Assert.False(blocked.IsAllowed);

            // Raise the limit
            monitor.Set(new RegistrationRateLimitOptions
            {
                MaxAttemptsPerIp = 10,
                MaxAttemptsPerEmail = 10,
                WindowInSeconds = 3600,
                RetryAfterInSeconds = 30
            });

            var allowed = limiter.CheckAndIncrement("1.1.1.1", "g@h.com");
            Assert.True(allowed.IsAllowed);
        }

        [Fact]
        public void ConcurrentRequests_EnforceLimitsConsistently()
        {
            var limiter = new InMemoryRegistrationRateLimiter(CreateMonitor());
            int allowed = 0;
            int blocked = 0;

            Parallel.For(0, 20, i =>
            {
                var result = limiter.CheckAndIncrement("1.2.3.4", $"user{i}@example.com");
                if (result.IsAllowed)
                    Interlocked.Increment(ref allowed);
                else
                    Interlocked.Increment(ref blocked);
            });

            Assert.True(allowed <= 3, $"Expected at most 3 allowed but got {allowed}");
            Assert.True(blocked >= 17, $"Expected at least 17 blocked but got {blocked}");
        }
    }

    internal class TestOptionsMonitor<T> : IOptionsMonitor<T>
    {
        private T _current;

        public TestOptionsMonitor(T initial)
        {
            _current = initial;
        }

        public T CurrentValue => _current;

        public T Get(string? name) => _current;

        public IDisposable? OnChange(Action<T, string?> listener) => null;

        public void Set(T value) => _current = value;
    }
}
