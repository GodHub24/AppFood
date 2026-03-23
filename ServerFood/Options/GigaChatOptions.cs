using System.ComponentModel.DataAnnotations;

namespace ServerFood.Options
{
    public sealed class GigaChatOptions
    {
        public const string SectionName = "GigaChat";

        [MaxLength(1024)]
        public string ApiKey { get; set; } = string.Empty;

        [Required]
        [MaxLength(64)]
        public string Model { get; set; } = "GigaChat-Pro";

        [Required]
        [Url]
        [MaxLength(500)]
        public string OAuthUrl { get; set; } = "https://ngw.devices.sberbank.ru:9443/api/v2/oauth";

        [Required]
        [MaxLength(64)]
        public string Scope { get; set; } = "GIGACHAT_API_PERS";

        [Required]
        [Url]
        [MaxLength(500)]
        public string ApiUrl { get; set; } = "https://gigachat.devices.sberbank.ru/api/v1/chat/completions";

        public bool IgnoreSslErrors { get; set; }
    }
}
