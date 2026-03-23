using System.ComponentModel.DataAnnotations;

namespace ServerFood.Models
{
    public sealed class UserRefreshToken
    {
        [Key]
        public int Id { get; set; }

        public int UserId { get; set; }

        [MaxLength(128)]
        public string TokenHash { get; set; } = string.Empty;

        [MaxLength(64)]
        public string CreatedByIp { get; set; } = string.Empty;

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
        public DateTime ExpiresAtUtc { get; set; }

        public DateTime? RevokedAtUtc { get; set; }

        [MaxLength(128)]
        public string? ReplacedByTokenHash { get; set; }

        [MaxLength(256)]
        public string? RevokeReason { get; set; }

        public User? User { get; set; }
    }
}
