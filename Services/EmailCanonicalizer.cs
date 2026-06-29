namespace ApiGateway.Services
{
    /// <summary>
    /// Canonicalizes email addresses for consistent rate-limit keying.
    /// Lowercases the full address, strips sub-address ('+' tags),
    /// and removes dots from the local part for Gmail-family domains.
    /// </summary>
    public interface IEmailCanonicalizer
    {
        string Canonicalize(string email);
    }

    public sealed class EmailCanonicalizer : IEmailCanonicalizer
    {
        private static readonly HashSet<string> GmailFamilyDomains = new(StringComparer.OrdinalIgnoreCase)
        {
            "gmail.com",
            "googlemail.com"
        };

        public string Canonicalize(string email)
        {
            if (string.IsNullOrWhiteSpace(email))
                return string.Empty;

            email = email.Trim().ToLowerInvariant();

            var atIndex = email.LastIndexOf('@');
            if (atIndex <= 0 || atIndex >= email.Length - 1)
                return email;

            var localPart = email[..atIndex];
            var domain = email[(atIndex + 1)..];

            // Strip sub-address (everything after '+')
            var plusIndex = localPart.IndexOf('+');
            if (plusIndex >= 0)
                localPart = localPart[..plusIndex];

            // Gmail-family: dots in local part are insignificant
            if (GmailFamilyDomains.Contains(domain))
                localPart = localPart.Replace(".", "");

            return $"{localPart}@{domain}";
        }
    }
}
