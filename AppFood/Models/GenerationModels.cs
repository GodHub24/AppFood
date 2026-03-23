namespace AppFood.Models
{
    public class RecipeGenerationRequest
    {
        public int UserId { get; set; }
        public string DishName { get; set; } = string.Empty;
        public string MealType { get; set; } = string.Empty;
        public List<string> DishTypes { get; set; } = new();
        public string IncludeProducts { get; set; } = string.Empty;
        public string ExcludeProducts { get; set; } = string.Empty;
        public int CostBudget { get; set; }
        public List<string> Vitamins { get; set; } = new();
        public int Calories { get; set; }
        public int Portions { get; set; } = 1;
        public int Proteins { get; set; }
        public int Fats { get; set; }
        public int Carbs { get; set; }
        public int Fiber { get; set; }
        public int CookingTimeMinutes { get; set; }
        public string WorkoutStage { get; set; } = string.Empty;
        public string MacroMarker { get; set; } = string.Empty;
        public string MicroMarker { get; set; } = string.Empty;
        public string PromptInstruction { get; set; } = string.Empty;
        public int SatietyIndex { get; set; }
        public string FridgeMode { get; set; } = string.Empty;
        public List<string> FridgeProducts { get; set; } = new();
    }

    public class GeneratedRecipe
    {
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
        public List<string> Ingredients { get; set; } = new();
        public List<string> Steps { get; set; } = new();
    }

    public class RecipeGenerationResponse
    {
        public string Message { get; set; } = string.Empty;
        public string Prompt { get; set; } = string.Empty;
        public GeneratedRecipe Recipe { get; set; } = new();
    }

    public class FridgeAnalyzeResponse
    {
        public string Message { get; set; } = string.Empty;
        public List<string> Products { get; set; } = new();
    }

    public class PublishRecipePostRequest
    {
        public int UserId { get; set; }
        public string PostText { get; set; } = string.Empty;
        public GeneratedRecipe Recipe { get; set; } = new();
    }

    public class CommunityRecipePost
    {
        public int Id { get; set; }
        public int UserId { get; set; }
        public string AuthorNickname { get; set; } = string.Empty;
        public string PostText { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public int Likes { get; set; }
        public int Views { get; set; }
        public GeneratedRecipe Recipe { get; set; } = new();
    }

    public class RecipeFeedFilter
    {
        public string MealType { get; set; } = "Любой";
        public int MaxCalories { get; set; } = 2000;
        public int MinProtein { get; set; }
        public int MaxFats { get; set; } = 100;
        public int MaxCarbs { get; set; } = 250;
        public int MinFiber { get; set; }
        public int MinPortions { get; set; } = 1;
        public string Vitamins { get; set; } = string.Empty;
        public string MacroElements { get; set; } = string.Empty;
        public string MicroElements { get; set; } = string.Empty;
        public int MaxCookingTime { get; set; } = 180;
        public int MinSatiety { get; set; }
        public string Workout { get; set; } = "Любая";
        public string IncludeProduct { get; set; } = string.Empty;
        public string ExcludeProduct { get; set; } = string.Empty;
    }
}
