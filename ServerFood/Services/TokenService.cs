using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using ServerFood.Data;
using ServerFood.DTOs;
using ServerFood.Models;
using ServerFood.Options;

namespace ServerFood.Services
{
    public interface ITokenService
    {
        Task<TokenPayload> IssueTokensAsync(User user, string createdByIp, CancellationToken cancellationToken);
        Task<TokenPayload?> RotateRefreshTokenAsync(string refreshToken, string requestedByIp, CancellationToken cancellationToken);
        Task<bool> RevokeRefreshTokenAsync(int userId, string refreshToken, string reason, CancellationToken cancellationToken);
    }

    public sealed class TokenService : ITokenService
    {
        private const int MaxActiveRefreshTokensPerUser = 5;

        private readonly AppDbContext _dbContext;
        private readonly AuthOptions _options;
        private readonly IJwtSigningKeyStore _jwtSigningKeyStore;
        private readonly ILogger<TokenService> _logger;

        public TokenService(
            AppDbContext dbContext,
            IOptions<AuthOptions> authOptions,
            IJwtSigningKeyStore jwtSigningKeyStore,
            ILogger<TokenService> logger)
        {
            _dbContext = dbContext;
            _options = authOptions.Value;
            _jwtSigningKeyStore = jwtSigningKeyStore;
            _logger = logger;
        }

        public async Task<TokenPayload> IssueTokensAsync(User user, string createdByIp, CancellationToken cancellationToken)
        {
            DateTime accessTokenExpiresAtUtc = DateTime.UtcNow.AddMinutes(_options.AccessTokenLifetimeMinutes);
            DateTime refreshTokenExpiresAtUtc = DateTime.UtcNow.AddDays(_options.RefreshTokenLifetimeDays);
            await EnforceSessionLimitAsync(user.Id, cancellationToken);

            string accessToken = BuildAccessToken(user, accessTokenExpiresAtUtc);
            string refreshToken = BuildRefreshToken();
            string refreshTokenHash = ComputeSha256(refreshToken);

            UserRefreshToken tokenRecord = new()
            {
                UserId = user.Id,
                TokenHash = refreshTokenHash,
                CreatedByIp = Truncate(createdByIp, 64),
                CreatedAtUtc = DateTime.UtcNow,
                ExpiresAtUtc = refreshTokenExpiresAtUtc
            };

            _dbContext.UserRefreshTokens.Add(tokenRecord);
            await _dbContext.SaveChangesAsync(cancellationToken);

            return new TokenPayload
            {
                AccessToken = accessToken,
                AccessTokenExpiresAtUtc = accessTokenExpiresAtUtc,
                RefreshToken = refreshToken,
                RefreshTokenExpiresAtUtc = refreshTokenExpiresAtUtc
            };
        }

        public async Task<TokenPayload?> RotateRefreshTokenAsync(string refreshToken, string requestedByIp, CancellationToken cancellationToken)
        {
            string incomingHash = ComputeSha256(refreshToken);

            UserRefreshToken? existing = await _dbContext.UserRefreshTokens
                .Include(x => x.User)
                .SingleOrDefaultAsync(x => x.TokenHash == incomingHash, cancellationToken);

            if (existing is null || existing.User is null)
            {
                return null;
            }

            if (existing.RevokedAtUtc.HasValue)
            {
                if (string.Equals(existing.RevokeReason, "Rotated", StringComparison.OrdinalIgnoreCase))
                {
                    int revokedCount = await RevokeAllActiveTokensAsync(
                        existing.UserId,
                        "Refresh token replay detected",
                        cancellationToken);

                    _logger.LogWarning(
                        "SecurityEvent={Event} UserId={UserId} RevokedActiveSessions={RevokedCount}",
                        "RefreshTokenReplayDetected",
                        existing.UserId,
                        revokedCount);
                }

                return null;
            }

            if (existing.ExpiresAtUtc <= DateTime.UtcNow)
            {
                return null;
            }

            DateTime accessTokenExpiresAtUtc = DateTime.UtcNow.AddMinutes(_options.AccessTokenLifetimeMinutes);
            DateTime refreshTokenExpiresAtUtc = DateTime.UtcNow.AddDays(_options.RefreshTokenLifetimeDays);

            string nextRefreshToken = BuildRefreshToken();
            string nextRefreshTokenHash = ComputeSha256(nextRefreshToken);

            existing.RevokedAtUtc = DateTime.UtcNow;
            existing.ReplacedByTokenHash = nextRefreshTokenHash;
            existing.RevokeReason = "Rotated";

            _dbContext.UserRefreshTokens.Add(new UserRefreshToken
            {
                UserId = existing.UserId,
                TokenHash = nextRefreshTokenHash,
                CreatedByIp = Truncate(requestedByIp, 64),
                CreatedAtUtc = DateTime.UtcNow,
                ExpiresAtUtc = refreshTokenExpiresAtUtc
            });

            await _dbContext.SaveChangesAsync(cancellationToken);

            return new TokenPayload
            {
                AccessToken = BuildAccessToken(existing.User, accessTokenExpiresAtUtc),
                AccessTokenExpiresAtUtc = accessTokenExpiresAtUtc,
                RefreshToken = nextRefreshToken,
                RefreshTokenExpiresAtUtc = refreshTokenExpiresAtUtc
            };
        }

        public async Task<bool> RevokeRefreshTokenAsync(int userId, string refreshToken, string reason, CancellationToken cancellationToken)
        {
            string hash = ComputeSha256(refreshToken);

            UserRefreshToken? token = await _dbContext.UserRefreshTokens
                .SingleOrDefaultAsync(x => x.UserId == userId && x.TokenHash == hash, cancellationToken);

            if (token is null || token.RevokedAtUtc.HasValue)
            {
                return false;
            }

            token.RevokedAtUtc = DateTime.UtcNow;
            token.RevokeReason = Truncate(reason, 256);

            await _dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }

        private async Task EnforceSessionLimitAsync(int userId, CancellationToken cancellationToken)
        {
            DateTime now = DateTime.UtcNow;

            List<UserRefreshToken> activeTokens = await _dbContext.UserRefreshTokens
                .Where(x => x.UserId == userId && !x.RevokedAtUtc.HasValue && x.ExpiresAtUtc > now)
                .OrderByDescending(x => x.CreatedAtUtc)
                .ToListAsync(cancellationToken);

            foreach (UserRefreshToken oldToken in activeTokens.Skip(MaxActiveRefreshTokensPerUser - 1))
            {
                oldToken.RevokedAtUtc = now;
                oldToken.RevokeReason = "Session limit exceeded";
            }
        }

        private async Task<int> RevokeAllActiveTokensAsync(int userId, string reason, CancellationToken cancellationToken)
        {
            DateTime now = DateTime.UtcNow;
            List<UserRefreshToken> activeTokens = await _dbContext.UserRefreshTokens
                .Where(x => x.UserId == userId && !x.RevokedAtUtc.HasValue && x.ExpiresAtUtc > now)
                .ToListAsync(cancellationToken);

            foreach (UserRefreshToken token in activeTokens)
            {
                token.RevokedAtUtc = now;
                token.RevokeReason = Truncate(reason, 256);
            }

            if (activeTokens.Count > 0)
            {
                await _dbContext.SaveChangesAsync(cancellationToken);
            }

            return activeTokens.Count;
        }

        private string BuildAccessToken(User user, DateTime expiresAtUtc)
        {
            JwtSigningKeyMaterial keyMaterial = _jwtSigningKeyStore.GetActiveSigningKey();
            string hmacAlgorithm = ResolveHmacAlgorithm(keyMaterial.Key);
            SigningCredentials credentials = new(keyMaterial.Key, hmacAlgorithm);

            Claim[] claims =
            {
                new(JwtRegisteredClaimNames.Sub, user.Id.ToString(CultureInfo.InvariantCulture)),
                new(ClaimTypes.NameIdentifier, user.Id.ToString(CultureInfo.InvariantCulture)),
                new(ClaimTypes.Name, user.Nickname),
                new(ClaimTypes.Role, string.IsNullOrWhiteSpace(user.Role) ? "User" : user.Role),
                new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
            };

            JwtSecurityToken token = new(
                issuer: _options.Issuer,
                audience: _options.Audience,
                claims: claims,
                notBefore: DateTime.UtcNow,
                expires: expiresAtUtc,
                signingCredentials: credentials);

            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        private static string ResolveHmacAlgorithm(SymmetricSecurityKey key)
        {
            int keySizeBits = key.KeySize;

            // Microsoft.IdentityModel requires strict lower bounds for HMAC key sizes:
            // HS512: > 512 bits, HS384: > 384 bits, HS256: >= 256 bits.
            if (keySizeBits > 512)
            {
                return SecurityAlgorithms.HmacSha512;
            }

            if (keySizeBits > 384)
            {
                return SecurityAlgorithms.HmacSha384;
            }

            if (keySizeBits >= 256)
            {
                return SecurityAlgorithms.HmacSha256;
            }

            throw new InvalidOperationException(
                "JWT signing key is too short. Provide at least 32 bytes (256 bits).");
        }

        private static string BuildRefreshToken()
        {
            byte[] random = RandomNumberGenerator.GetBytes(64);
            return Base64UrlEncoder.Encode(random);
        }

        private static string ComputeSha256(string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            byte[] hash = SHA256.HashData(bytes);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        private static string Truncate(string? value, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return "unknown";
            }

            string trimmed = value.Trim();
            return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
        }
    }
}
