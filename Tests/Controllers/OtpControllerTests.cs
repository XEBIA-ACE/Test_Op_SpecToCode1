using ApiGateway.Controllers;
using ApiGateway.Models;
using ApiGateway.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace ApiGateway.Tests.Controllers
{
    /// <summary>
    /// Unit tests for the OTP endpoints on <see cref="AuthController"/>.
    ///
    /// Acceptance criteria verified:
    ///   AC-1  OTPs are generated and sent correctly for account verification.
    ///   AC-2  OTPs are verified accurately against user inputs.
    /// </summary>
    public class OtpControllerTests
    {
        // ── fixtures ──────────────────────────────────────────────────────────────

        private readonly Mock<IOtpService> _otpServiceMock;
        private readonly AuthController _controller;

        public OtpControllerTests()
        {
            _otpServiceMock = new Mock<IOtpService>();

            var configMock = new Mock<IConfiguration>();
            var loggerMock = new Mock<ILogger<AuthController>>();

            _controller = new AuthController(configMock.Object, loggerMock.Object, _otpServiceMock.Object);
        }

        // ── SendOtp ───────────────────────────────────────────────────────────────

        [Fact]
        public void SendOtp_ReturnsOk_WhenEmailIsValid()
        {
            // AC-1: OTP is generated and the endpoint reports success.
            _otpServiceMock.Setup(s => s.GenerateOtp("user@example.com")).Returns("123456");

            var result = _controller.SendOtp(new OtpRequest { Email = "user@example.com" });

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Assert.IsType<OtpResponse>(ok.Value);
            Assert.True(body.Success);
            _otpServiceMock.Verify(s => s.GenerateOtp("user@example.com"), Times.Once);
        }

        [Fact]
        public void SendOtp_ReturnsBadRequest_WhenModelStateIsInvalid()
        {
            // Simulate a model-validation failure (e.g. missing email).
            _controller.ModelState.AddModelError("Email", "Email is required.");

            var result = _controller.SendOtp(new OtpRequest { Email = "" });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var body = Assert.IsType<ErrorResponse>(bad.Value);
            Assert.Equal("ValidationFailed", body.Error);
        }

        [Fact]
        public void SendOtp_Returns500_WhenServiceThrowsUnexpectedException()
        {
            _otpServiceMock
                .Setup(s => s.GenerateOtp(It.IsAny<string>()))
                .Throws(new InvalidOperationException("storage failure"));

            var result = _controller.SendOtp(new OtpRequest { Email = "user@example.com" });

            var serverError = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, serverError.StatusCode);
        }

        [Fact]
        public void SendOtp_ReturnsBadRequest_WhenServiceThrowsArgumentException()
        {
            _otpServiceMock
                .Setup(s => s.GenerateOtp(It.IsAny<string>()))
                .Throws(new ArgumentException("Email must not be empty."));

            var result = _controller.SendOtp(new OtpRequest { Email = "user@example.com" });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var body = Assert.IsType<ErrorResponse>(bad.Value);
            Assert.Equal("InvalidRequest", body.Error);
        }

        // ── VerifyOtp ─────────────────────────────────────────────────────────────

        [Fact]
        public void VerifyOtp_ReturnsOk_WhenOtpIsCorrect()
        {
            // AC-2: Correct OTP → 200 OK with success flag.
            _otpServiceMock
                .Setup(s => s.VerifyOtp("user@example.com", "123456"))
                .Returns(true);

            var result = _controller.VerifyOtp(new OtpVerifyRequest
            {
                Email = "user@example.com",
                Otp = "123456"
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Assert.IsType<OtpResponse>(ok.Value);
            Assert.True(body.Success);
        }

        [Fact]
        public void VerifyOtp_ReturnsBadRequest_WhenOtpIsIncorrect()
        {
            // AC-2: Wrong OTP → 400 Bad Request.
            _otpServiceMock
                .Setup(s => s.VerifyOtp("user@example.com", "000000"))
                .Returns(false);

            var result = _controller.VerifyOtp(new OtpVerifyRequest
            {
                Email = "user@example.com",
                Otp = "000000"
            });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var body = Assert.IsType<ErrorResponse>(bad.Value);
            Assert.Equal("OtpVerificationFailed", body.Error);
        }

        [Fact]
        public void VerifyOtp_ReturnsBadRequest_WhenModelStateIsInvalid()
        {
            _controller.ModelState.AddModelError("Otp", "OTP must be exactly 6 digits.");

            var result = _controller.VerifyOtp(new OtpVerifyRequest
            {
                Email = "user@example.com",
                Otp = "12"   // too short — validation already failed
            });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var body = Assert.IsType<ErrorResponse>(bad.Value);
            Assert.Equal("ValidationFailed", body.Error);
        }

        [Fact]
        public void VerifyOtp_Returns500_WhenServiceThrowsUnexpectedException()
        {
            _otpServiceMock
                .Setup(s => s.VerifyOtp(It.IsAny<string>(), It.IsAny<string>()))
                .Throws(new InvalidOperationException("storage failure"));

            var result = _controller.VerifyOtp(new OtpVerifyRequest
            {
                Email = "user@example.com",
                Otp = "123456"
            });

            var serverError = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, serverError.StatusCode);
        }
    }
}
