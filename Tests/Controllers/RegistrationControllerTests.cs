using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using ApiGateway.Controllers;
using ApiGateway.Models;
using ApiGateway.Services;
using System.Net;

namespace ApiGateway.Tests.Controllers
{
    public class RegistrationControllerTests
    {
        private readonly Mock<IRegistrationRateLimiter> _mockRateLimiter;
        private readonly Mock<IEmailCanonicalizer> _mockCanonicalizer;
        private readonly Mock<ILogger<RegistrationController>> _mockLogger;
        private readonly RegistrationController _controller;

        public RegistrationControllerTests()
        {
            _mockRateLimiter = new Mock<IRegistrationRateLimiter>();
            _mockCanonicalizer = new Mock<IEmailCanonicalizer>();
            _mockLogger = new Mock<ILogger<RegistrationController>>();

            _mockCanonicalizer
                .Setup(c => c.Canonicalize(It.IsAny<string>()))
                .Returns((string e) => e.ToLowerInvariant());

            _mockRateLimiter
                .Setup(r => r.Check(It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new RateLimitResult { IsAllowed = true });

            _controller = new RegistrationController(
                _mockRateLimiter.Object,
                _mockCanonicalizer.Object,
                _mockLogger.Object);

            // Set up HttpContext with a remote IP
            var httpContext = new DefaultHttpContext();
            httpContext.Connection.RemoteIpAddress = IPAddress.Parse("192.168.1.1");
            _controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext
            };
        }

        [Fact]
        public void Register_ValidRequest_ReturnsOk()
        {
            var request = new RegistrationRequest
            {
                Email = "user@example.com",
                Password = "StrongP@ss1"
            };

            var result = _controller.Register(request);

            var ok = Assert.IsType<OkObjectResult>(result);
            Assert.NotNull(ok.Value);
            _mockRateLimiter.Verify(r => r.RecordAttempt("192.168.1.1", "user@example.com"), Times.Once);
        }

        [Fact]
        public void Register_RateLimitedByIp_Returns429WithRetryAfter()
        {
            _mockRateLimiter
                .Setup(r => r.Check(It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new RateLimitResult
                {
                    IsAllowed = false,
                    DeniedBy = RateLimitDimension.Ip,
                    RetryAfterSeconds = 60
                });

            var request = new RegistrationRequest
            {
                Email = "user@example.com",
                Password = "StrongP@ss1"
            };

            var result = _controller.Register(request);

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(429, objectResult.StatusCode);

            var body = Assert.IsType<RateLimitResponse>(objectResult.Value);
            Assert.Equal(60, body.RetryAfterSeconds);

            // Account creation must not execute
            _mockRateLimiter.Verify(r => r.RecordAttempt(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public void Register_RateLimitedByEmail_Returns429()
        {
            _mockRateLimiter
                .Setup(r => r.Check(It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new RateLimitResult
                {
                    IsAllowed = false,
                    DeniedBy = RateLimitDimension.Email,
                    RetryAfterSeconds = 120
                });

            var request = new RegistrationRequest
            {
                Email = "user@example.com",
                Password = "StrongP@ss1"
            };

            var result = _controller.Register(request);

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(429, objectResult.StatusCode);

            // No account creation
            _mockRateLimiter.Verify(r => r.RecordAttempt(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public void Register_DoesNotLeakAccountExistence()
        {
            // Whether account exists or not, 429 message is generic
            _mockRateLimiter
                .Setup(r => r.Check(It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new RateLimitResult
                {
                    IsAllowed = false,
                    DeniedBy = RateLimitDimension.Email,
                    RetryAfterSeconds = 60
                });

            var result = _controller.Register(new RegistrationRequest
            {
                Email = "existing@example.com",
                Password = "StrongP@ss1"
            });

            var objectResult = Assert.IsType<ObjectResult>(result);
            var body = Assert.IsType<RateLimitResponse>(objectResult.Value);
            Assert.DoesNotContain("exist", body.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("account", body.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Register_CanonicalizesEmailBeforeCheck()
        {
            var request = new RegistrationRequest
            {
                Email = "User+Tag@Gmail.com",
                Password = "StrongP@ss1"
            };

            _controller.Register(request);

            _mockCanonicalizer.Verify(c => c.Canonicalize("User+Tag@Gmail.com"), Times.Once);
        }

        [Fact]
        public void Register_SetsRetryAfterHeader()
        {
            _mockRateLimiter
                .Setup(r => r.Check(It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new RateLimitResult
                {
                    IsAllowed = false,
                    DeniedBy = RateLimitDimension.Ip,
                    RetryAfterSeconds = 45
                });

            var request = new RegistrationRequest
            {
                Email = "user@example.com",
                Password = "StrongP@ss1"
            };

            _controller.Register(request);

            Assert.True(_controller.Response.Headers.ContainsKey("Retry-After"));
            Assert.Equal("45", _controller.Response.Headers["Retry-After"].ToString());
        }
    }
}
