using Microsoft.Extensions.Options;
using Moq;
using Xunit;
using ApiGateway.Configuration;
using ApiGateway.Services;

namespace ApiGateway.Tests.Services
{
    public class RegistrationRateLimiterTests : IDisposable
    {
        private readonly RateLimitSettings _settings;
        private readonly Mock<IOptionsMonitor<RateLimitSettings>> _monitor;
        private readonly RegistrationRateLimiter _limiter;

        public RegistrationRateLimiterTests()
        {
            _settings = new RateLimitSettings
            {
                MaxAttemptsPerIp = 3,
                MaxAttemptsPerEmail = 2,
                WindowSeconds = 3600,
                RetryAfterSeconds = 60
            };

            _monitor = new Mock<IOptionsMonitor<RateLimitSettings>>();
            _monitor.Setup(m => m.CurrentValue).Returns(_settings);

            _limiter = new RegistrationRateLimiter(_monitor.Object);
        }

        [Fact]
        public void Check_AllowsFirstAttempt()
        {
            var result = _limiter.Check("1.2.3.4", "user@example.com");
            Assert.True(result.IsAllowed);
        }

        [Fact]
        public void Check_AllowsUpToIpThreshold()
        {
            for (int i = 0; i < _settings.MaxAttemptsPerIp; i++)
            {
                var r = _limiter.Check("1.2.3.4", $"user{i}@example.com");
                Assert.True(r.IsAllowed);
                _limiter.RecordAttempt("1.2.3.4", $"user{i}@example.com");
            }
        }

        [Fact]
        public void Check_DeniesWhenIpThresholdExceeded()
        {
            for (int i = 0; i < _settings.MaxAttemptsPerIp; i++)
            {
                _limiter.RecordAttempt("1.2.3.4", $"user{i}@example.com");
            }

            var result = _limiter.Check("1.2.3.4", "new@example.com");
            Assert.False(result.IsAllowed);
            Assert.Equal(RateLimitDimension.Ip, result.DeniedBy);
            Assert.Equal(_settings.RetryAfterSeconds, result.RetryAfterSeconds);
        }

        [Fact]
        public void Check_DeniesWhenEmailThresholdExceeded()
        {
            for (int i = 0; i < _settings.MaxAttemptsPerEmail; i++)
            {
                _limiter.RecordAttempt($"10.0.0.{i}", "same@example.com");
            }

            var result = _limiter.Check("10.0.0.99", "same@example.com");
            Assert.False(result.IsAllowed);
            Assert.Equal(RateLimitDimension.Email, result.DeniedBy);
        }

        [Fact]
        public void Check_IpCheckBeforeEmailCheck()
        {
            // Exhaust both IP and email limits
            for (int i = 0; i < _settings.MaxAttemptsPerIp; i++)
            {
                _limiter.RecordAttempt("1.2.3.4", "same@example.com");
            }

            var result = _limiter.Check("1.2.3.4", "same@example.com");
            Assert.False(result.IsAllowed);
            // IP check runs first
            Assert.Equal(RateLimitDimension.Ip, result.DeniedBy);
        }

        [Fact]
        public void Check_DifferentIpsAreIndependent()
        {
            for (int i = 0; i < _settings.MaxAttemptsPerIp; i++)
            {
                _limiter.RecordAttempt("1.2.3.4", $"u{i}@example.com");
            }

            var result = _limiter.Check("5.6.7.8", "new@example.com");
            Assert.True(result.IsAllowed);
        }

        [Fact]
        public void Check_DifferentEmailsAreIndependent()
        {
            for (int i = 0; i < _settings.MaxAttemptsPerEmail; i++)
            {
                _limiter.RecordAttempt($"10.0.0.{i}", "a@example.com");
            }

            var result = _limiter.Check("10.0.0.99", "b@example.com");
            Assert.True(result.IsAllowed);
        }

        [Fact]
        public void Check_RespectsConfigReload()
        {
            for (int i = 0; i < 3; i++)
            {
                _limiter.RecordAttempt("1.2.3.4", $"u{i}@example.com");
            }

            // Currently denied at MaxAttemptsPerIp=3
            Assert.False(_limiter.Check("1.2.3.4", "new@example.com").IsAllowed);

            // Increase the limit dynamically
            var relaxed = new RateLimitSettings
            {
                MaxAttemptsPerIp = 10,
                MaxAttemptsPerEmail = 10,
                WindowSeconds = 3600,
                RetryAfterSeconds = 30
            };
            _monitor.Setup(m => m.CurrentValue).Returns(relaxed);

            var result = _limiter.Check("1.2.3.4", "new@example.com");
            Assert.True(result.IsAllowed);
        }

        [Fact]
        public async Task Check_ConcurrentAccessIsSafe()
        {
            var tasks = new List<Task>();
            for (int i = 0; i < 100; i++)
            {
                var index = i;
                tasks.Add(Task.Run(() =>
                {
                    _limiter.RecordAttempt($"10.0.0.{index % 5}", $"user{index % 10}@example.com");
                    _limiter.Check($"10.0.0.{index % 5}", $"user{index % 10}@example.com");
                }));
            }

            await Task.WhenAll(tasks);
            // No exceptions thrown = pass
        }

        public void Dispose()
        {
            _limiter.Dispose();
        }
    }
}
