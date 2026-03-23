using System.ComponentModel.DataAnnotations;

namespace ServerFood.DTOs
{
    public sealed class RegisterUserRequest
    {
        [Required]
        [StringLength(200, MinimumLength = 2)]
        public string FullName { get; set; } = string.Empty;

        [Required]
        [RegularExpression("^[\\p{L}\\p{N}_]{3,20}$")]
        public string Nickname { get; set; } = string.Empty;

        [Required]
        [StringLength(30, MinimumLength = 2)]
        public string Gender { get; set; } = "Not specified";

        [Required]
        public DateTime BirthDate { get; set; }

        [Required]
        [StringLength(32, MinimumLength = 6)]
        [RegularExpression(@"^\+?[0-9()\-\s]+$")]
        public string Phone { get; set; } = string.Empty;

        [Required]
        [EmailAddress]
        [StringLength(200)]
        public string Email { get; set; } = string.Empty;

        [Range(30, 300)]
        public int Height { get; set; }

        [Range(20, 500)]
        public int Weight { get; set; }

        [StringLength(200)]
        public string Goal { get; set; } = "No goal";

        [StringLength(200)]
        public string SportActivity { get; set; } = "No sport";

        [Required]
        [MinLength(10)]
        [MaxLength(128)]
        public string Password { get; set; } = string.Empty;

        [Required]
        [MaxLength(128)]
        public string ConfirmPassword { get; set; } = string.Empty;

        public bool ReceiveAds { get; set; }

        [MaxLength(40)]
        public List<string> Diseases { get; set; } = new();

        [MaxLength(40)]
        public List<string> Allergens { get; set; } = new();
    }
}
