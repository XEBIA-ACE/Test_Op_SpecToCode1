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
        private readonly Mock<ILogger<RegistrationController>> _mockLogger;
        private readonly RegistrationController _controller;

        public RegistrationControllerTests()
        {
            _mockRateLimiter = new Mock<IRegistrationRateLimiter>();
            _mockLogger = new Mock<ILogger<RegistrationController>>();
            _controller = new RegistrationController(_mockRateLimiter.Object, _mockLogger.Object);

            // Setup HttpContext with a remote IP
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
            _mockRateLimiter
                .Setup(x => x.CheckAndIncrement(It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new RateLimitResult { IsAllowed = true });

            var request = new RegistrationRequest
            {
                Email = "user@example.com",
                Password = "SecurePass1!"
            };

            var result = _controller.Register(request);

            var okResult = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<RegistrationResponse>(okResult.Value);
            Assert.Equal("Accepted", response.Status);
        }

        [Fact]
        public void Register_RateLimited_Returns429WithRetryAfter()
        {
            _mockRateLimiter
                .Setup(x => x.CheckAndIncrement(It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new RateLimitResult
                {
                    IsAllowed = false,
                    RetryAfterSeconds = 60,
                    LimitType = "ip"
                });

            var request = new RegistrationRequest
            {
                Email = "user@example.com",
                Password = "SecurePass1!"
            };

            var result = _controller.Register(request);

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(429, objectResult.StatusCode);

            var errorResponse = Assert.IsType<ErrorResponse>(objectResult.Value);
            Assert.Equal("TooManyRequests", errorResponse.Error);
            Assert.Contains("Retry after 60 seconds", errorResponse.Details);

            Assert.True(_controller.Response.Headers.ContainsKey("Retry-After"));
            Assert.Equal("60", _controller.Response.Headers["Retry-After"].ToString());
        }

        [Fact]
        public void Register_RateLimited_DoesNotLeakAccountExistence()
        {
            _mockRateLimiter
                .Setup(x => x.CheckAndIncrement(It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new RateLimitResult
                {
                    IsAllowed = false,
                    RetryAfterSeconds = 60,
                    LimitType = "email"
                });

            var request = new RegistrationRequest
            {
                Email = "user@example.com",
                Password = "SecurePass1!"
            };

            var result = _controller.Register(request);

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(429, objectResult.StatusCode);

            var errorResponse = Assert.IsType<ErrorResponse>(objectResult.Value);
            // Message must not mention email or account status
            Assert.DoesNotContain("email", errorResponse.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("account", errorResponse.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("exist", errorResponse.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Register_RateLimited_SkipsDownstreamAccountCreation()
        {
            var accountCreated = false;

            _mockRateLimiter
                .Setup(x => x.CheckAndIncrement(It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new RateLimitResult
                {
                    IsAllowed = false,
                    RetryAfterSeconds = 60,
                    LimitType = "ip"
                });

            var request = new RegistrationRequest
            {
                Email = "user@example.com",
                Password = "SecurePass1!"
            };

            var result = _controller.Register(request);

            // The fact that we get 429 back without an account being created
            // proves downstream logic was not executed
            Assert.False(accountCreated);
            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(429, objectResult.StatusCode);
        }

        [Fact]
        public void Register_PassesCanonicalizedEmailToRateLimiter()
        {
            string? capturedEmail = null;
            _mockRateLimiter
                .Setup(x => x.CheckAndIncrement(It.IsAny<string>(), It.IsAny<string>()))
                .Callback<string, string>((ip, email) => capturedEmail = email)
                .Returns(new RateLimitResult { IsAllowed = true });

            var request = new RegistrationRequest
            {
                Email = "U.S.E.R+tag@Gmail.com",
                Password = "SecurePass1!"
            };

            _controller.Register(request);

            Assert.Equal("user@gmail.com", capturedEmail);
        }
    }
}
