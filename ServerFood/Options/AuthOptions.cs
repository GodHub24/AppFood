using System.ComponentModel.DataAnnotations;

namespace ServerFood.Options
{
    public sealed class AuthOptions
    {
        public const string SectionName = "Auth";

        [MaxLength(4096)]
        public string JwtSigningKey { get; set; } = string.Empty;

        [Required]
        [MaxLength(120)]
        public string Issuer { get; set; } = "AppFood.Server";

        [Required]
        [MaxLength(120)]
        public string Audience { get; set; } = "AppFood.Client";

        [Range(5, 120)]
        public int AccessTokenLifetimeMinutes { get; set; } = 15;

        [Range(1, 60)]
        public int RefreshTokenLifetimeDays { get; set; } = 7;

        [Range(3, 20)]
        public int MaxFailedLoginAttempts { get; set; } = 5;

        [Range(1, 120)]
        public int LockoutMinutes { get; set; } = 15;
    }
}
