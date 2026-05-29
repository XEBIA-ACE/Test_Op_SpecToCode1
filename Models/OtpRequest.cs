using System.ComponentModel.DataAnnotations;

namespace ApiGateway.Models
{
    /// <summary>
    /// Request body for the "send OTP" endpoint.
    /// The caller provides the email address for which an OTP should be generated
    /// and delivered as part of the account-linking verification flow.
    /// </summary>
    public class OtpRequest
    {
        /// <summary>
        /// The email address that is being verified.
        /// Must be a valid RFC 5321 address.
        /// </summary>
        [Required(ErrorMessage = "Email is required.")]
        [EmailAddress(ErrorMessage = "A valid email address is required.")]
        public string Email { get; set; } = string.Empty;
    }
}
