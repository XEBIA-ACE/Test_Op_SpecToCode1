using Microsoft.AspNetCore.Mvc;
using ApiGateway.Models;
using ApiGateway.Services;

namespace ApiGateway.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class RegistrationController : ControllerBase
    {
        private readonly IRegistrationRateLimiter _rateLimiter;
        private readonly IEmailCanonicalizer _emailCanonicalizer;
        private readonly ILogger<RegistrationController> _logger;

        public RegistrationController(
            IRegistrationRateLimiter rateLimiter,
            IEmailCanonicalizer emailCanonicalizer,
            ILogger<RegistrationController> logger)
        {
            _rateLimiter = rateLimiter;
            _emailCanonicalizer = emailCanonicalizer;
            _logger = logger;
        }

        /// <summary>
        /// Register a new user account. Rate-limited by IP and canonicalized email.
        /// </summary>
        [HttpPost]
        [ProducesResponseType(typeof(object), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(typeof(RateLimitResponse), StatusCodes.Status429TooManyRequests)]
        public IActionResult Register([FromBody] RegistrationRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(new ErrorResponse
                {
                    Error = "ValidationError",
                    Message = "Invalid registration payload.",
                    StatusCode = 400
                });
            }

            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            var canonicalEmail = _emailCanonicalizer.Canonicalize(request.Email);

            // Evaluate rate-limit rules BEFORE any account-creation logic
            var result = _rateLimiter.Check(ipAddress, canonicalEmail);
            if (!result.IsAllowed)
            {
                _logger.LogWarning(
                    "Registration rate-limited: dimension={Dimension}, ip={Ip}, email={Email}",
                    result.BlockedBy, ipAddress, canonicalEmail);

                Response.Headers["Retry-After"] = result.RetryAfterSeconds.ToString();

                // Generic message — must not leak account existence
                return StatusCode(StatusCodes.Status429TooManyRequests, new RateLimitResponse
                {
                    RetryAfterSeconds = result.RetryAfterSeconds
                });
            }

            // Record the attempt for future rate-limit checks
            _rateLimiter.Record(ipAddress, canonicalEmail);

            // --- downstream account creation would go here ---
            _logger.LogInformation("Registration accepted for ip={Ip}", ipAddress);

            return Ok(new
            {
                Message = "Registration successful. Please check your email to verify your account.",
                Timestamp = DateTime.UtcNow
            });
        }
    }
}
