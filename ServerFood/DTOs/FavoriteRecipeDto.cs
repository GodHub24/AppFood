using System.ComponentModel.DataAnnotations;

namespace ServerFood.DTOs
{
    public sealed class FavoriteRecipeDto
    {
        public int Id { get; set; }
        public int UserId { get; set; }
        public string RecipeKey { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public GeneratedRecipeDto Recipe { get; set; } = new();
    }

    public sealed class ToggleFavoriteRequest
    {
        [Range(0, int.MaxValue)]
        public int UserId { get; set; }

        [Required]
        public GeneratedRecipeDto Recipe { get; set; } = new();
    }

    public sealed class ToggleFavoriteResponse
    {
        public bool IsFavorite { get; set; }
        public FavoriteRecipeDto? Favorite { get; set; }
    }
}
