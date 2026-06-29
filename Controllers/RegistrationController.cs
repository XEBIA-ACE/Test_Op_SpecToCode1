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
        /// Register a new user account.
        /// Rate-limited by client IP and canonicalized email.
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
                    Message = "Invalid registration data.",
                    StatusCode = 400
                });
            }

            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            var canonicalEmail = _emailCanonicalizer.Canonicalize(request.Email);

            var result = _rateLimiter.Check(ipAddress, canonicalEmail);

            if (!result.IsAllowed)
            {
                _logger.LogWarning(
                    "Registration rate-limited: dimension={Dimension}, ip={Ip}",
                    result.DeniedBy, ipAddress);

                Response.Headers["Retry-After"] = result.RetryAfterSeconds.ToString();

                return StatusCode(StatusCodes.Status429TooManyRequests, new RateLimitResponse
                {
                    Message = "Too many registration attempts. Please try again later.",
                    RetryAfterSeconds = result.RetryAfterSeconds
                });
            }

            // Record the attempt before proceeding
            _rateLimiter.RecordAttempt(ipAddress, canonicalEmail);

            _logger.LogInformation("Registration accepted for ip={Ip}", ipAddress);

            // Placeholder: actual account creation would happen here.
            return Ok(new
            {
                Message = "Registration successful.",
                Email = request.Email,
                Timestamp = DateTime.UtcNow
            });
        }
    }
}
