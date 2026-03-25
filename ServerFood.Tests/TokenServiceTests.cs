using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;
using ServerFood.Data;
using ServerFood.DTOs;
using ServerFood.Helpers;
using ServerFood.Models;
using ServerFood.Options;
using ServerFood.Services;
using System.Collections.ObjectModel;
using System.Text;

namespace ServerFood.Tests;

public sealed class TokenServiceTests
{
    [Fact]
    public async Task RotateRefreshToken_ReplayAttempt_RevokesAllActiveSessions()
    {
        using SqliteConnection connection = new("Data Source=:memory:");
        await connection.OpenAsync();

        DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        await using AppDbContext dbContext = new(options, NullLogger<AppDbContext>.Instance);
        await dbContext.Database.EnsureCreatedAsync();

        User user = CreateUser();
        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync();

        TokenService tokenService = CreateTokenService(dbContext);

        var issued = await tokenService.IssueTokensAsync(user, "203.0.113.10", CancellationToken.None);
        var rotated = await tokenService.RotateRefreshTokenAsync(issued.RefreshToken, "203.0.113.11", CancellationToken.None);
        Assert.NotNull(rotated);

        var replay = await tokenService.RotateRefreshTokenAsync(issued.RefreshToken, "203.0.113.12", CancellationToken.None);
        Assert.Null(replay);

        int activeSessions = await dbContext.UserRefreshTokens.CountAsync(x =>
            x.UserId == user.Id &&
            !x.RevokedAtUtc.HasValue &&
            x.ExpiresAtUtc > DateTime.UtcNow);

        Assert.Equal(0, activeSessions);

        bool replayMarkerExists = await dbContext.UserRefreshTokens.AnyAsync(x =>
            x.UserId == user.Id &&
            x.RevokeReason == "Refresh token replay detected");

        Assert.True(replayMarkerExists);
    }

    [Fact]
    public async Task IssueTokens_EnforcesMaximumActiveSessions()
    {
        using SqliteConnection connection = new("Data Source=:memory:");
        await connection.OpenAsync();

        DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        await using AppDbContext dbContext = new(options, NullLogger<AppDbContext>.Instance);
        await dbContext.Database.EnsureCreatedAsync();

        User user = CreateUser();
        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync();

        TokenService tokenService = CreateTokenService(dbContext);

        for (int i = 0; i < 8; i++)
        {
            await tokenService.IssueTokensAsync(user, "198.51.100.55", CancellationToken.None);
        }

        int activeSessions = await dbContext.UserRefreshTokens.CountAsync(x =>
            x.UserId == user.Id &&
            !x.RevokedAtUtc.HasValue &&
            x.ExpiresAtUtc > DateTime.UtcNow);

        Assert.InRange(activeSessions, 0, 5);
    }

    [Fact]
    public async Task IssueTokens_AllowsMediumLengthSigningKey()
    {
        using SqliteConnection connection = new("Data Source=:memory:");
        await connection.OpenAsync();

        DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        await using AppDbContext dbContext = new(options, NullLogger<AppDbContext>.Instance);
        await dbContext.Database.EnsureCreatedAsync();

        User user = CreateUser();
        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync();

        // 56 bytes (448 bits): invalid for HS512, valid for HS384.
        string mediumKey = new string('k', 56);
        TokenService tokenService = CreateTokenService(dbContext, mediumKey);

        TokenPayload issued = await tokenService.IssueTokensAsync(user, "203.0.113.50", CancellationToken.None);

        Assert.False(string.IsNullOrWhiteSpace(issued.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(issued.RefreshToken));
    }

    private static TokenService CreateTokenService(AppDbContext dbContext, string? signingKey = null)
    {
        AuthOptions authOptions = new()
        {
            JwtSigningKey = signingKey ?? "test-signing-key-very-long-and-secure-1234567890-abcdefghijklmnopqrstuvwxyz",
            Issuer = "AppFood.Tests",
            Audience = "AppFood.Tests.Client",
            AccessTokenLifetimeMinutes = 15,
            RefreshTokenLifetimeDays = 7
        };

        return new TokenService(
            dbContext,
            Microsoft.Extensions.Options.Options.Create(authOptions),
            new StaticJwtSigningKeyStore(authOptions.JwtSigningKey),
            NullLogger<TokenService>.Instance);
    }

    private static User CreateUser()
    {
        string suffix = Guid.NewGuid().ToString("N")[..8];
        return new User
        {
            FullName = $"Test User {suffix}",
            Nickname = $"test{suffix}",
            Gender = "Any",
            BirthDate = DateTime.UtcNow.AddYears(-25),
            Phone = "+10000000000",
            Email = $"test{suffix}@example.com",
            Height = 170,
            Weight = 70,
            Goal = "Maintain",
            SportActivity = "Moderate",
            PasswordHash = PasswordHelper.HashPassword("Strong#Password123"),
            Role = "User",
            DiseasesJson = "[]",
            AllergensJson = "[]"
        };
    }

    private sealed class StaticJwtSigningKeyStore : IJwtSigningKeyStore
    {
        private readonly JwtSigningKeyMaterial _material;

        public StaticJwtSigningKeyStore(string key)
        {
            SymmetricSecurityKey securityKey = new(Encoding.UTF8.GetBytes(key))
            {
                KeyId = "test-key"
            };

            _material = new JwtSigningKeyMaterial("test-key", securityKey, SecretSource.Environment);
        }

        public JwtSigningKeyMaterial GetActiveSigningKey() => _material;

        public IReadOnlyCollection<SecurityKey> GetValidationKeys(string? requestedKeyId = null)
        {
            if (!string.IsNullOrWhiteSpace(requestedKeyId) &&
                !string.Equals(requestedKeyId, _material.KeyId, StringComparison.Ordinal))
            {
                return Array.Empty<SecurityKey>();
            }

            return new ReadOnlyCollection<SecurityKey>(new List<SecurityKey> { _material.Key });
        }
    }
}
