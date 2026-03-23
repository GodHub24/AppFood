namespace AppFood.Models
{
    public class UserDto
    {
        public string FullName { get; set; } = string.Empty;
        public string Nickname { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Gender { get; set; } = string.Empty;
        public DateTime BirthDate { get; set; } = DateTime.Today.AddYears(-18);
        public string Phone { get; set; } = string.Empty;
        public int Height { get; set; }
        public int Weight { get; set; }
        public string Goal { get; set; } = string.Empty;
        public string SportActivity { get; set; } = string.Empty;
        public string Inventory { get; set; } = string.Empty;
        public bool ReceiveAds { get; set; }
        public List<int> DiseaseIds { get; set; } = new();
        public List<int> AllergenIds { get; set; } = new();
    }
}
