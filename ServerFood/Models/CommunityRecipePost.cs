using System.ComponentModel.DataAnnotations;

namespace ServerFood.Models
{
    public class CommunityRecipePost
    {
        [Key]
        public int Id { get; set; }

        public int UserId { get; set; }
        public string AuthorNickname { get; set; } = string.Empty;

        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string PostText { get; set; } = string.Empty;
        public string ImageUrl { get; set; } = string.Empty;
        public string MealType { get; set; } = string.Empty;
        public string WorkoutType { get; set; } = string.Empty;

        public int Portions { get; set; }
        public int Calories { get; set; }
        public int Proteins { get; set; }
        public int Fats { get; set; }
        public int Carbs { get; set; }
        public int Fiber { get; set; }
        public int CookingTimeMinutes { get; set; }
        public int SatietyIndex { get; set; }

        public string Vitamins { get; set; } = string.Empty;
        public string MacroElements { get; set; } = string.Empty;
        public string MicroElements { get; set; } = string.Empty;

        public bool IsFridgeOnly { get; set; }

        public string IngredientsJson { get; set; } = "[]";
        public string StepsJson { get; set; } = "[]";

        public int Likes { get; set; }
        public int Views { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
