namespace AppFood.ViewModels
{
    public sealed class GenerationFormInput
    {
        public string DishName { get; set; } = string.Empty;
        public string MealType { get; set; } = "Любой";
        public List<string> DishTypes { get; set; } = new();
        public string IncludeProducts { get; set; } = string.Empty;
        public string ExcludeProducts { get; set; } = string.Empty;
        public int CostBudget { get; set; } = 300;
        public int Calories { get; set; } = 650;
        public int Portions { get; set; } = 2;
        public int Proteins { get; set; } = 35;
        public int Fats { get; set; } = 30;
        public int Carbs { get; set; } = 80;
        public int Fiber { get; set; } = 18;
        public int CookingTimeMinutes { get; set; } = 35;
        public string WorkoutStage { get; set; } = "Без тренировки";
        public string Vitamins { get; set; } = string.Empty;
        public string MacroMarker { get; set; } = string.Empty;
        public string MicroMarker { get; set; } = string.Empty;
        public string PromptInstruction { get; set; } = string.Empty;
        public int SatietyIndex { get; set; } = 72;
        public string FridgeMode { get; set; } = "Не применять";
    }
}
