using System.ComponentModel.DataAnnotations;

namespace ServerFood.DTOs
{
    public sealed class SignInRequest
    {
        [StringLength(200)]
        public string Login { get; set; } = string.Empty;

        // Backward compatibility for existing clients that still send "FullName".
        [StringLength(200)]
        public string FullName { get; set; } = string.Empty;

        [Required]
        [MinLength(10)]
        [MaxLength(128)]
        public string Password { get; set; } = string.Empty;

        public string ResolveLogin()
        {
            return string.IsNullOrWhiteSpace(Login) ? FullName : Login;
        }
    }
}
