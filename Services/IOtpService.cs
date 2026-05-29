namespace ApiGateway.Services
{
    /// <summary>
    /// Contract for OTP generation and verification used in the account-linking flow.
    /// An OTP is generated for a given email address, stored temporarily, and later
    /// verified against the value supplied by the user.
    /// </summary>
    public interface IOtpService
    {
        /// <summary>
        /// Generates a time-limited OTP for the specified email address and returns it.
        /// In production the OTP would be delivered via email / SMS; here it is returned
        /// so the caller (controller) can hand it off to whatever delivery mechanism is
        /// wired up at the infrastructure layer.
        /// </summary>
        /// <param name="email">The email address for which the OTP is being generated.</param>
        /// <returns>The generated OTP string.</returns>
        string GenerateOtp(string email);

        /// <summary>
        /// Verifies whether the supplied OTP matches the one that was generated for the
        /// given email address and has not yet expired.
        /// </summary>
        /// <param name="email">The email address the OTP was issued for.</param>
        /// <param name="otp">The OTP value provided by the user.</param>
        /// <returns><c>true</c> if the OTP is valid and unexpired; otherwise <c>false</c>.</returns>
        bool VerifyOtp(string email, string otp);

        /// <summary>
        /// Explicitly invalidates any active OTP for the given email address.
        /// Should be called after a successful verification to prevent OTP reuse.
        /// </summary>
        /// <param name="email">The email address whose OTP should be invalidated.</param>
        void InvalidateOtp(string email);
    }
}
