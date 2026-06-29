namespace ApiGateway.Services
{
    public interface IEmailCanonicalizer
    {
        string Canonicalize(string email);
    }

    public class EmailCanonicalizer : IEmailCanonicalizer
    {
        private static readonly HashSet<string> DotInsensitiveDomains = new(StringComparer.OrdinalIgnoreCase)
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
            if (atIndex < 1 || atIndex >= email.Length - 1)
                return email;

            var local = email[..atIndex];
            var domain = email[(atIndex + 1)..];

            // Normalize googlemail.com to gmail.com
            if (string.Equals(domain, "googlemail.com", StringComparison.OrdinalIgnoreCase))
                domain = "gmail.com";

            // Strip plus-addressed suffixes (user+tag → user)
            var plusIndex = local.IndexOf('+');
            if (plusIndex >= 0)
                local = local[..plusIndex];

            // Remove dots for dot-insensitive providers
            if (DotInsensitiveDomains.Contains(domain))
                local = local.Replace(".", "");

            return $"{local}@{domain}";
        }
    }
}
