using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using ServerFood.Options;
using ServerFood.Services;

namespace ServerFood.Tests;

public sealed class JwtSigningKeyStoreTests
{
    [Fact]
    public void GetActiveSigningKey_UsesEnvironmentKey()
    {
        string key = "unit-test-jwt-signing-key-with-32-plus-characters-123456789";
        using EnvironmentVariableScope scope = new(new Dictionary<string, string?>
        {
            ["APPFOOD_JWT_KEYRING_JSON"] = null,
            ["APPFOOD_JWT_KEYRING_JSON_FILE"] = null,
            ["APPFOOD_JWT_SIGNING_KEY"] = key
        });

        IConfiguration configuration = new ConfigurationBuilder().Build();
        SecretProvider secretProvider = new(configuration);
        AuthOptions authOptions = new()
        {
            Issuer = "issuer",
            Audience = "audience"
        };

        JwtSigningKeyStore store = new(
            secretProvider,
            Microsoft.Extensions.Options.Options.Create(authOptions),
            NullLogger<JwtSigningKeyStore>.Instance);
        JwtSigningKeyMaterial material = store.GetActiveSigningKey();

        Assert.Equal(SecretSource.Environment, material.Source);
        Assert.False(string.IsNullOrWhiteSpace(material.KeyId));
    }

    [Fact]
    public void GetActiveSigningKey_UsesKeyRingFileAndSelectsActiveKid()
    {
        string tempPath = Path.GetTempFileName();
        try
        {
            string json = """
            {
              "activeKid": "2026-03",
              "keys": [
                { "kid": "2026-01", "value": "old-key-with-minimum-length-123456789012345678901234" },
                { "kid": "2026-03", "value": "new-key-with-minimum-length-123456789012345678901234" }
              ]
            }
            """;

            File.WriteAllText(tempPath, json);

            using EnvironmentVariableScope scope = new(new Dictionary<string, string?>
            {
                ["APPFOOD_JWT_KEYRING_JSON"] = null,
                ["APPFOOD_JWT_SIGNING_KEY"] = null,
                ["APPFOOD_JWT_KEYRING_JSON_FILE"] = tempPath
            });

            IConfiguration configuration = new ConfigurationBuilder().Build();
            SecretProvider secretProvider = new(configuration);
            AuthOptions authOptions = new()
            {
                Issuer = "issuer",
                Audience = "audience"
            };

            JwtSigningKeyStore store = new(
                secretProvider,
                Microsoft.Extensions.Options.Options.Create(authOptions),
                NullLogger<JwtSigningKeyStore>.Instance);

            JwtSigningKeyMaterial active = store.GetActiveSigningKey();
            IReadOnlyCollection<SecurityKey> allKeys = store.GetValidationKeys();

            Assert.Equal("2026-03", active.KeyId);
            Assert.Equal(SecretSource.File, active.Source);
            Assert.Equal(2, allKeys.Count);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    [Fact]
    public void GetActiveSigningKey_ThrowsForShortKey()
    {
        using EnvironmentVariableScope scope = new(new Dictionary<string, string?>
        {
            ["APPFOOD_JWT_KEYRING_JSON"] = null,
            ["APPFOOD_JWT_KEYRING_JSON_FILE"] = null,
            ["APPFOOD_JWT_SIGNING_KEY"] = "short"
        });

        IConfiguration configuration = new ConfigurationBuilder().Build();
        SecretProvider secretProvider = new(configuration);
        AuthOptions authOptions = new()
        {
            Issuer = "issuer",
            Audience = "audience"
        };

        JwtSigningKeyStore store = new(
            secretProvider,
            Microsoft.Extensions.Options.Options.Create(authOptions),
            NullLogger<JwtSigningKeyStore>.Instance);
        Assert.Throws<InvalidOperationException>(() => store.GetActiveSigningKey());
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
