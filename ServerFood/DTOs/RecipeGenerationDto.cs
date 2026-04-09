using System.ComponentModel.DataAnnotations;

namespace ServerFood.DTOs
{
    public sealed class RecipeGenerationRequest
    {
        [Range(0, int.MaxValue)]
        public int UserId { get; set; }

        [StringLength(120)]
        public string DishName { get; set; } = string.Empty;

        [StringLength(50)]
        public string MealType { get; set; } = string.Empty;

        [MaxLength(8)]
        public List<string> DishTypes { get; set; } = new();

        [StringLength(1000)]
        public string IncludeProducts { get; set; } = string.Empty;

        [StringLength(1000)]
        public string ExcludeProducts { get; set; } = string.Empty;

        [Range(0, 100000)]
        public int CostBudget { get; set; }

        [MaxLength(20)]
        public List<string> Vitamins { get; set; } = new();

        [Range(0, 5000)]
        public int Calories { get; set; }

        [Range(1, 20)]
        public int Portions { get; set; } = 1;

        [Range(0, 1000)]
        public int Proteins { get; set; }

        [Range(0, 1000)]
        public int Fats { get; set; }

        [Range(0, 1000)]
        public int Carbs { get; set; }

        [Range(0, 1000)]
        public int Fiber { get; set; }

        [Range(1, 720)]
        public int CookingTimeMinutes { get; set; }

        [StringLength(100)]
        public string WorkoutStage { get; set; } = string.Empty;

        [StringLength(500)]
        public string MacroMarker { get; set; } = string.Empty;

        [StringLength(500)]
        public string MicroMarker { get; set; } = string.Empty;

        [StringLength(1000)]
        public string PromptInstruction { get; set; } = string.Empty;

        [Range(1, 100)]
        public int SatietyIndex { get; set; }

        [StringLength(32)]
        public string FridgeMode { get; set; } = string.Empty;

        [MaxLength(40)]
        public List<string> FridgeProducts { get; set; } = new();
    }

    public sealed class GeneratedRecipeDto
    {
        [Required]
        [StringLength(200, MinimumLength = 2)]
        public string Title { get; set; } = string.Empty;

        [StringLength(120)]
        public string AuthorName { get; set; } = "AI Chef";

        [StringLength(2000)]
        public string Description { get; set; } = string.Empty;

        [StringLength(1000)]
        public string ImageUrl { get; set; } = string.Empty;

        [Range(0, 100000)]
        public decimal Price { get; set; }

        [Range(0, 1000)]
        public int Proteins { get; set; }

        [Range(0, 1000)]
        public int Fats { get; set; }

        [Range(0, 1000)]
        public int Carbs { get; set; }

        [Range(0, 1000)]
        public int Fiber { get; set; }

        [Range(0, 5000)]
        public int Calories { get; set; }

        [StringLength(60)]
        public string MealType { get; set; } = string.Empty;

        [Range(1, 20)]
        public int Portions { get; set; } = 1;

        [StringLength(500)]
        public string Vitamins { get; set; } = string.Empty;

        [StringLength(500)]
        public string MacroElements { get; set; } = string.Empty;

        [StringLength(500)]
        public string MicroElements { get; set; } = string.Empty;

        [Range(1, 720)]
        public int CookingTimeMinutes { get; set; }

        [Range(1, 100)]
        public int SatietyIndex { get; set; }

        [StringLength(100)]
        public string Workout { get; set; } = string.Empty;

        [MaxLength(100)]
        public List<string> Ingredients { get; set; } = new();

        [MaxLength(100)]
        public List<string> Steps { get; set; } = new();
    }

    public sealed class RecipeGenerationResponse
    {
        public string Message { get; set; } = string.Empty;
        public string Prompt { get; set; } = string.Empty;
        public GeneratedRecipeDto Recipe { get; set; } = new();
    }

    public sealed class FridgeAnalyzeResponse
    {
        public string Message { get; set; } = string.Empty;
        public List<string> Products { get; set; } = new();
    }
}
