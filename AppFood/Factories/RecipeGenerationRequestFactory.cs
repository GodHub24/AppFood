using AppFood.Models;
using AppFood.ViewModels;

namespace AppFood.Factories
{
    public sealed class RecipeGenerationRequestFactory : IRecipeGenerationRequestFactory
    {
        public RecipeGenerationRequest Build(
            int userId,
            GenerationFormInput input,
            IReadOnlyCollection<string> vitamins,
            IReadOnlyCollection<string> fridgeProducts)
        {
            List<string> fridgeList = fridgeProducts
                .Select(x => x.Trim())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            string includeProducts = input.IncludeProducts?.Trim() ?? string.Empty;
            string fridgeMode = input.FridgeMode?.Trim() ?? "Не применять";
            bool useFridgeProducts = fridgeMode is "Применить" or "Смешанно" or "Только из холодильника";

            List<string> effectiveFridgeProducts = useFridgeProducts
                ? fridgeList
                : new List<string>();

            if ((fridgeMode == "Применить" || fridgeMode == "Смешанно") && effectiveFridgeProducts.Count > 0)
            {
                includeProducts = string.IsNullOrWhiteSpace(includeProducts)
                    ? string.Join(", ", effectiveFridgeProducts)
                    : includeProducts + ", " + string.Join(", ", effectiveFridgeProducts);
            }

            if (fridgeMode == "Только из холодильника")
            {
                includeProducts = string.Join(", ", effectiveFridgeProducts);
            }

            string promptInstruction = input.PromptInstruction?.Trim() ?? string.Empty;
            string microMarker = input.MicroMarker?.Trim() ?? string.Empty;

            List<string> vitaminsFromInput = (input.Vitamins ?? string.Empty)
                .Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToList();

            List<string> mergedVitamins = vitamins
                .Concat(vitaminsFromInput)
                .Select(x => x.Trim())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            return new RecipeGenerationRequest
            {
                UserId = userId,
                DishName = string.IsNullOrWhiteSpace(input.DishName) ? string.Empty : input.DishName.Trim(),
                MealType = string.IsNullOrWhiteSpace(input.MealType) ? "Любой" : input.MealType.Trim(),
                DishTypes = input.DishTypes
                    .Select(x => x.Trim())
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Take(1)
                    .ToList(),
                IncludeProducts = includeProducts,
                ExcludeProducts = input.ExcludeProducts?.Trim() ?? string.Empty,
                CostBudget = Math.Max(0, input.CostBudget),
                Vitamins = mergedVitamins,
                Calories = input.Calories,
                Portions = Math.Max(1, input.Portions),
                Proteins = Math.Max(1, input.Proteins),
                Fats = Math.Max(1, input.Fats),
                Carbs = Math.Max(1, input.Carbs),
                Fiber = Math.Max(1, input.Fiber),
                CookingTimeMinutes = Math.Max(1, input.CookingTimeMinutes),
                WorkoutStage = input.WorkoutStage?.Trim() ?? "Без тренировки",
                MacroMarker = input.MacroMarker?.Trim() ?? string.Empty,
                MicroMarker = microMarker,
                PromptInstruction = promptInstruction,
                SatietyIndex = Math.Max(1, input.SatietyIndex),
                FridgeMode = fridgeMode,
                FridgeProducts = effectiveFridgeProducts
            };
        }
    }
}
