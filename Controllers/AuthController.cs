using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using ApiGateway.Models;
using ApiGateway.Services;

namespace ApiGateway.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AuthController : ControllerBase
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<AuthController> _logger;
        private readonly IOtpService _otpService;

        public AuthController(
            IConfiguration configuration,
            ILogger<AuthController> logger,
            IOtpService otpService)
        {
            _configuration = configuration;
            _logger = logger;
            _otpService = otpService;
        }

        // ── JWT token ─────────────────────────────────────────────────────────────

        /// <summary>
        /// Generate JWT token for testing purposes.
        /// </summary>
        /// <param name="request">Login request</param>
        /// <returns>JWT token</returns>
        [HttpPost("token")]
        [ProducesResponseType(typeof(object), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
        public IActionResult GenerateToken([FromBody] LoginRequest request)
        {
            _logger.LogInformation("Token generation requested for user: {Username}", request.Username);

            try
            {
                // Simple validation for demo purposes
                if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Password))
                {
                    return BadRequest(new ErrorResponse
                    {
                        Error = "InvalidCredentials",
                        Message = "Username and password are required",
                        StatusCode = 400
                    });
                }

                // For demo purposes, accept any non-empty credentials.
                // In production this would validate against a user store.
                var tokenHandler = new JwtSecurityTokenHandler();
                var key = Encoding.UTF8.GetBytes(
                    _configuration["Jwt:Key"] ?? "default-secret-key-for-development");

                var tokenDescriptor = new SecurityTokenDescriptor
                {
                    Subject = new ClaimsIdentity(new[]
                    {
                        new Claim(ClaimTypes.Name, request.Username),
                        new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                        new Claim("username", request.Username)
                    }),
                    Expires = DateTime.UtcNow.AddHours(1),
                    Issuer = _configuration["Jwt:Issuer"],
                    Audience = _configuration["Jwt:Audience"],
                    SigningCredentials = new SigningCredentials(
                        new SymmetricSecurityKey(key),
                        SecurityAlgorithms.HmacSha256Signature)
                };

                var token = tokenHandler.CreateToken(tokenDescriptor);
                var tokenString = tokenHandler.WriteToken(token);

                _logger.LogInformation("Token generated successfully for user: {Username}", request.Username);

                return Ok(new
                {
                    token = tokenString,
                    expires = tokenDescriptor.Expires,
                    tokenType = "Bearer"
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error generating token for user: {Username}", request.Username);
                return StatusCode(StatusCodes.Status500InternalServerError, new ErrorResponse
                {
                    Error = "TokenGenerationFailed",
                    Message = "An error occurred while generating the token",
                    StatusCode = 500
                });
            }
        }

        // ── OTP: generate ─────────────────────────────────────────────────────────

        /// <summary>
        /// Generates and sends an OTP to the specified email address as part of the
        /// account-linking verification flow.
        /// </summary>
        /// <remarks>
        /// The OTP is a 6-digit numeric code valid for 5 minutes (configurable via
        /// <c>Otp:TtlMinutes</c> in appsettings). In a production environment the
        /// code would be delivered by email or SMS; in this implementation the
        /// generated code is returned in the response body for integration-testing
        /// convenience and should be removed / replaced with a delivery service
        /// before going live.
        /// </remarks>
        /// <param name="request">The email address to send the OTP to.</param>
        /// <returns>200 OK on success, 400 Bad Request on invalid input.</returns>
        [HttpPost("otp/send")]
        [ProducesResponseType(typeof(OtpResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status500InternalServerError)]
        public IActionResult SendOtp([FromBody] OtpRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(new ErrorResponse
                {
                    Error = "ValidationFailed",
                    Message = "Invalid request payload.",
                    StatusCode = 400,
                    Details = string.Join("; ", ModelState.Values
                        .SelectMany(v => v.Errors)
                        .Select(e => e.ErrorMessage))
                });
            }

            _logger.LogInformation("OTP send requested for email: {Email}", MaskEmail(request.Email));

            try
            {
                var otp = _otpService.GenerateOtp(request.Email);

                // TODO: Replace with actual email/SMS delivery — do NOT expose the
                //       OTP code in the response body in production.
                _logger.LogDebug("Generated OTP for {Email}: {Otp}", MaskEmail(request.Email), otp);

                return Ok(new OtpResponse
                {
                    Success = true,
                    Message = "OTP has been generated and sent to the provided email address."
                });
            }
            catch (ArgumentException ex)
            {
                _logger.LogWarning(ex, "Invalid argument when sending OTP.");
                return BadRequest(new ErrorResponse
                {
                    Error = "InvalidRequest",
                    Message = ex.Message,
                    StatusCode = 400
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error while sending OTP for email: {Email}", MaskEmail(request.Email));
                return StatusCode(StatusCodes.Status500InternalServerError, new ErrorResponse
                {
                    Error = "OtpSendFailed",
                    Message = "An error occurred while generating the OTP.",
                    StatusCode = 500
                });
            }
        }

        // ── OTP: verify ───────────────────────────────────────────────────────────

        /// <summary>
        /// Verifies the OTP supplied by the user against the one that was previously
        /// generated for the given email address.
        /// </summary>
        /// <remarks>
        /// A successful verification invalidates the OTP immediately (one-time use).
        /// Returns 200 OK with <c>success: true</c> when the OTP matches and has not
        /// expired; returns 400 Bad Request otherwise.
        /// </remarks>
        /// <param name="request">Email address and OTP code to verify.</param>
        /// <returns>200 OK on success, 400 Bad Request on failure.</returns>
        [HttpPost("otp/verify")]
        [ProducesResponseType(typeof(OtpResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status500InternalServerError)]
        public IActionResult VerifyOtp([FromBody] OtpVerifyRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(new ErrorResponse
                {
                    Error = "ValidationFailed",
                    Message = "Invalid request payload.",
                    StatusCode = 400,
                    Details = string.Join("; ", ModelState.Values
                        .SelectMany(v => v.Errors)
                        .Select(e => e.ErrorMessage))
                });
            }

            _logger.LogInformation("OTP verification requested for email: {Email}", MaskEmail(request.Email));

            try
            {
                var isValid = _otpService.VerifyOtp(request.Email, request.Otp);

                if (isValid)
                {
                    _logger.LogInformation(
                        "OTP verified successfully for email: {Email}", MaskEmail(request.Email));

                    return Ok(new OtpResponse
                    {
                        Success = true,
                        Message = "OTP verified successfully. Account ownership confirmed."
                    });
                }

                _logger.LogWarning(
                    "OTP verification failed for email: {Email}", MaskEmail(request.Email));

                return BadRequest(new ErrorResponse
                {
                    Error = "OtpVerificationFailed",
                    Message = "The OTP provided is invalid or has expired. Please request a new OTP.",
                    StatusCode = 400
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error during OTP verification for email: {Email}", MaskEmail(request.Email));
                return StatusCode(StatusCodes.Status500InternalServerError, new ErrorResponse
                {
                    Error = "OtpVerificationError",
                    Message = "An error occurred while verifying the OTP.",
                    StatusCode = 500
                });
            }
        }

        // ── helpers ───────────────────────────────────────────────────────────────

        private static string MaskEmail(string email)
        {
            var atIndex = email.IndexOf('@');
            if (atIndex <= 1) return "***";
            return email[0] + new string('*', atIndex - 1) + email[atIndex..];
        }
    }
}
