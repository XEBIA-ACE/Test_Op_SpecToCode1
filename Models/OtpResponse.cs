namespace ApiGateway.Models
{
    /// <summary>
    /// Response returned by the OTP generation and verification endpoints.
    /// </summary>
    public class OtpResponse
    {
        /// <summary>
        /// Whether the operation (generation or verification) succeeded.
        /// </summary>
        public bool Success { get; set; }

        /// <summary>
        /// Human-readable description of the outcome.
        /// </summary>
        public string Message { get; set; } = string.Empty;

        /// <summary>
        /// UTC timestamp of when this response was produced.
        /// </summary>
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    }
}
