namespace AppFood.Models
{
    public class RecipeCard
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
        public string Holiday { get; set; } = string.Empty;
        public string MealType { get; set; } = string.Empty;
        public int Portions { get; set; }
        public string Vitamins { get; set; } = string.Empty;
        public string MacroElements { get; set; } = string.Empty;
        public string MicroElements { get; set; } = string.Empty;
        public int CookingTimeMinutes { get; set; }
        public int SatietyIndex { get; set; }
        public string Workout { get; set; } = string.Empty;
        public double Rating { get; set; }
        public int Views { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public List<string> Ingredients { get; set; } = new();
        public List<string> Steps { get; set; } = new();
        public bool IsFavorite { get; set; }
        public string RecipeKey { get; set; } = string.Empty;
        public int CommunityPostId { get; set; }

        public string AuthorLine => string.IsNullOrWhiteSpace(AuthorName)
            ? "Автор: неизвестен"
            : $"Автор: {AuthorName}";

        public string AuthorHandle
        {
            get
            {
                if (string.IsNullOrWhiteSpace(AuthorName))
                {
                    return "@appfood";
                }

                string normalized = AuthorName.Trim().Replace(" ", string.Empty);
                return normalized.StartsWith('@') ? normalized : "@" + normalized;
            }
        }

        public string NutritionLine => BuildNutritionLine(Calories, Proteins, Fats, Carbs);

        public string PrimaryNutritionBadge => NutritionLine;

        public bool HasPrimaryNutritionBadge => !string.IsNullOrWhiteSpace(PrimaryNutritionBadge);

        public string SecondaryNutritionBadge
        {
            get
            {
                if (Portions <= 1)
                {
                    return string.Empty;
                }

                int calories = Math.Max(0, Calories / Portions);
                int proteins = Math.Max(0, Proteins / Portions);
                int fats = Math.Max(0, Fats / Portions);
                int carbs = Math.Max(0, Carbs / Portions);

                return BuildNutritionLine(calories, proteins, fats, carbs);
            }
        }

        public bool HasSecondaryNutritionBadge => !string.IsNullOrWhiteSpace(SecondaryNutritionBadge);

        public bool HasImage => !string.IsNullOrWhiteSpace(ImageUrl);

        public string DisplayImageSource => string.IsNullOrWhiteSpace(ImageUrl)
            ? string.Empty
            : ImageUrl;

        private static string BuildNutritionLine(int calories, int proteins, int fats, int carbs)
        {
            if (calories <= 0 && proteins <= 0 && fats <= 0 && carbs <= 0)
            {
                return string.Empty;
            }

            return $"КБЖУ: {Math.Max(0, calories)} / {Math.Max(0, proteins)} / {Math.Max(0, fats)} / {Math.Max(0, carbs)}";
        }
    }
}
