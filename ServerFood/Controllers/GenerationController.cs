using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ServerFood.DTOs;
using ServerFood.Helpers;
using ServerFood.Services;

namespace ServerFood.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    [EnableRateLimiting("api")]
    public sealed class GenerationController : ControllerBase
    {
        private const long MaxPhotoSizeBytes = 15 * 1024 * 1024;

        private static readonly HashSet<string> AllowedImageContentTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            "image/jpeg",
            "image/jpg",
            "image/png",
            "image/webp"
        };

        private readonly IGigaChatRecipeService _generationService;
        private readonly ILogger<GenerationController> _logger;

        public GenerationController(IGigaChatRecipeService generationService, ILogger<GenerationController> logger)
        {
            _generationService = generationService;
            _logger = logger;
        }

        [HttpGet("recipe/image")]
        [AllowAnonymous]
        [ResponseCache(Duration = 3600, Location = ResponseCacheLocation.Any)]
        public IActionResult GetRecipeImage([FromQuery] string? dishName, [FromQuery] string? ingredients, [FromQuery] string? query)
        {
            string imageUrl = RecipeImageUrlBuilder.BuildUrl(dishName, ingredients, query);

            return Ok(new
            {
                imageUrl
            });
        }

        [HttpPost("recipe")]
        public async Task<IActionResult> GenerateRecipe([FromBody] RecipeGenerationRequest request, CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid)
            {
                return ValidationProblem(ModelState);
            }

            try
            {
                RecipeGenerationResponse response = await _generationService.GenerateRecipeAsync(request, cancellationToken);
                return Ok(response);
            }
            catch (InvalidOperationException ex)
            {
                _logger.LogWarning("SecurityEvent={Event} Details={Details}", "InvalidGenerationRequest", ex.Message);
                if (IsTransientAiMessage(ex.Message))
                {
                    return StatusCode(StatusCodes.Status503ServiceUnavailable, new
                    {
                        message = ex.Message
                    });
                }

                return BadRequest(new { message = ex.Message });
            }
            catch (TimeoutException ex)
            {
                _logger.LogWarning(ex, "AI generation timeout.");
                return StatusCode(StatusCodes.Status504GatewayTimeout, new
                {
                    message = "AI-сервис не ответил вовремя. Повторите попытку через несколько секунд."
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected generation error.");
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new
                {
                    message = "Сервис генерации временно недоступен."
                });
            }
        }

        [HttpPost("fridge/analyze")]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(MaxPhotoSizeBytes)]
        [RequestFormLimits(MultipartBodyLengthLimit = MaxPhotoSizeBytes, ValueLengthLimit = 4096)]
        public async Task<IActionResult> AnalyzeFridgePhoto(IFormFile? photo, [FromForm] string? manualProducts, CancellationToken cancellationToken)
        {
            if (!string.IsNullOrWhiteSpace(manualProducts) && manualProducts.Length > 4000)
            {
                return BadRequest(new { message = "Список продуктов слишком длинный." });
            }

            if (photo is not null)
            {
                if (photo.Length <= 0 || photo.Length > MaxPhotoSizeBytes)
                {
                    return BadRequest(new { message = "Недопустимый размер файла." });
                }

                if (!AllowedImageContentTypes.Contains(photo.ContentType))
                {
                    return BadRequest(new { message = "Неподдерживаемый тип файла. Разрешены: JPEG/PNG/WEBP." });
                }
            }

            FridgeAnalyzeResponse response = await _generationService.AnalyzeFridgeAsync(photo, manualProducts, cancellationToken);
            return Ok(response);
        }

        private static bool IsTransientAiMessage(string? message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return false;
            }

            return message.Contains("temporarily unavailable", StringComparison.OrdinalIgnoreCase) ||
                   message.Contains("timed out", StringComparison.OrdinalIgnoreCase) ||
                   message.Contains("AI service", StringComparison.OrdinalIgnoreCase) ||
                   message.Contains("AI-сервис", StringComparison.OrdinalIgnoreCase) ||
                   message.Contains("Сервис генерации", StringComparison.OrdinalIgnoreCase) ||
                   message.Contains("временно недоступ", StringComparison.OrdinalIgnoreCase) ||
                   message.Contains("не ответил вовремя", StringComparison.OrdinalIgnoreCase) ||
                   message.Contains("AI-СЃРµСЂРІРёСЃ", StringComparison.OrdinalIgnoreCase) ||
                   message.Contains("РІСЂРµРјРµРЅРЅРѕ РЅРµРґРѕСЃС‚СѓРї", StringComparison.OrdinalIgnoreCase);
        }
    }
}
