using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using ServerFood.Data;
using ServerFood.DTOs;
using ServerFood.Helpers;
using ServerFood.Models;

namespace ServerFood.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    [EnableRateLimiting("api")]
    public sealed class FavoritesController : ControllerBase
    {
        private readonly AppDbContext _dbContext;

        public FavoritesController(AppDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        [HttpGet]
        public async Task<IActionResult> GetFavorites(CancellationToken cancellationToken)
        {
            int userId = GetCurrentUserId();
            if (userId <= 0)
            {
                return Unauthorized(new { message = "Неавторизованный запрос." });
            }

            List<FavoriteRecipe> rows = await _dbContext.FavoriteRecipes
                .Where(x => x.UserId == userId)
                .OrderByDescending(x => x.CreatedAt)
                .ToListAsync(cancellationToken);

            List<FavoriteRecipeDto> favorites = rows.Select(ToDto).ToList();
            return Ok(favorites);
        }

        [HttpPost("toggle")]
        public async Task<IActionResult> Toggle([FromBody] ToggleFavoriteRequest request, CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid)
            {
                return ValidationProblem(ModelState);
            }

            int userId = GetCurrentUserId();
            if (userId <= 0)
            {
                return Unauthorized(new { message = "Неавторизованный запрос." });
            }

            if (request.Recipe is null || string.IsNullOrWhiteSpace(request.Recipe.Title))
            {
                return BadRequest(new { message = "Передайте корректный рецепт." });
            }

            User? user = await _dbContext.Users.FirstOrDefaultAsync(x => x.Id == userId, cancellationToken);
            if (user is null)
            {
                return Unauthorized(new { message = "Сессия недействительна. Выполните вход повторно." });
            }

            string recipeKey = RecipeKeyBuilder.Build(request.Recipe);
            FavoriteRecipe? existing = await _dbContext.FavoriteRecipes
                .FirstOrDefaultAsync(x => x.UserId == userId && x.RecipeKey == recipeKey, cancellationToken);

            if (existing is not null)
            {
                _dbContext.FavoriteRecipes.Remove(existing);
                await _dbContext.SaveChangesAsync(cancellationToken);

                return Ok(new ToggleFavoriteResponse
                {
                    IsFavorite = false,
                    Favorite = null
                });
            }

            List<string> ingredients = InputSanitizer.CleanList(request.Recipe.Ingredients, maxItems: 100, maxItemLength: 160);
            List<string> steps = InputSanitizer.CleanList(request.Recipe.Steps, maxItems: 100, maxItemLength: 300);
            if (!InputSanitizer.TryNormalizePublicImageReference(request.Recipe.ImageUrl, out string normalizedImageUrl))
            {
                return BadRequest(new { message = "Некорректная ссылка на изображение." });
            }

            FavoriteRecipe favorite = new()
            {
                UserId = userId,
                RecipeKey = recipeKey,
                CreatedAt = DateTime.UtcNow,
                Title = InputSanitizer.Clean(request.Recipe.Title, 200),
                AuthorName = string.IsNullOrWhiteSpace(request.Recipe.AuthorName)
                    ? InputSanitizer.Clean(user.Nickname, 50)
                    : InputSanitizer.Clean(request.Recipe.AuthorName, 120),
                Description = InputSanitizer.Clean(request.Recipe.Description, 2000),
                ImageUrl = normalizedImageUrl,
                Price = Math.Max(0, request.Recipe.Price),
                Proteins = Math.Max(0, request.Recipe.Proteins),
                Fats = Math.Max(0, request.Recipe.Fats),
                Carbs = Math.Max(0, request.Recipe.Carbs),
                Fiber = Math.Max(0, request.Recipe.Fiber),
                Calories = Math.Max(0, request.Recipe.Calories),
                MealType = InputSanitizer.Clean(request.Recipe.MealType, 50),
                Portions = Math.Clamp(request.Recipe.Portions, 1, 20),
                Vitamins = InputSanitizer.Clean(request.Recipe.Vitamins, 500),
                MacroElements = InputSanitizer.Clean(request.Recipe.MacroElements, 500),
                MicroElements = InputSanitizer.Clean(request.Recipe.MicroElements, 500),
                CookingTimeMinutes = Math.Clamp(request.Recipe.CookingTimeMinutes, 1, 720),
                SatietyIndex = Math.Clamp(request.Recipe.SatietyIndex, 1, 100),
                Workout = InputSanitizer.Clean(request.Recipe.Workout, 100),
                IngredientsJson = JsonSerializer.Serialize(ingredients),
                StepsJson = JsonSerializer.Serialize(steps)
            };

            _dbContext.FavoriteRecipes.Add(favorite);
            await _dbContext.SaveChangesAsync(cancellationToken);

            return Ok(new ToggleFavoriteResponse
            {
                IsFavorite = true,
                Favorite = ToDto(favorite)
            });
        }

        private static FavoriteRecipeDto ToDto(FavoriteRecipe favorite)
        {
            List<string> ingredients = JsonSerializer.Deserialize<List<string>>(favorite.IngredientsJson) ?? new List<string>();
            List<string> steps = JsonSerializer.Deserialize<List<string>>(favorite.StepsJson) ?? new List<string>();
            _ = InputSanitizer.TryNormalizePublicImageReference(favorite.ImageUrl, out string safeImageUrl);

            return new FavoriteRecipeDto
            {
                Id = favorite.Id,
                UserId = favorite.UserId,
                RecipeKey = favorite.RecipeKey,
                CreatedAt = favorite.CreatedAt,
                Recipe = new GeneratedRecipeDto
                {
                    Title = favorite.Title,
                    AuthorName = favorite.AuthorName,
                    Description = favorite.Description,
                    ImageUrl = safeImageUrl,
                    Price = favorite.Price,
                    Proteins = favorite.Proteins,
                    Fats = favorite.Fats,
                    Carbs = favorite.Carbs,
                    Fiber = favorite.Fiber,
                    Calories = favorite.Calories,
                    MealType = favorite.MealType,
                    Portions = favorite.Portions,
                    Vitamins = favorite.Vitamins,
                    MacroElements = favorite.MacroElements,
                    MicroElements = favorite.MicroElements,
                    CookingTimeMinutes = favorite.CookingTimeMinutes,
                    SatietyIndex = favorite.SatietyIndex,
                    Workout = favorite.Workout,
                    Ingredients = ingredients,
                    Steps = steps
                }
            };
        }

        private int GetCurrentUserId()
        {
            string? raw = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                ?? User.FindFirst("sub")?.Value;

            return int.TryParse(raw, out int userId) ? userId : 0;
        }
    }
}
