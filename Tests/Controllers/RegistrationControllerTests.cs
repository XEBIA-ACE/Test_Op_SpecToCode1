using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using ApiGateway.Controllers;
using ApiGateway.Models;
using ApiGateway.Services;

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

            _controller = new RegistrationController(
                _mockRateLimiter.Object,
                _mockCanonicalizer.Object,
                _mockLogger.Object);

            // Set up a default HttpContext with a remote IP
            var httpContext = new DefaultHttpContext();
            httpContext.Connection.RemoteIpAddress = IPAddress.Parse("192.168.1.1");
            _controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext
            };
        }

        [Fact]
        public void Register_ValidRequest_Returns200()
        {
            var request = new RegistrationRequest { Email = "user@example.com", Password = "SecurePass1!" };
            _mockCanonicalizer.Setup(c => c.Canonicalize(request.Email)).Returns("user@example.com");
            _mockRateLimiter.Setup(r => r.Check(It.IsAny<string>(), "user@example.com"))
                .Returns(new RateLimitResult(true, RateLimitDimension.None, 0));

            var result = _controller.Register(request);

            var okResult = Assert.IsType<OkObjectResult>(result);
            Assert.NotNull(okResult.Value);
            _mockRateLimiter.Verify(r => r.Record(It.IsAny<string>(), "user@example.com"), Times.Once);
        }

        [Fact]
        public void Register_RateLimitedByIp_Returns429WithRetryAfter()
        {
            var request = new RegistrationRequest { Email = "user@example.com", Password = "SecurePass1!" };
            _mockCanonicalizer.Setup(c => c.Canonicalize(request.Email)).Returns("user@example.com");
            _mockRateLimiter.Setup(r => r.Check(It.IsAny<string>(), "user@example.com"))
                .Returns(new RateLimitResult(false, RateLimitDimension.Ip, 60));

            var result = _controller.Register(request);

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status429TooManyRequests, objectResult.StatusCode);

            var body = Assert.IsType<RateLimitResponse>(objectResult.Value);
            Assert.Equal(60, body.RetryAfterSeconds);

            Assert.Equal("60", _controller.Response.Headers["Retry-After"].ToString());

            // Account creation must NOT be called
            _mockRateLimiter.Verify(r => r.Record(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public void Register_RateLimitedByEmail_Returns429()
        {
            var request = new RegistrationRequest { Email = "user@example.com", Password = "SecurePass1!" };
            _mockCanonicalizer.Setup(c => c.Canonicalize(request.Email)).Returns("user@example.com");
            _mockRateLimiter.Setup(r => r.Check(It.IsAny<string>(), "user@example.com"))
                .Returns(new RateLimitResult(false, RateLimitDimension.Email, 30));

            var result = _controller.Register(request);

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status429TooManyRequests, objectResult.StatusCode);
            _mockRateLimiter.Verify(r => r.Record(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public void Register_ThrottledResponse_DoesNotLeakAccountExistence()
        {
            var request = new RegistrationRequest { Email = "existing@example.com", Password = "SecurePass1!" };
            _mockCanonicalizer.Setup(c => c.Canonicalize(request.Email)).Returns("existing@example.com");
            _mockRateLimiter.Setup(r => r.Check(It.IsAny<string>(), "existing@example.com"))
                .Returns(new RateLimitResult(false, RateLimitDimension.Email, 60));

            var result = _controller.Register(request);
            var objectResult = Assert.IsType<ObjectResult>(result);
            var body = Assert.IsType<RateLimitResponse>(objectResult.Value);

            // Must NOT contain any account-existence hint
            Assert.DoesNotContain("exist", body.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("already", body.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Register_InvalidModel_Returns400()
        {
            _controller.ModelState.AddModelError("Email", "Required");
            var request = new RegistrationRequest { Email = "", Password = "" };

            var result = _controller.Register(request);

            var badRequest = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Equal(400, badRequest.StatusCode);
        }
    }
}
