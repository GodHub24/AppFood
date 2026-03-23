using System.Security.Cryptography;
using ServerFood.Helpers;

namespace ServerFood.Tests;

public sealed class PasswordHelperTests
{
    [Fact]
    public void HashPassword_VerifyPassword_SucceedsForValidPassword()
    {
        const string password = "Strong#Password123";
        string hash = PasswordHelper.HashPassword(password);

        Assert.True(PasswordHelper.VerifyPassword(password, hash));
        Assert.False(PasswordHelper.VerifyPassword("Wrong#Password123", hash));
    }

    [Fact]
    public void VerifyPassword_SupportsLegacySaltDotHashFormat()
    {
        const string password = "legacy-pass";

        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(
            password,
            salt,
            iterations: 100_000,
            hashAlgorithm: HashAlgorithmName.SHA256,
            outputLength: 32);

        string legacy = $"{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";

        Assert.True(PasswordHelper.VerifyPassword(password, legacy));
        Assert.False(PasswordHelper.VerifyPassword("bad-pass", legacy));
    }
}
