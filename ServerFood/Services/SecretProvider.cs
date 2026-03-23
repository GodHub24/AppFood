using Microsoft.Extensions.Configuration;

namespace ServerFood.Services
{
    public enum SecretSource
    {
        File,
        Environment,
        Fallback
    }

    public sealed record SecretValue(string Value, SecretSource Source, string Location);

    public interface ISecretProvider
    {
        SecretValue GetRequiredSecret(string name, string? fallback = null);
        SecretValue? GetOptionalSecret(string name, string? fallback = null);
    }

    public sealed class SecretProvider : ISecretProvider
    {
        private const int MaxSecretFileSizeBytes = 64 * 1024;
        private readonly IConfiguration _configuration;

        public SecretProvider(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public SecretValue GetRequiredSecret(string name, string? fallback = null)
        {
            SecretValue? secret = GetOptionalSecret(name, fallback);
            if (secret is null)
            {
                throw new InvalidOperationException($"Required secret '{name}' is not configured.");
            }

            return secret;
        }

        public SecretValue? GetOptionalSecret(string name, string? fallback = null)
        {
            string normalized = NormalizeSecretName(name);

            string? fileFromEnv = Environment.GetEnvironmentVariable($"{normalized}_FILE");
            if (!string.IsNullOrWhiteSpace(fileFromEnv))
            {
                string path = fileFromEnv.Trim();
                return new SecretValue(ReadSecretFromFile(path), SecretSource.File, path);
            }

            string? secretsDir = Environment.GetEnvironmentVariable("APPFOOD_SECRETS_DIR");
            if (!string.IsNullOrWhiteSpace(secretsDir))
            {
                foreach (string candidate in BuildSecretFileCandidates(secretsDir.Trim(), normalized))
                {
                    if (File.Exists(candidate))
                    {
                        return new SecretValue(ReadSecretFromFile(candidate), SecretSource.File, candidate);
                    }
                }
            }

            string? fromEnv = Environment.GetEnvironmentVariable(normalized);
            if (!string.IsNullOrWhiteSpace(fromEnv))
            {
                return new SecretValue(fromEnv.Trim(), SecretSource.Environment, normalized);
            }

            if (!string.IsNullOrWhiteSpace(fallback))
            {
                return new SecretValue(fallback.Trim(), SecretSource.Fallback, $"fallback:{normalized}");
            }

            string? fromConfig = _configuration[normalized];
            if (!string.IsNullOrWhiteSpace(fromConfig))
            {
                return new SecretValue(fromConfig.Trim(), SecretSource.Fallback, $"configuration:{normalized}");
            }

            return null;
        }

        private static IEnumerable<string> BuildSecretFileCandidates(string secretsDir, string secretName)
        {
            string lower = secretName.ToLowerInvariant();
            yield return Path.Combine(secretsDir, secretName);
            yield return Path.Combine(secretsDir, lower);
            yield return Path.Combine(secretsDir, $"{secretName}.txt");
            yield return Path.Combine(secretsDir, $"{lower}.txt");
        }

        private static string NormalizeSecretName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("Secret name cannot be empty.", nameof(name));
            }

            return name.Trim();
        }

        private static string ReadSecretFromFile(string path)
        {
            FileInfo file = new(path);
            if (!file.Exists)
            {
                throw new InvalidOperationException($"Secret file '{path}' does not exist.");
            }

            if (file.Length > MaxSecretFileSizeBytes)
            {
                throw new InvalidOperationException($"Secret file '{path}' exceeds allowed size.");
            }

            string value = File.ReadAllText(path).Trim();
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new InvalidOperationException($"Secret file '{path}' is empty.");
            }

            return value;
        }
    }
}
