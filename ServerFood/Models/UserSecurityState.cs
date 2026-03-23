using System.ComponentModel.DataAnnotations;

namespace ServerFood.Models
{
    public sealed class UserSecurityState
    {
        [Key]
        public int UserId { get; set; }

        public int FailedLoginAttempts { get; set; }
        public DateTime? LockoutEndUtc { get; set; }
        public DateTime? LastFailedAtUtc { get; set; }
        public DateTime? LastSuccessfulLoginAtUtc { get; set; }

        public User? User { get; set; }
    }
}
