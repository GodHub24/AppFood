namespace AppFood.Models
{
    public sealed class UserProfileState
    {
        public string FullName { get; set; } = string.Empty;
        public string Nickname { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string Gender { get; set; } = "Не указывать";
        public int Height { get; set; }
        public int Weight { get; set; }
        public string Goal { get; set; } = "Нет цели";
        public string SportActivity { get; set; } = "Без спорта";
        public string Language { get; set; } = "Русский";
        public List<string> Allergens { get; set; } = new();
        public List<string> Diseases { get; set; } = new();
    }
}
