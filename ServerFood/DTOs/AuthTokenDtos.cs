using System.ComponentModel.DataAnnotations;

namespace ServerFood.DTOs
{
    public sealed class RefreshTokenRequest
    {
        [Required]
        [MaxLength(1024)]
        public string RefreshToken { get; set; } = string.Empty;
    }

    public sealed class RevokeTokenRequest
    {
        [Required]
        [MaxLength(1024)]
        public string RefreshToken { get; set; } = string.Empty;
    }

    public sealed class TokenPayload
    {
        public string AccessToken { get; set; } = string.Empty;
        public DateTime AccessTokenExpiresAtUtc { get; set; }
        public string RefreshToken { get; set; } = string.Empty;
        public DateTime RefreshTokenExpiresAtUtc { get; set; }
    }

    public sealed class TokenRefreshResponse
    {
        public string Message { get; set; } = string.Empty;
        public TokenPayload Tokens { get; set; } = new();
    }
}
