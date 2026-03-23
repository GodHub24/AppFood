using System.ComponentModel.DataAnnotations;

namespace ServerFood.Models
{
    public class FavoriteRecipe
    {
        [Key]
        public int Id { get; set; }

        public int UserId { get; set; }
        public string RecipeKey { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public string Title { get; set; } = string.Empty;
        public string AuthorName { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string ImageUrl { get; set; } = string.Empty;
        public decimal Price { get; set; }
        public int Proteins { get; set; }
        public int Fats { get; set; }
        public int Carbs { get; set; }
        public int Fiber { get; set; }
        public int Calories { get; set; }
        public string MealType { get; set; } = string.Empty;
        public int Portions { get; set; }
        public string Vitamins { get; set; } = string.Empty;
        public string MacroElements { get; set; } = string.Empty;
        public string MicroElements { get; set; } = string.Empty;
        public int CookingTimeMinutes { get; set; }
        public int SatietyIndex { get; set; }
        public string Workout { get; set; } = string.Empty;
        public string IngredientsJson { get; set; } = "[]";
        public string StepsJson { get; set; } = "[]";
    }
}
