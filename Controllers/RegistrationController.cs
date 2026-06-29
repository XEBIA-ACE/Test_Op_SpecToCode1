using Microsoft.AspNetCore.Mvc;
using ApiGateway.Models;
using ApiGateway.Services;
using ApiGateway.Utilities;

namespace ApiGateway.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class RegistrationController : ControllerBase
    {
        private readonly IRegistrationRateLimiter _rateLimiter;
        private readonly ILogger<RegistrationController> _logger;

        public RegistrationController(
            IRegistrationRateLimiter rateLimiter,
            ILogger<RegistrationController> logger)
        {
            _rateLimiter = rateLimiter;
            _logger = logger;
        }

        [HttpPost("register")]
        [ProducesResponseType(typeof(RegistrationResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status429TooManyRequests)]
        public IActionResult Register([FromBody] RegistrationRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(new ErrorResponse
                {
                    Error = "ValidationError",
                    Message = "Invalid registration data",
                    StatusCode = 400
                });
            }

            var clientIp = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            var canonicalEmail = EmailCanonicalizer.Canonicalize(request.Email);

            var result = _rateLimiter.CheckAndIncrement(clientIp, canonicalEmail);

            if (!result.IsAllowed)
            {
                _logger.LogWarning(
                    "Registration rate limit exceeded. LimitType={LimitType}, IP={ClientIp}",
                    result.LimitType, clientIp);

                Response.Headers["Retry-After"] = result.RetryAfterSeconds.ToString();

                // Generic message to avoid leaking account existence
                return StatusCode(StatusCodes.Status429TooManyRequests, new ErrorResponse
                {
                    Error = "TooManyRequests",
                    Message = "Too many registration attempts. Please try again later.",
                    StatusCode = 429,
                    Details = $"Retry after {result.RetryAfterSeconds} seconds"
                });
            }

            // Downstream account creation would go here.
            // For now, return success to prove the rate-limit gate passed.
            _logger.LogInformation("Registration accepted for IP={ClientIp}", clientIp);

            return Ok(new RegistrationResponse
            {
                Status = "Accepted",
                Message = "Registration request accepted"
            });
        }
    }
}
