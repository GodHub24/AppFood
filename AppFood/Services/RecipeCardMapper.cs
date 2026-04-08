using System.Text;
using System.Text.RegularExpressions;
using AppFood.Models;

namespace AppFood.Services
{
    public static class RecipeCardMapper
    {
        public static RecipeCard FromGeneratedRecipe(
            GeneratedRecipe recipe,
            Func<string?, string>? imageResolver = null,
            string? authorOverride = null,
            int views = 0,
            DateTime? createdAt = null)
        {
            RecipeCard card = new()
            {
                Title = Sanitize(recipe.Title),
                AuthorName = string.IsNullOrWhiteSpace(authorOverride) ? Sanitize(recipe.AuthorName) : Sanitize(authorOverride),
                Description = Sanitize(recipe.Description),
                ImageUrl = ResolveImage(recipe.ImageUrl, imageResolver),
                Price = recipe.Price,
                Proteins = recipe.Proteins,
                Fats = recipe.Fats,
                Carbs = recipe.Carbs,
                Fiber = recipe.Fiber,
                Calories = recipe.Calories,
                Holiday = "Обычный день",
                MealType = Sanitize(recipe.MealType),
                Portions = recipe.Portions,
                Vitamins = Sanitize(recipe.Vitamins),
                MacroElements = Sanitize(recipe.MacroElements),
                MicroElements = Sanitize(recipe.MicroElements),
                CookingTimeMinutes = recipe.CookingTimeMinutes,
                SatietyIndex = recipe.SatietyIndex,
                Workout = Sanitize(recipe.Workout),
                Rating = 0,
                Views = views,
                CreatedAt = createdAt ?? DateTime.UtcNow,
                Ingredients = (recipe.Ingredients ?? new List<string>())
                    .Select(Sanitize)
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .ToList(),
                Steps = (recipe.Steps ?? new List<string>())
                    .Select(Sanitize)
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .ToList()
            };

            if (string.IsNullOrWhiteSpace(card.ImageUrl))
            {
                card.ImageUrl = ApiService.BuildFallbackRecipeImageUrl(card.Title);
            }

            card.RecipeKey = RecipeKeyHelper.Build(card);
            return card;
        }

        public static RecipeCard FromCommunityPost(
            CommunityRecipePost post,
            Func<string?, string>? imageResolver = null)
        {
            RecipeCard card = FromGeneratedRecipe(
                post.Recipe,
                imageResolver,
                string.IsNullOrWhiteSpace(post.AuthorNickname) ? post.Recipe.AuthorName : post.AuthorNickname,
                views: post.Views,
                createdAt: post.CreatedAt);

            card.CommunityPostId = post.Id;
            return card;
        }

        public static RecipeCard FromFavoriteRecipe(
            FavoriteRecipeDto favorite,
            Func<string?, string>? imageResolver = null)
        {
            RecipeCard card = FromGeneratedRecipe(
                favorite.Recipe,
                imageResolver,
                favorite.Recipe.AuthorName,
                views: 0,
                createdAt: favorite.CreatedAt);

            card.RecipeKey = string.IsNullOrWhiteSpace(favorite.RecipeKey)
                ? RecipeKeyHelper.Build(card)
                : favorite.RecipeKey;
            card.IsFavorite = true;
            return card;
        }

        public static GeneratedRecipe ToGeneratedRecipe(RecipeCard card)
        {
            return new GeneratedRecipe
            {
                Title = Sanitize(card.Title),
                AuthorName = Sanitize(card.AuthorName),
                Description = Sanitize(card.Description),
                ImageUrl = card.ImageUrl,
                Price = card.Price,
                Proteins = card.Proteins,
                Fats = card.Fats,
                Carbs = card.Carbs,
                Fiber = card.Fiber,
                Calories = card.Calories,
                MealType = Sanitize(card.MealType),
                Portions = card.Portions,
                Vitamins = Sanitize(card.Vitamins),
                MacroElements = Sanitize(card.MacroElements),
                MicroElements = Sanitize(card.MicroElements),
                CookingTimeMinutes = card.CookingTimeMinutes,
                SatietyIndex = card.SatietyIndex,
                Workout = Sanitize(card.Workout),
                Ingredients = card.Ingredients
                    .Select(Sanitize)
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .ToList(),
                Steps = card.Steps
                    .Select(Sanitize)
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .ToList()
            };
        }

        public static void ApplyFavoriteState(IEnumerable<RecipeCard> cards, IReadOnlySet<string> favoriteKeys)
        {
            foreach (RecipeCard card in cards)
            {
                if (string.IsNullOrWhiteSpace(card.RecipeKey))
                {
                    card.RecipeKey = RecipeKeyHelper.Build(card);
                }

                card.IsFavorite = favoriteKeys.Contains(card.RecipeKey);
            }
        }

        private static string ResolveImage(string? raw, Func<string?, string>? imageResolver)
        {
            string value = Sanitize(raw);
            if (imageResolver is not null)
            {
                value = imageResolver(value);
            }

            return value;
        }

        public static string Sanitize(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            string normalized = TryFixMojibake(value.Trim());
            normalized = Regex.Replace(normalized, @"\s+", " ");
            string[] bannedPhrases =
            {
                "сгенерирован через gigachat api",
                "сгенерирован gigachat api",
                "generated via gigachat",
                "gigachat api",
                "рецепт сгенерирован ai-сервисом",
                "рецепт сгенерирован ai сервисом",
                "recipe generated by ai",
                "объясняй каждый шаг подробно",
                "что делаем, зачем это нужно, как понять готовность, типичные ошибки и советы по подаче"
            };

            string lower = normalized.ToLowerInvariant();
            foreach (string phrase in bannedPhrases)
            {
                int index = lower.IndexOf(phrase, StringComparison.Ordinal);
                while (index >= 0)
                {
                    normalized = normalized.Remove(index, phrase.Length).Trim(' ', '.', ',', ';', ':', '-', '|');
                    lower = normalized.ToLowerInvariant();
                    index = lower.IndexOf(phrase, StringComparison.Ordinal);
                }
            }

            normalized = Regex.Replace(normalized, @"[\s]{2,}", " ");
            normalized = Regex.Replace(normalized, @"([,.;:!?])\1+", "$1");
            normalized = normalized.Trim(' ', ',', '.', ';', ':', '-', '|');

            return normalized;
        }

        private static string TryFixMojibake(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || !LooksLikeMojibake(value))
            {
                return value;
            }

            try
            {
                byte[] bytes = Encoding.Latin1.GetBytes(value);
                string repaired = Encoding.UTF8.GetString(bytes);
                if (!string.IsNullOrWhiteSpace(repaired) && !LooksLikeMojibake(repaired))
                {
                    return repaired;
                }
            }
            catch
            {
            }

            return value;
        }

        private static bool LooksLikeMojibake(string value)
        {
            return value.Contains('Ð') ||
                   value.Contains('Ñ') ||
                   value.Contains('Ã') ||
                   value.Contains('Â') ||
                   value.Contains('\uFFFD');
        }
    }
}
