using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace ApiGateway.Services
{
    /// <summary>
    /// In-memory implementation of <see cref="IOtpService"/>.
    ///
    /// Design notes
    /// ─────────────
    /// • OTPs are 6-digit numeric codes generated with a cryptographically secure
    ///   random number generator (<see cref="RandomNumberGenerator"/>).
    /// • Each OTP is stored in a thread-safe <see cref="ConcurrentDictionary{TKey,TValue}"/>
    ///   keyed by the normalised (lower-case) email address.
    /// • A configurable TTL (default 5 minutes) is enforced on every verification.
    /// • After a successful verification the OTP is immediately invalidated to
    ///   prevent replay attacks.
    ///
    /// TODO: Replace the in-memory store with a distributed cache (e.g. Redis) for
    ///       multi-instance deployments.
    /// TODO: Wire up an email / SMS delivery provider in GenerateOtp so the code
    ///       is actually sent to the user rather than just returned to the caller.
    /// </summary>
    public class OtpService : IOtpService
    {
        // ── configuration ────────────────────────────────────────────────────────
        private const int OtpLength = 6;                  // digits
        private static readonly TimeSpan DefaultTtl = TimeSpan.FromMinutes(5);

        // ── storage ───────────────────────────────────────────────────────────────
        // Value tuple: (otp code, expiry time in UTC)
        private readonly ConcurrentDictionary<string, (string Code, DateTime ExpiresAt)> _store
            = new(StringComparer.OrdinalIgnoreCase);

        private readonly ILogger<OtpService> _logger;
        private readonly TimeSpan _ttl;

        // ── constructors ──────────────────────────────────────────────────────────

        public OtpService(ILogger<OtpService> logger, IConfiguration configuration)
        {
            _logger = logger;

            // Allow TTL to be overridden via appsettings ("Otp:TtlMinutes")
            var ttlMinutes = configuration.GetValue<int?>("Otp:TtlMinutes");
            _ttl = ttlMinutes.HasValue ? TimeSpan.FromMinutes(ttlMinutes.Value) : DefaultTtl;
        }

        // ── IOtpService ───────────────────────────────────────────────────────────

        /// <inheritdoc/>
        public string GenerateOtp(string email)
        {
            if (string.IsNullOrWhiteSpace(email))
                throw new ArgumentException("Email must not be empty.", nameof(email));

            var code = GenerateSecureNumericCode(OtpLength);
            var expiresAt = DateTime.UtcNow.Add(_ttl);

            // Overwrite any previously issued OTP for this email
            _store[email.Trim()] = (code, expiresAt);

            _logger.LogInformation(
                "OTP generated for email {Email}. Expires at {ExpiresAt} UTC.",
                MaskEmail(email), expiresAt);

            // TODO: deliver `code` to the user via email/SMS here.
            return code;
        }

        /// <inheritdoc/>
        public bool VerifyOtp(string email, string otp)
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(otp))
            {
                _logger.LogWarning("OTP verification called with empty email or OTP.");
                return false;
            }

            var key = email.Trim();

            if (!_store.TryGetValue(key, out var entry))
            {
                _logger.LogWarning(
                    "OTP verification failed for {Email}: no OTP found.",
                    MaskEmail(email));
                return false;
            }

            // Check expiry first (constant-time comparison is not needed for expiry)
            if (DateTime.UtcNow > entry.ExpiresAt)
            {
                _logger.LogWarning(
                    "OTP verification failed for {Email}: OTP expired at {ExpiresAt} UTC.",
                    MaskEmail(email), entry.ExpiresAt);

                // Clean up expired entry
                _store.TryRemove(key, out _);
                return false;
            }

            // Use a constant-time string comparison to mitigate timing attacks
            var isValid = CryptographicEquals(entry.Code, otp.Trim());

            if (isValid)
            {
                _logger.LogInformation(
                    "OTP verified successfully for {Email}. Invalidating OTP.",
                    MaskEmail(email));

                // Invalidate immediately after successful use (prevent replay)
                _store.TryRemove(key, out _);
            }
            else
            {
                _logger.LogWarning(
                    "OTP verification failed for {Email}: incorrect code supplied.",
                    MaskEmail(email));
            }

            return isValid;
        }

        /// <inheritdoc/>
        public void InvalidateOtp(string email)
        {
            if (string.IsNullOrWhiteSpace(email))
                return;

            var removed = _store.TryRemove(email.Trim(), out _);

            if (removed)
                _logger.LogInformation("OTP invalidated for {Email}.", MaskEmail(email));
        }

        // ── helpers ───────────────────────────────────────────────────────────────

        /// <summary>
        /// Generates a cryptographically secure numeric OTP of the requested length.
        /// </summary>
        private static string GenerateSecureNumericCode(int length)
        {
            // Generate enough random bytes; use modulo to map each byte to a digit.
            // To avoid modulo bias we only accept bytes whose value is < 250
            // (250 is the largest multiple of 10 that fits in a byte).
            var digits = new char[length];
            int filled = 0;

            while (filled < length)
            {
                // Request a fresh batch each iteration to minimise bias
                var randomBytes = RandomNumberGenerator.GetBytes(length * 2);
                foreach (var b in randomBytes)
                {
                    if (filled >= length) break;
                    if (b < 250) // bias-free range: 0-249 maps evenly onto 0-9
                        digits[filled++] = (char)('0' + b % 10);
                }
            }

            return new string(digits);
        }

        /// <summary>
        /// Constant-time string equality check to mitigate timing side-channels.
        /// </summary>
        private static bool CryptographicEquals(string a, string b)
        {
            if (a.Length != b.Length)
                return false;

            int result = 0;
            for (int i = 0; i < a.Length; i++)
                result |= a[i] ^ b[i];

            return result == 0;
        }

        /// <summary>
        /// Masks the local part of an email address for safe logging.
        /// Example: "user@example.com" → "u***@example.com"
        /// </summary>
        private static string MaskEmail(string email)
        {
            var atIndex = email.IndexOf('@');
            if (atIndex <= 1) return "***";
            return email[0] + new string('*', atIndex - 1) + email[atIndex..];
        }
    }
}
