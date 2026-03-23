namespace ServerFood.DTOs
{
    public sealed class SignInResponse
    {
        public string Message { get; set; } = string.Empty;
        public int UserId { get; set; }
        public string Nickname { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string Gender { get; set; } = string.Empty;
        public int Height { get; set; }
        public int Weight { get; set; }
        public string Goal { get; set; } = string.Empty;
        public string SportActivity { get; set; } = string.Empty;
        public List<string> Diseases { get; set; } = new();
        public List<string> Allergens { get; set; } = new();
        public TokenPayload Tokens { get; set; } = new();
    }
}
