using System.Collections.ObjectModel;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using ServerFood.Options;

namespace ServerFood.Services
{
    public sealed record JwtSigningKeyMaterial(string KeyId, SymmetricSecurityKey Key, SecretSource Source);

    public interface IJwtSigningKeyStore
    {
        JwtSigningKeyMaterial GetActiveSigningKey();
        IReadOnlyCollection<SecurityKey> GetValidationKeys(string? requestedKeyId = null);
    }

    public sealed class JwtSigningKeyStore : IJwtSigningKeyStore
    {
        private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(30);
        private readonly object _sync = new();
        private readonly ISecretProvider _secretProvider;
        private readonly IOptions<AuthOptions> _authOptions;
        private readonly ILogger<JwtSigningKeyStore> _logger;
        private Snapshot? _snapshot;

        public JwtSigningKeyStore(
            ISecretProvider secretProvider,
            IOptions<AuthOptions> authOptions,
            ILogger<JwtSigningKeyStore> logger)
        {
            _secretProvider = secretProvider;
            _authOptions = authOptions;
            _logger = logger;
        }

        public JwtSigningKeyMaterial GetActiveSigningKey()
        {
            Snapshot snapshot = GetSnapshot();
            return new JwtSigningKeyMaterial(snapshot.Active.KeyId, snapshot.Active.SecurityKey, snapshot.Source);
        }

        public IReadOnlyCollection<SecurityKey> GetValidationKeys(string? requestedKeyId = null)
        {
            Snapshot snapshot = GetSnapshot();

            IEnumerable<SecurityKey> keys = snapshot.Keys.Select(x => (SecurityKey)x.SecurityKey);
            if (!string.IsNullOrWhiteSpace(requestedKeyId))
            {
                keys = keys.Where(key => string.Equals(key.KeyId, requestedKeyId, StringComparison.Ordinal));
            }

            List<SecurityKey> result = keys.ToList();
            if (result.Count == 0)
            {
                result.Add(snapshot.Active.SecurityKey);
            }

            return new ReadOnlyCollection<SecurityKey>(result);
        }

        private Snapshot GetSnapshot()
        {
            lock (_sync)
            {
                if (_snapshot is not null && DateTime.UtcNow - _snapshot.LoadedAtUtc < CacheTtl)
                {
                    return _snapshot;
                }

                try
                {
                    _snapshot = BuildSnapshot();
                    return _snapshot;
                }
                catch (Exception ex)
                {
                    if (_snapshot is not null)
                    {
                        _logger.LogError(ex, "JWT key ring reload failed. Continuing with previous key snapshot.");
                        return _snapshot;
                    }

                    throw;
                }
            }
        }

        private Snapshot BuildSnapshot()
        {
            SecretValue? keyRingSecret = _secretProvider.GetOptionalSecret("APPFOOD_JWT_KEYRING_JSON");
            if (keyRingSecret is not null)
            {
                return BuildFromKeyRingJson(keyRingSecret);
            }

            string? fallbackKey = _authOptions.Value.JwtSigningKey;
            SecretValue singleKey = _secretProvider.GetRequiredSecret("APPFOOD_JWT_SIGNING_KEY", fallbackKey);
            ValidateRawKey(singleKey.Value, "APPFOOD_JWT_SIGNING_KEY");

            string keyId = BuildDefaultKeyId(singleKey.Value);
            SymmetricSecurityKey securityKey = BuildSecurityKey(keyId, singleKey.Value);
            KeyEntry active = new(keyId, securityKey);

            return new Snapshot(
                LoadedAtUtc: DateTime.UtcNow,
                Source: singleKey.Source,
                Active: active,
                Keys: new ReadOnlyCollection<KeyEntry>(new List<KeyEntry> { active }));
        }

        private Snapshot BuildFromKeyRingJson(SecretValue secret)
        {
            KeyRingDocument document = ParseKeyRingDocument(secret.Value);
            if (document.Keys.Count == 0)
            {
                throw new InvalidOperationException("APPFOOD_JWT_KEYRING_JSON does not contain any keys.");
            }

            DateTime utcNow = DateTime.UtcNow;
            List<KeyEntry> keyEntries = new();

            foreach (KeyRingKeyDocument key in document.Keys)
            {
                string rawKey = key.Value?.Trim() ?? string.Empty;
                ValidateRawKey(rawKey, $"APPFOOD_JWT_KEYRING_JSON[{key.Kid ?? "unknown"}]");

                string keyId = string.IsNullOrWhiteSpace(key.Kid)
                    ? BuildDefaultKeyId(rawKey)
                    : key.Kid.Trim();

                DateTime? notBeforeUtc = ParseUtcDateTime(key.NotBeforeUtc);
                DateTime? expiresAtUtc = ParseUtcDateTime(key.ExpiresAtUtc);
                if (notBeforeUtc.HasValue && expiresAtUtc.HasValue && expiresAtUtc <= notBeforeUtc)
                {
                    throw new InvalidOperationException($"JWT key '{keyId}' has invalid validity range.");
                }

                if (expiresAtUtc.HasValue && expiresAtUtc <= utcNow)
                {
                    continue;
                }

                if (notBeforeUtc.HasValue && notBeforeUtc > utcNow.AddMinutes(5))
                {
                    continue;
                }

                keyEntries.Add(new KeyEntry(keyId, BuildSecurityKey(keyId, rawKey)));
            }

            if (keyEntries.Count == 0)
            {
                throw new InvalidOperationException("All JWT keys in APPFOOD_JWT_KEYRING_JSON are inactive or expired.");
            }

            KeyEntry active = SelectActiveKey(document.ActiveKid, keyEntries);
            return new Snapshot(
                LoadedAtUtc: DateTime.UtcNow,
                Source: secret.Source,
                Active: active,
                Keys: new ReadOnlyCollection<KeyEntry>(keyEntries));
        }

        private static KeyEntry SelectActiveKey(string? activeKid, IReadOnlyList<KeyEntry> keyEntries)
        {
            if (!string.IsNullOrWhiteSpace(activeKid))
            {
                KeyEntry? explicitActive = keyEntries.FirstOrDefault(key =>
                    string.Equals(key.KeyId, activeKid.Trim(), StringComparison.Ordinal));
                if (explicitActive is not null)
                {
                    return explicitActive;
                }
            }

            return keyEntries.OrderByDescending(x => x.KeyId, StringComparer.Ordinal).First();
        }

        private static SymmetricSecurityKey BuildSecurityKey(string keyId, string value)
        {
            SymmetricSecurityKey key = new(Encoding.UTF8.GetBytes(value))
            {
                KeyId = keyId
            };

            return key;
        }

        private static void ValidateRawKey(string rawKey, string source)
        {
            if (string.IsNullOrWhiteSpace(rawKey))
            {
                throw new InvalidOperationException($"{source} is empty.");
            }

            if (rawKey.Length < 32)
            {
                throw new InvalidOperationException($"{source} must be at least 32 characters.");
            }
        }

        private static string BuildDefaultKeyId(string value)
        {
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(value));
            return Convert.ToHexString(hash[..6]).ToLowerInvariant();
        }

        private static DateTime? ParseUtcDateTime(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }

            return DateTime.TryParse(
                raw.Trim(),
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                out DateTime parsed)
                ? parsed
                : null;
        }

        private static KeyRingDocument ParseKeyRingDocument(string rawJson)
        {
            JsonElement root = JsonSerializer.Deserialize<JsonElement>(rawJson);

            if (root.ValueKind == JsonValueKind.Array)
            {
                List<KeyRingKeyDocument> keys = root
                    .EnumerateArray()
                    .Select(ParseKeyDocument)
                    .ToList();

                return new KeyRingDocument(null, keys);
            }

            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidOperationException("APPFOOD_JWT_KEYRING_JSON must be a JSON object or array.");
            }

            string? activeKid = TryGetString(root, "activeKid", "active_kid", "active");
            List<KeyRingKeyDocument> parsedKeys = new();

            if (TryGetProperty(root, out JsonElement keysNode, "keys") && keysNode.ValueKind == JsonValueKind.Array)
            {
                parsedKeys.AddRange(keysNode.EnumerateArray().Select(ParseKeyDocument));
            }
            else
            {
                throw new InvalidOperationException("APPFOOD_JWT_KEYRING_JSON object must contain 'keys' array.");
            }

            return new KeyRingDocument(activeKid, parsedKeys);
        }

        private static KeyRingKeyDocument ParseKeyDocument(JsonElement node)
        {
            if (node.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidOperationException("Each JWT key entry must be a JSON object.");
            }

            string? kid = TryGetString(node, "kid", "id");
            string? value = TryGetString(node, "value", "key", "secret");
            string? notBeforeUtc = TryGetString(node, "notBeforeUtc", "not_before_utc", "notBefore");
            string? expiresAtUtc = TryGetString(node, "expiresAtUtc", "expires_at_utc", "expiresAt");
            return new KeyRingKeyDocument(kid, value, notBeforeUtc, expiresAtUtc);
        }

        private static string? TryGetString(JsonElement node, params string[] names)
        {
            if (!TryGetProperty(node, out JsonElement value, names))
            {
                return null;
            }

            return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }

        private static bool TryGetProperty(JsonElement node, out JsonElement value, params string[] names)
        {
            value = default;
            if (node.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            HashSet<string> normalizedNames = names
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Select(NormalizeName)
                .ToHashSet(StringComparer.Ordinal);

            foreach (JsonProperty property in node.EnumerateObject())
            {
                if (normalizedNames.Contains(NormalizeName(property.Name)))
                {
                    value = property.Value;
                    return true;
                }
            }

            return false;
        }

        private static string NormalizeName(string value)
        {
            StringBuilder builder = new(value.Length);
            foreach (char character in value)
            {
                if (char.IsLetterOrDigit(character))
                {
                    builder.Append(char.ToLowerInvariant(character));
                }
            }

            return builder.ToString();
        }

        private sealed record Snapshot(
            DateTime LoadedAtUtc,
            SecretSource Source,
            KeyEntry Active,
            IReadOnlyCollection<KeyEntry> Keys);

        private sealed record KeyEntry(string KeyId, SymmetricSecurityKey SecurityKey);

        private sealed record KeyRingDocument(string? ActiveKid, List<KeyRingKeyDocument> Keys);

        private sealed record KeyRingKeyDocument(
            string? Kid,
            string? Value,
            string? NotBeforeUtc,
            string? ExpiresAtUtc);
    }
}
