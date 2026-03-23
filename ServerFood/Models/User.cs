using System.ComponentModel.DataAnnotations;

namespace ServerFood.Models
{
    public sealed class User
    {
        [Key]
        public int Id { get; set; }

        public string FullName { get; set; } = string.Empty;
        public string Nickname { get; set; } = string.Empty;
        public string Gender { get; set; } = "Not specified";
        public DateTime BirthDate { get; set; }

        public string Phone { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;

        public int Height { get; set; }
        public int Weight { get; set; }

        public string Goal { get; set; } = "No goal";
        public string SportActivity { get; set; } = "No sport";

        public string PasswordHash { get; set; } = string.Empty;
        public string Role { get; set; } = "User";

        public bool ReceiveAds { get; set; }

        public string DiseasesJson { get; set; } = "[]";
        public string AllergensJson { get; set; } = "[]";

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? LastLoginAtUtc { get; set; }

        public List<UserRefreshToken> RefreshTokens { get; set; } = new();
    }
}
