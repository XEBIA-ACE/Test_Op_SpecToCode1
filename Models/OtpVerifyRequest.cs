using System.ComponentModel.DataAnnotations;

namespace ApiGateway.Models
{
    /// <summary>
    /// Request body for the "verify OTP" endpoint.
    /// The caller provides the email address and the OTP code that was previously
    /// sent to that address so the server can confirm account ownership.
    /// </summary>
    public class OtpVerifyRequest
    {
        /// <summary>
        /// The email address the OTP was issued for.
        /// </summary>
        [Required(ErrorMessage = "Email is required.")]
        [EmailAddress(ErrorMessage = "A valid email address is required.")]
        public string Email { get; set; } = string.Empty;

        /// <summary>
        /// The OTP code supplied by the user.
        /// </summary>
        [Required(ErrorMessage = "OTP code is required.")]
        [StringLength(6, MinimumLength = 6, ErrorMessage = "OTP must be exactly 6 digits.")]
        [RegularExpression(@"^\d{6}$", ErrorMessage = "OTP must consist of exactly 6 numeric digits.")]
        public string Otp { get; set; } = string.Empty;
    }
}
