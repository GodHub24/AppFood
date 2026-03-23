namespace AppFood.Models
{
    public class UserRegistrationDto
    {
        public string FullName { get; set; } = string.Empty;
        public string Nickname { get; set; } = string.Empty;
        public string Gender { get; set; } = "Не указывать";
        public DateTime BirthDate { get; set; }

        public string Phone { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;

        public int Height { get; set; }
        public int Weight { get; set; }

        public string Goal { get; set; } = "Нет цели";
        public string SportActivity { get; set; } = "Без спорта";

        public string Password { get; set; } = string.Empty;
        public string ConfirmPassword { get; set; } = string.Empty;

        public bool ReceiveAds { get; set; }

        public List<string> Diseases { get; set; } = new();
        public List<string> Allergens { get; set; } = new();
    }
}
