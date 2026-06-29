namespace ApiGateway.Utilities
{
    public static class EmailCanonicalizer
    {
        public static string Canonicalize(string email)
        {
            if (string.IsNullOrWhiteSpace(email))
                return string.Empty;

            email = email.Trim().ToLowerInvariant();

            var atIndex = email.IndexOf('@');
            if (atIndex < 0)
                return email;

            var local = email[..atIndex];
            var domain = email[(atIndex + 1)..];

            // Remove dots and plus-addressing for common providers
            if (IsGmailLikeDomain(domain))
            {
                var plusIndex = local.IndexOf('+');
                if (plusIndex >= 0)
                    local = local[..plusIndex];

                local = local.Replace(".", "");
            }
            else
            {
                // For other providers, only strip plus-addressing
                var plusIndex = local.IndexOf('+');
                if (plusIndex >= 0)
                    local = local[..plusIndex];
            }

            return $"{local}@{domain}";
        }

        private static bool IsGmailLikeDomain(string domain)
        {
            return domain is "gmail.com" or "googlemail.com";
        }
    }
}
