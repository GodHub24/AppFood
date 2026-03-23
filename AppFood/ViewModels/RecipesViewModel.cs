using AppFood.Models;
using AppFood.Services;

namespace AppFood.ViewModels
{
    public sealed class RecipesViewModel
    {
        private readonly ApiService _apiService;

        public RecipesViewModel(ApiService apiService)
        {
            _apiService = apiService;
        }

        public async Task<RecipesLoadResult> LoadRecipesAsync(RecipeFeedFilter filter)
        {
            ApiResult<List<CommunityRecipePost>> result = await _apiService.GetCommunityPostsAsync(filter);
            if (!result.Success || result.Data is null)
            {
                List<RecipeCard> fallback = AppSession.GenerationHistory
                    .Select(recipe => RecipeCardMapper.FromGeneratedRecipe(recipe, _apiService.NormalizeImageUrl))
                    .OrderByDescending(card => card.CreatedAt)
                    .ToList();

                return RecipesLoadResult.Ok(fallback);
            }

            List<RecipeCard> cards = result.Data
                .Select(post => RecipeCardMapper.FromCommunityPost(post, _apiService.NormalizeImageUrl))
                .OrderByDescending(x => x.CreatedAt)
                .ToList();

            return RecipesLoadResult.Ok(cards);
        }

        public RecipeFeedFilter GetDefaultFilter()
        {
            return new RecipeFeedFilter
            {
                MealType = "Любой",
                MaxCalories = 1200,
                MinProtein = 0,
                MaxFats = 120,
                MaxCarbs = 220,
                MinFiber = 0,
                MaxCookingTime = 180,
                MinSatiety = 1,
                Workout = "Любая",
                IncludeProduct = string.Empty,
                ExcludeProduct = string.Empty,
                MinPortions = 1,
                Vitamins = string.Empty,
                MacroElements = string.Empty,
                MicroElements = string.Empty
            };
        }
    }

    public sealed class RecipesLoadResult
    {
        private RecipesLoadResult(bool success, string errorMessage, IReadOnlyList<RecipeCard> recipes)
        {
            Success = success;
            ErrorMessage = errorMessage;
            Recipes = recipes;
        }

        public bool Success { get; }
        public string ErrorMessage { get; }
        public IReadOnlyList<RecipeCard> Recipes { get; }

        public static RecipesLoadResult Ok(IReadOnlyList<RecipeCard> recipes) => new(true, string.Empty, recipes);
        public static RecipesLoadResult Fail(string errorMessage) => new(false, errorMessage, Array.Empty<RecipeCard>());
    }
}
