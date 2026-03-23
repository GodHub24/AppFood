using System.ComponentModel.DataAnnotations;

namespace ServerFood.DTOs
{
    public sealed class PublishRecipePostRequest
    {
        [Range(0, int.MaxValue)]
        public int UserId { get; set; }

        [StringLength(1200)]
        public string PostText { get; set; } = string.Empty;

        [Required]
        public GeneratedRecipeDto Recipe { get; set; } = new();
    }

    public sealed class CommunityRecipePostDto
    {
        public int Id { get; set; }
        public int UserId { get; set; }
        public string AuthorNickname { get; set; } = string.Empty;
        public string PostText { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public int Likes { get; set; }
        public int Views { get; set; }
        public GeneratedRecipeDto Recipe { get; set; } = new();
    }
}
