namespace ServerFood.DTOs
{
    public sealed class RegisterUserResponse
    {
        public string Message { get; set; } = string.Empty;
        public int UserId { get; set; }
        public string Nickname { get; set; } = string.Empty;
        public TokenPayload Tokens { get; set; } = new();
    }
}
