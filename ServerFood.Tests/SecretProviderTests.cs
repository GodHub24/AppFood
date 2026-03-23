using Microsoft.Extensions.Configuration;
using ServerFood.Services;

namespace ServerFood.Tests;

public sealed class SecretProviderTests
{
    [Fact]
    public void GetOptionalSecret_PrefersFileOverPlainEnvironmentVariable()
    {
        string tempSecretFile = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tempSecretFile, "secret-from-file");

            using EnvironmentVariableScope scope = new(new Dictionary<string, string?>
            {
                ["APPFOOD_JWT_SIGNING_KEY_FILE"] = tempSecretFile,
                ["APPFOOD_JWT_SIGNING_KEY"] = "secret-from-env"
            });

            IConfiguration configuration = new ConfigurationBuilder().Build();
            SecretProvider provider = new(configuration);

            SecretValue? secret = provider.GetOptionalSecret("APPFOOD_JWT_SIGNING_KEY");

            Assert.NotNull(secret);
            Assert.Equal("secret-from-file", secret!.Value);
            Assert.Equal(SecretSource.File, secret.Source);
        }
        finally
        {
            if (File.Exists(tempSecretFile))
            {
                File.Delete(tempSecretFile);
            }
        }
    }

    [Fact]
    public void GetOptionalSecret_ResolvesFromSecretsDirectory()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"appfood-secret-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        string secretPath = Path.Combine(tempDir, "gigachat_api_key");
        File.WriteAllText(secretPath, "gigachat-key-value");

        try
        {
            using EnvironmentVariableScope scope = new(new Dictionary<string, string?>
            {
                ["APPFOOD_SECRETS_DIR"] = tempDir,
                ["GIGACHAT_API_KEY"] = null,
                ["GIGACHAT_API_KEY_FILE"] = null
            });

            IConfiguration configuration = new ConfigurationBuilder().Build();
            SecretProvider provider = new(configuration);

            SecretValue? secret = provider.GetOptionalSecret("GIGACHAT_API_KEY");

            Assert.NotNull(secret);
            Assert.Equal("gigachat-key-value", secret!.Value);
            Assert.Equal(SecretSource.File, secret.Source);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void GetRequiredSecret_ThrowsWhenSecretFileIsTooLarge()
    {
        string tempSecretFile = Path.GetTempFileName();
        try
        {
            string oversized = new('A', 70 * 1024);
            File.WriteAllText(tempSecretFile, oversized);

            using EnvironmentVariableScope scope = new(new Dictionary<string, string?>
            {
                ["APPFOOD_DB_ENCRYPTION_KEY_FILE"] = tempSecretFile,
                ["APPFOOD_DB_ENCRYPTION_KEY"] = null
            });

            IConfiguration configuration = new ConfigurationBuilder().Build();
            SecretProvider provider = new(configuration);

            Assert.Throws<InvalidOperationException>(() => provider.GetRequiredSecret("APPFOOD_DB_ENCRYPTION_KEY"));
        }
        finally
        {
            if (File.Exists(tempSecretFile))
            {
                File.Delete(tempSecretFile);
            }
        }
    }

    private sealed class EnvironmentVariableScope : IDisposable
    {
        private readonly Dictionary<string, string?> _previousValues;

        public EnvironmentVariableScope(IReadOnlyDictionary<string, string?> values)
        {
            _previousValues = values.Keys.ToDictionary(
                key => key,
                key => Environment.GetEnvironmentVariable(key));

            foreach ((string key, string? value) in values)
            {
                Environment.SetEnvironmentVariable(key, value);
            }
        }

        public void Dispose()
        {
            foreach ((string key, string? value) in _previousValues)
            {
                Environment.SetEnvironmentVariable(key, value);
            }
        }
    }
}
