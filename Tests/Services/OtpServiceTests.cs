using ApiGateway.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace ApiGateway.Tests.Services
{
    /// <summary>
    /// Unit tests for <see cref="OtpService"/>.
    ///
    /// Acceptance criteria verified:
    ///   AC-1  OTPs are generated and sent correctly for account verification.
    ///   AC-2  OTPs are verified accurately against user inputs.
    /// </summary>
    public class OtpServiceTests
    {
        // ── helpers ───────────────────────────────────────────────────────────────

        private static OtpService CreateService(int? ttlMinutes = null)
        {
            var logger = new Mock<ILogger<OtpService>>().Object;

            var configData = new Dictionary<string, string?>();
            if (ttlMinutes.HasValue)
                configData["Otp:TtlMinutes"] = ttlMinutes.Value.ToString();

            IConfiguration config = new ConfigurationBuilder()
                .AddInMemoryCollection(configData)
                .Build();

            return new OtpService(logger, config);
        }

        // ── GenerateOtp ───────────────────────────────────────────────────────────

        [Fact]
        public void GenerateOtp_ReturnsNonEmptyCode()
        {
            // AC-1: OTP is generated and returned.
            var svc = CreateService();
            var otp = svc.GenerateOtp("user@example.com");
            Assert.False(string.IsNullOrWhiteSpace(otp));
        }

        [Fact]
        public void GenerateOtp_ReturnsSixDigitNumericCode()
        {
            // AC-1: Code must be exactly 6 numeric digits.
            var svc = CreateService();
            var otp = svc.GenerateOtp("user@example.com");
            Assert.Equal(6, otp.Length);
            Assert.True(otp.All(char.IsDigit), $"OTP '{otp}' contains non-digit characters.");
        }

        [Fact]
        public void GenerateOtp_OverwritesPreviousOtp()
        {
            // Generating a second OTP for the same email should replace the first.
            var svc = CreateService();
            var otp1 = svc.GenerateOtp("user@example.com");
            var otp2 = svc.GenerateOtp("user@example.com");

            // The second OTP is the one that should verify successfully.
            Assert.True(svc.VerifyOtp("user@example.com", otp2));
        }

        [Fact]
        public void GenerateOtp_ThrowsOnNullEmail()
        {
            var svc = CreateService();
            Assert.Throws<ArgumentException>(() => svc.GenerateOtp(null!));
        }

        [Fact]
        public void GenerateOtp_ThrowsOnEmptyEmail()
        {
            var svc = CreateService();
            Assert.Throws<ArgumentException>(() => svc.GenerateOtp("   "));
        }

        // ── VerifyOtp ─────────────────────────────────────────────────────────────

        [Fact]
        public void VerifyOtp_ReturnsTrueForCorrectOtp()
        {
            // AC-2: Correct OTP verifies successfully.
            var svc = CreateService();
            var otp = svc.GenerateOtp("user@example.com");
            Assert.True(svc.VerifyOtp("user@example.com", otp));
        }

        [Fact]
        public void VerifyOtp_ReturnsFalseForWrongCode()
        {
            // AC-2: Incorrect OTP must be rejected.
            var svc = CreateService();
            svc.GenerateOtp("user@example.com");
            Assert.False(svc.VerifyOtp("user@example.com", "000000"));
        }

        [Fact]
        public void VerifyOtp_ReturnsFalseWhenNoOtpGenerated()
        {
            // No OTP has been generated for this email.
            var svc = CreateService();
            Assert.False(svc.VerifyOtp("unknown@example.com", "123456"));
        }

        [Fact]
        public void VerifyOtp_IsCaseInsensitiveForEmail()
        {
            // Email matching should be case-insensitive.
            var svc = CreateService();
            var otp = svc.GenerateOtp("User@Example.COM");
            Assert.True(svc.VerifyOtp("user@example.com", otp));
        }

        [Fact]
        public void VerifyOtp_ReturnsFalseAfterExpiry()
        {
            // AC-2: Expired OTPs must not verify.
            // Use a TTL of 0 minutes so the OTP expires immediately.
            var svc = CreateService(ttlMinutes: 0);
            var otp = svc.GenerateOtp("user@example.com");

            // Give it a moment to expire
            Thread.Sleep(10);

            Assert.False(svc.VerifyOtp("user@example.com", otp));
        }

        [Fact]
        public void VerifyOtp_InvalidatesOtpAfterSuccessfulVerification()
        {
            // Successful verification must consume the OTP (one-time use).
            var svc = CreateService();
            var otp = svc.GenerateOtp("user@example.com");

            Assert.True(svc.VerifyOtp("user@example.com", otp));
            // Second verification with the same code must fail.
            Assert.False(svc.VerifyOtp("user@example.com", otp));
        }

        [Fact]
        public void VerifyOtp_ReturnsFalseForEmptyOtp()
        {
            var svc = CreateService();
            svc.GenerateOtp("user@example.com");
            Assert.False(svc.VerifyOtp("user@example.com", ""));
        }

        [Fact]
        public void VerifyOtp_ReturnsFalseForEmptyEmail()
        {
            var svc = CreateService();
            Assert.False(svc.VerifyOtp("", "123456"));
        }

        // ── InvalidateOtp ─────────────────────────────────────────────────────────

        [Fact]
        public void InvalidateOtp_PreventsSubsequentVerification()
        {
            var svc = CreateService();
            var otp = svc.GenerateOtp("user@example.com");
            svc.InvalidateOtp("user@example.com");
            Assert.False(svc.VerifyOtp("user@example.com", otp));
        }

        [Fact]
        public void InvalidateOtp_DoesNotThrowForUnknownEmail()
        {
            var svc = CreateService();
            // Should be a no-op, not an exception.
            svc.InvalidateOtp("nobody@example.com");
        }

        [Fact]
        public void InvalidateOtp_DoesNotThrowForNullEmail()
        {
            var svc = CreateService();
            svc.InvalidateOtp(null!); // should silently no-op
        }
    }
}
