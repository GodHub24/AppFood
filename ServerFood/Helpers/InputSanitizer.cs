using System.Net;
using System.Text.RegularExpressions;

namespace ServerFood.Helpers
{
    public static class InputSanitizer
    {
        private static readonly Regex MultiWhitespaceRegex = new(@"\s+", RegexOptions.Compiled);

        public static string Clean(string? value, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            string normalized = new(value
                .Trim()
                .Where(ch => !char.IsControl(ch) || ch is '\n' or '\r' or '\t')
                .ToArray());

            normalized = MultiWhitespaceRegex.Replace(normalized, " ").Trim();
            if (normalized.Length > maxLength)
            {
                normalized = normalized[..maxLength];
            }

            return normalized;
        }

        public static List<string> CleanList(IEnumerable<string>? values, int maxItems, int maxItemLength)
        {
            if (values is null)
            {
                return new List<string>();
            }

            return values
                .Select(item => Clean(item, maxItemLength))
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(maxItems)
                .ToList();
        }

        public static bool TryGetSafeHttpUri(string? url, out Uri? uri)
        {
            uri = null;

            if (string.IsNullOrWhiteSpace(url))
            {
                return false;
            }

            string candidate = url.Trim();
            if (candidate.StartsWith("//", StringComparison.Ordinal))
            {
                candidate = "https:" + candidate;
            }

            if (!Uri.TryCreate(candidate, UriKind.Absolute, out Uri? parsed))
            {
                return false;
            }

            if (parsed.Scheme is not ("https" or "http"))
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(parsed.Host))
            {
                return false;
            }

            string host = parsed.Host.Trim().ToLowerInvariant();
            if (host is "localhost" or "127.0.0.1" or "::1" ||
                host.EndsWith(".localhost", StringComparison.Ordinal) ||
                host.EndsWith(".local", StringComparison.Ordinal))
            {
                return false;
            }

            if (IPAddress.TryParse(parsed.Host, out IPAddress? address))
            {
                if (IPAddress.IsLoopback(address))
                {
                    return false;
                }

                byte[] bytes = address.GetAddressBytes();
                bool isPrivate =
                    (bytes.Length == 4 && bytes[0] == 10) ||
                    (bytes.Length == 4 && bytes[0] == 172 && bytes[1] is >= 16 and <= 31) ||
                    (bytes.Length == 4 && bytes[0] == 192 && bytes[1] == 168) ||
                    (bytes.Length == 4 && bytes[0] == 127) ||
                    (bytes.Length == 4 && bytes[0] == 169 && bytes[1] == 254) ||
                    // IPv6 Unique local addresses fc00::/7.
                    (bytes.Length == 16 && (bytes[0] & 0xFE) == 0xFC) ||
                    // IPv6 Link-local addresses fe80::/10.
                    (bytes.Length == 16 && bytes[0] == 0xFE && (bytes[1] & 0xC0) == 0x80);

                if (isPrivate)
                {
                    return false;
                }
            }

            uri = parsed;
            return true;
        }

        public static bool TryNormalizePublicImageReference(string? raw, out string normalized)
        {
            normalized = string.Empty;
            string candidate = Clean(raw, 500);

            if (string.IsNullOrWhiteSpace(candidate))
            {
                return true;
            }

            if (candidate.StartsWith("/images/", StringComparison.Ordinal))
            {
                if (candidate.Contains("..", StringComparison.Ordinal) || candidate.Contains('\\'))
                {
                    return false;
                }

                normalized = candidate;
                return true;
            }

            if (!TryGetSafeHttpUri(candidate, out Uri? uri) || uri is null)
            {
                return false;
            }

            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            normalized = uri.ToString();
            return true;
        }
    }
}
