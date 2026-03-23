using System.Text.Json;
using System.Security.Cryptography;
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
    public sealed class CommunityController : ControllerBase
    {
        private readonly AppDbContext _dbContext;

        public CommunityController(AppDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        [Authorize]
        [HttpPost("posts")]
        public async Task<IActionResult> PublishPost([FromBody] PublishRecipePostRequest request, CancellationToken cancellationToken)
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
                return BadRequest(new { message = "Выберите рецепт из истории генераций." });
            }

            User? user = await _dbContext.Users.FirstOrDefaultAsync(x => x.Id == userId, cancellationToken);
            if (user is null)
            {
                return Unauthorized(new { message = "Сессия недействительна. Выполните вход повторно." });
            }

            List<string> ingredients = InputSanitizer.CleanList(request.Recipe.Ingredients, maxItems: 100, maxItemLength: 160);
            List<string> steps = InputSanitizer.CleanList(request.Recipe.Steps, maxItems: 100, maxItemLength: 300);
            if (!InputSanitizer.TryNormalizePublicImageReference(request.Recipe.ImageUrl, out string normalizedImageUrl))
            {
                return BadRequest(new { message = "Некорректная ссылка на изображение." });
            }

            CommunityRecipePost post = new()
            {
                UserId = user.Id,
                AuthorNickname = InputSanitizer.Clean(user.Nickname, 50),
                Title = InputSanitizer.Clean(request.Recipe.Title, 200),
                Description = InputSanitizer.Clean(request.Recipe.Description, 2000),
                PostText = InputSanitizer.Clean(request.PostText, 1200),
                ImageUrl = normalizedImageUrl,
                MealType = InputSanitizer.Clean(request.Recipe.MealType, 50),
                WorkoutType = InputSanitizer.Clean(request.Recipe.Workout, 100),
                Portions = Math.Clamp(request.Recipe.Portions, 1, 20),
                Calories = Math.Max(0, request.Recipe.Calories),
                Proteins = Math.Max(0, request.Recipe.Proteins),
                Fats = Math.Max(0, request.Recipe.Fats),
                Carbs = Math.Max(0, request.Recipe.Carbs),
                Fiber = Math.Max(0, request.Recipe.Fiber),
                CookingTimeMinutes = Math.Clamp(request.Recipe.CookingTimeMinutes, 1, 720),
                SatietyIndex = Math.Clamp(request.Recipe.SatietyIndex, 1, 100),
                Vitamins = InputSanitizer.Clean(request.Recipe.Vitamins, 500),
                MacroElements = InputSanitizer.Clean(request.Recipe.MacroElements, 500),
                MicroElements = InputSanitizer.Clean(request.Recipe.MicroElements, 500),
                IngredientsJson = JsonSerializer.Serialize(ingredients),
                StepsJson = JsonSerializer.Serialize(steps),
                Likes = RandomNumberGenerator.GetInt32(1, 300),
                Views = RandomNumberGenerator.GetInt32(100, 5000),
                CreatedAt = DateTime.UtcNow
            };

            _dbContext.CommunityRecipePosts.Add(post);
            await _dbContext.SaveChangesAsync(cancellationToken);

            return Ok(ToDto(post));
        }

        [AllowAnonymous]
        [HttpGet("posts")]
        public async Task<IActionResult> GetPosts(
            [FromQuery] string? mealType,
            [FromQuery] int? maxCalories,
            [FromQuery] int? minProtein,
            [FromQuery] int? maxFats,
            [FromQuery] int? maxCarbs,
            [FromQuery] int? minFiber,
            [FromQuery] int? minPortions,
            [FromQuery] string? vitamins,
            [FromQuery] string? macroElements,
            [FromQuery] string? microElements,
            [FromQuery] int? maxCookingTime,
            [FromQuery] int? minSatiety,
            [FromQuery] string? workout,
            [FromQuery] string? includeProduct,
            [FromQuery] string? excludeProduct,
            CancellationToken cancellationToken)
        {
            List<CommunityRecipePost> posts = await _dbContext.CommunityRecipePosts
                .OrderByDescending(x => x.CreatedAt)
                .Take(1000)
                .ToListAsync(cancellationToken);

            IEnumerable<CommunityRecipePostDto> result = posts.Select(ToDto);

            string normalizedMealType = NormalizeFilterValue(mealType);
            if (!IsAnyFilterValue(normalizedMealType))
            {
                result = result.Where(x => MatchesListField(x.Recipe.MealType, normalizedMealType));
            }

            if (maxCalories.HasValue)
            {
                int value = Math.Clamp(maxCalories.Value, 0, 5000);
                result = result.Where(x => x.Recipe.Calories <= value);
            }

            if (minProtein.HasValue)
            {
                int value = Math.Clamp(minProtein.Value, 0, 1000);
                result = result.Where(x => x.Recipe.Proteins >= value);
            }

            if (maxFats.HasValue)
            {
                int value = Math.Clamp(maxFats.Value, 0, 1000);
                result = result.Where(x => x.Recipe.Fats <= value);
            }

            if (maxCarbs.HasValue)
            {
                int value = Math.Clamp(maxCarbs.Value, 0, 1000);
                result = result.Where(x => x.Recipe.Carbs <= value);
            }

            if (minFiber.HasValue)
            {
                int value = Math.Clamp(minFiber.Value, 0, 1000);
                result = result.Where(x => x.Recipe.Fiber >= value);
            }

            if (minPortions.HasValue)
            {
                int value = Math.Clamp(minPortions.Value, 1, 20);
                result = result.Where(x => x.Recipe.Portions >= value);
            }

            string normalizedVitamins = NormalizeFilterValue(vitamins);
            if (!string.IsNullOrWhiteSpace(normalizedVitamins))
            {
                result = result.Where(x => NormalizeFilterValue(x.Recipe.Vitamins).Contains(normalizedVitamins, StringComparison.Ordinal));
            }

            string normalizedMacro = NormalizeFilterValue(macroElements);
            if (!string.IsNullOrWhiteSpace(normalizedMacro))
            {
                result = result.Where(x => NormalizeFilterValue(x.Recipe.MacroElements).Contains(normalizedMacro, StringComparison.Ordinal));
            }

            string normalizedMicro = NormalizeFilterValue(microElements);
            if (!string.IsNullOrWhiteSpace(normalizedMicro))
            {
                result = result.Where(x => NormalizeFilterValue(x.Recipe.MicroElements).Contains(normalizedMicro, StringComparison.Ordinal));
            }

            if (maxCookingTime.HasValue)
            {
                int value = Math.Clamp(maxCookingTime.Value, 1, 720);
                result = result.Where(x => x.Recipe.CookingTimeMinutes <= value);
            }

            if (minSatiety.HasValue)
            {
                int value = Math.Clamp(minSatiety.Value, 1, 100);
                result = result.Where(x => x.Recipe.SatietyIndex >= value);
            }

            string normalizedWorkout = NormalizeFilterValue(workout);
            if (!IsAnyFilterValue(normalizedWorkout))
            {
                result = result.Where(x => MatchesListField(x.Recipe.Workout, normalizedWorkout));
            }

            string normalizedIncludeProduct = NormalizeFilterValue(includeProduct);
            if (!string.IsNullOrWhiteSpace(normalizedIncludeProduct))
            {
                result = result.Where(x => x.Recipe.Ingredients.Any(item =>
                    NormalizeFilterValue(item).Contains(normalizedIncludeProduct, StringComparison.Ordinal)));
            }

            string normalizedExcludeProduct = NormalizeFilterValue(excludeProduct);
            if (!string.IsNullOrWhiteSpace(normalizedExcludeProduct))
            {
                result = result.Where(x => x.Recipe.Ingredients.All(item =>
                    !NormalizeFilterValue(item).Contains(normalizedExcludeProduct, StringComparison.Ordinal)));
            }

            return Ok(result.ToList());
        }

        [Authorize]
        [HttpDelete("posts/{id:int}")]
        public async Task<IActionResult> DeletePost([FromRoute] int id, CancellationToken cancellationToken)
        {
            int userId = GetCurrentUserId();
            if (userId <= 0)
            {
                return Unauthorized(new { message = "Неавторизованный запрос." });
            }

            CommunityRecipePost? post = await _dbContext.CommunityRecipePosts
                .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

            if (post is null)
            {
                return NotFound(new { message = "Пост не найден." });
            }

            if (post.UserId != userId)
            {
                return Forbid();
            }

            _dbContext.CommunityRecipePosts.Remove(post);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return Ok(new { success = true });
        }

        private static CommunityRecipePostDto ToDto(CommunityRecipePost post)
        {
            List<string> ingredients = JsonSerializer.Deserialize<List<string>>(post.IngredientsJson) ?? new List<string>();
            List<string> steps = JsonSerializer.Deserialize<List<string>>(post.StepsJson) ?? new List<string>();
            _ = InputSanitizer.TryNormalizePublicImageReference(post.ImageUrl, out string safeImageUrl);

            return new CommunityRecipePostDto
            {
                Id = post.Id,
                UserId = post.UserId,
                AuthorNickname = post.AuthorNickname,
                PostText = post.PostText,
                CreatedAt = post.CreatedAt,
                Likes = post.Likes,
                Views = post.Views,
                Recipe = new GeneratedRecipeDto
                {
                    Title = post.Title,
                    AuthorName = post.AuthorNickname,
                    Description = post.Description,
                    ImageUrl = safeImageUrl,
                    Price = 0,
                    Proteins = post.Proteins,
                    Fats = post.Fats,
                    Carbs = post.Carbs,
                    Fiber = post.Fiber,
                    Calories = post.Calories,
                    MealType = post.MealType,
                    Portions = post.Portions,
                    Vitamins = post.Vitamins,
                    MacroElements = post.MacroElements,
                    MicroElements = post.MicroElements,
                    CookingTimeMinutes = post.CookingTimeMinutes,
                    SatietyIndex = post.SatietyIndex,
                    Workout = post.WorkoutType,
                    Ingredients = ingredients,
                    Steps = steps
                }
            };
        }

        private static bool IsAnyFilterValue(string value)
        {
            return string.IsNullOrWhiteSpace(value) ||
                   value is "любой" or "любая" or "any";
        }

        private static string NormalizeFilterValue(string? value)
        {
            return InputSanitizer.Clean(value, 120).ToLowerInvariant();
        }

        private static bool MatchesListField(string? raw, string expected)
        {
            string normalized = NormalizeFilterValue(raw);
            if (normalized == expected)
            {
                return true;
            }

            return normalized
                .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(item => item == expected);
        }

        private int GetCurrentUserId()
        {
            string? raw = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                ?? User.FindFirst("sub")?.Value;

            return int.TryParse(raw, out int userId) ? userId : 0;
        }
    }
}
