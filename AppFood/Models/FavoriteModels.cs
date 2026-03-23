namespace AppFood.Models
{
    public sealed class FavoriteRecipeDto
    {
        public int Id { get; set; }
        public int UserId { get; set; }
        public string RecipeKey { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public GeneratedRecipe Recipe { get; set; } = new();
    }

    public sealed class ToggleFavoriteRequest
    {
        public int UserId { get; set; }
        public GeneratedRecipe Recipe { get; set; } = new();
    }

    public sealed class ToggleFavoriteResponse
    {
        public bool IsFavorite { get; set; }
        public FavoriteRecipeDto? Favorite { get; set; }
    }
}
