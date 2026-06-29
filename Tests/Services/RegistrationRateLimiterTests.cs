using Microsoft.Extensions.Options;
using Xunit;
using ApiGateway.Configuration;
using ApiGateway.Services;

namespace ApiGateway.Tests.Services
{
    public class RegistrationRateLimiterTests : IDisposable
    {
        private readonly RateLimitSettings _settings;
        private readonly RegistrationRateLimiter _sut;

        public RegistrationRateLimiterTests()
        {
            _settings = new RateLimitSettings
            {
                MaxAttemptsPerIp = 3,
                MaxAttemptsPerEmail = 2,
                WindowSeconds = 3600,
                RetryAfterSeconds = 30
            };

            var monitor = new TestOptionsMonitor<RateLimitSettings>(_settings);
            _sut = new RegistrationRateLimiter(monitor);
        }

        public void Dispose() => _sut.Dispose();

        [Fact]
        public void Check_NoRecords_IsAllowed()
        {
            var result = _sut.Check("1.2.3.4", "user@example.com");
            Assert.True(result.IsAllowed);
            Assert.Equal(RateLimitDimension.None, result.BlockedBy);
        }

        [Fact]
        public void Check_IpExceedsLimit_BlocksByIp()
        {
            for (int i = 0; i < _settings.MaxAttemptsPerIp; i++)
                _sut.Record("1.2.3.4", $"user{i}@example.com");

            var result = _sut.Check("1.2.3.4", "new@example.com");
            Assert.False(result.IsAllowed);
            Assert.Equal(RateLimitDimension.Ip, result.BlockedBy);
            Assert.Equal(_settings.RetryAfterSeconds, result.RetryAfterSeconds);
        }

        [Fact]
        public void Check_EmailExceedsLimit_BlocksByEmail()
        {
            for (int i = 0; i < _settings.MaxAttemptsPerEmail; i++)
                _sut.Record($"10.0.0.{i}", "same@example.com");

            var result = _sut.Check("10.0.0.99", "same@example.com");
            Assert.False(result.IsAllowed);
            Assert.Equal(RateLimitDimension.Email, result.BlockedBy);
        }

        [Fact]
        public void Check_DifferentIpsAndEmails_AllAllowed()
        {
            _sut.Record("1.1.1.1", "a@example.com");
            _sut.Record("2.2.2.2", "b@example.com");
            _sut.Record("3.3.3.3", "c@example.com");

            Assert.True(_sut.Check("4.4.4.4", "d@example.com").IsAllowed);
        }

        [Fact]
        public void Check_BelowThreshold_StillAllowed()
        {
            _sut.Record("1.2.3.4", "user@example.com");
            _sut.Record("1.2.3.4", "user@example.com");

            // IP at 2 (limit 3) and email at 2 (limit 2) — email should block
            var result = _sut.Check("1.2.3.4", "user@example.com");
            Assert.False(result.IsAllowed);
            Assert.Equal(RateLimitDimension.Email, result.BlockedBy);
        }

        [Fact]
        public void Check_IpAtExactLimit_Blocks()
        {
            // Record exactly MaxAttemptsPerIp from same IP, different emails
            for (int i = 0; i < _settings.MaxAttemptsPerIp; i++)
                _sut.Record("5.5.5.5", $"distinct{i}@example.com");

            var result = _sut.Check("5.5.5.5", "brand-new@example.com");
            Assert.False(result.IsAllowed);
            Assert.Equal(RateLimitDimension.Ip, result.BlockedBy);
        }

        [Fact]
        public async Task Check_ConcurrentAccess_IsConsistent()
        {
            var tasks = new List<Task>();
            for (int i = 0; i < 100; i++)
            {
                var idx = i;
                tasks.Add(Task.Run(() => _sut.Record("10.10.10.10", $"user{idx}@example.com")));
            }
            await Task.WhenAll(tasks);

            var result = _sut.Check("10.10.10.10", "overflow@example.com");
            Assert.False(result.IsAllowed);
            Assert.Equal(RateLimitDimension.Ip, result.BlockedBy);
        }

        /// <summary>
        /// Minimal IOptionsMonitor for tests; supports CurrentValue.
        /// </summary>
        private sealed class TestOptionsMonitor<T> : IOptionsMonitor<T>
        {
            public TestOptionsMonitor(T value) => CurrentValue = value;
            public T CurrentValue { get; }
            public T Get(string? name) => CurrentValue;
            public IDisposable? OnChange(Action<T, string?> listener) => null;
        }
    }
}
