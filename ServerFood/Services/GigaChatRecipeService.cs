using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using ServerFood.DTOs;
using ServerFood.Helpers;
using ServerFood.Options;

namespace ServerFood.Services
{
    public interface IGigaChatRecipeService
    {
        Task<RecipeGenerationResponse> GenerateRecipeAsync(RecipeGenerationRequest request, CancellationToken cancellationToken);
        FridgeAnalyzeResponse AnalyzeFridge(string? fileName, string? manualProducts);
    }

    public sealed class GigaChatRecipeService : IGigaChatRecipeService
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly GigaChatOptions _options;
        private readonly ILogger<GigaChatRecipeService> _logger;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ISecretProvider _secretProvider;
        private readonly SemaphoreSlim _tokenLock = new(1, 1);

        private string _accessToken = string.Empty;
        private DateTimeOffset _accessTokenExpiresAt = DateTimeOffset.MinValue;
        private string _apiKeyFingerprint = string.Empty;

        public GigaChatRecipeService(
            IOptions<GigaChatOptions> options,
            ILogger<GigaChatRecipeService> logger,
            IHttpClientFactory httpClientFactory,
            ISecretProvider secretProvider)
        {
            _options = options.Value;
            _logger = logger;
            _httpClientFactory = httpClientFactory;
            _secretProvider = secretProvider;
        }

        public async Task<RecipeGenerationResponse> GenerateRecipeAsync(
            RecipeGenerationRequest request,
            CancellationToken cancellationToken)
        {
            RecipeGenerationRequest normalized = NormalizeRequest(request);

            if (string.IsNullOrWhiteSpace(normalized.DishName))
            {
                throw new InvalidOperationException("Для генерации нужно указать название блюда.");
            }

            _ = ResolveApiKey();

            string prompt = BuildPrompt(normalized);
            string token = await GetAccessTokenAsync(cancellationToken);

            GeneratedRecipeDto recipe;
            try
            {
                recipe = await GenerateRecipeViaApiAsync(normalized, prompt, token, cancellationToken);
            }
            catch (TimeoutException)
            {
                throw;
            }
            catch (InvalidOperationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "AI generation failed with unexpected error.");
                throw new InvalidOperationException("AI-сервис временно недоступен.");
            }

            return new RecipeGenerationResponse
            {
                Message = "Рецепт сгенерирован AI-сервисом.",
                Prompt = prompt,
                Recipe = recipe
            };
        }

        public FridgeAnalyzeResponse AnalyzeFridge(string? fileName, string? manualProducts)
        {
            HashSet<string> products = new(StringComparer.OrdinalIgnoreCase);

            if (!string.IsNullOrWhiteSpace(fileName))
            {
                string sanitized = Path.GetFileNameWithoutExtension(fileName);
                foreach (string token in Regex.Split(sanitized, @"[\s_\-\.,;]+", RegexOptions.Compiled))
                {
                    string value = InputSanitizer.Clean(token, 40);
                    if (value.Length >= 2)
                    {
                        products.Add(value);
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(manualProducts))
            {
                foreach (string item in manualProducts.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    string value = InputSanitizer.Clean(item, 40);
                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        products.Add(value);
                    }
                }
            }

            List<string> result = products.Take(60).ToList();
            return new FridgeAnalyzeResponse
            {
                Message = result.Count == 0
                    ? "Распознанные продукты не найдены. Добавьте продукты вручную."
                    : "Список продуктов обновлён. При необходимости отредактируйте его вручную.",
                Products = result
            };
        }

        private async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
        {
            if (!string.IsNullOrWhiteSpace(_accessToken) &&
                _accessTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(1))
            {
                return _accessToken;
            }

            await _tokenLock.WaitAsync(cancellationToken);
            try
            {
                if (!string.IsNullOrWhiteSpace(_accessToken) &&
                    _accessTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(1))
                {
                    return _accessToken;
                }

                using HttpClient client = _httpClientFactory.CreateClient("GigaChat");
                string apiKey = ResolveApiKey();

                const int maxAttempts = 3;
                for (int attempt = 1; attempt <= maxAttempts; attempt++)
                {
                    using HttpRequestMessage request = new(HttpMethod.Post, _options.OAuthUrl);
                    request.Headers.TryAddWithoutValidation("Authorization", $"Basic {apiKey}");
                    request.Headers.TryAddWithoutValidation("RqUID", Guid.NewGuid().ToString());
                    request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["scope"] = string.IsNullOrWhiteSpace(_options.Scope) ? "GIGACHAT_API_PERS" : _options.Scope
                    });
                    request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/x-www-form-urlencoded");

                    using CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    timeoutCts.CancelAfter(TimeSpan.FromSeconds(15));

                    using HttpResponseMessage response = await client.SendAsync(request, timeoutCts.Token);
                    string raw = await response.Content.ReadAsStringAsync(timeoutCts.Token);

                    if (response.IsSuccessStatusCode)
                    {
                        OAuthTokenResponse? tokenResponse = JsonSerializer.Deserialize<OAuthTokenResponse>(raw, JsonOptions);
                        if (tokenResponse is null || string.IsNullOrWhiteSpace(tokenResponse.AccessToken))
                        {
                            throw new InvalidOperationException("AI OAuth ответ не содержит access token.");
                        }

                        _accessToken = tokenResponse.AccessToken.Trim();
                        _accessTokenExpiresAt = ResolveTokenExpiration(tokenResponse.ExpiresAt);
                        return _accessToken;
                    }

                    bool canRetry = attempt < maxAttempts && IsTransient(response.StatusCode);
                    _logger.LogWarning(
                        "AI OAuth failed. Attempt={Attempt}; Status={Status}; Body={Body}",
                        attempt,
                        response.StatusCode,
                        Truncate(raw, 300));

                    if (!canRetry)
                    {
                        throw new InvalidOperationException("Не удалось получить токен AI-сервиса.");
                    }

                    await Task.Delay(TimeSpan.FromMilliseconds(200 * attempt), cancellationToken);
                }
            }
            catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException("Превышено время ожидания AI OAuth.", ex);
            }
            finally
            {
                _tokenLock.Release();
            }

            throw new InvalidOperationException("Не удалось получить токен AI-сервиса.");
        }

        private async Task<GeneratedRecipeDto> GenerateRecipeViaApiAsync(
            RecipeGenerationRequest request,
            string prompt,
            string accessToken,
            CancellationToken cancellationToken)
        {
            using HttpClient client = _httpClientFactory.CreateClient("GigaChat");

            string formatInstructions =
                "Верни только JSON без markdown и комментариев. " +
                "Обязательные поля: title, imageUrl, ingredients, steps. " +
                "imageUrl должен быть HTTPS-ссылкой на изображение готового блюда. " +
                "Поля vitamins, macroElements и microElements заполняй конкретными значениями.";

            ChatCompletionsRequest payload = new()
            {
                Model = string.IsNullOrWhiteSpace(_options.Model) ? "GigaChat-Pro" : _options.Model,
                Temperature = 0.3m,
                MaxTokens = 1800,
                Messages = new List<ChatMessage>
                {
                    new()
                    {
                        Role = "system",
                        Content = "Ты шеф-повар и нутрициолог. Возвращай только валидный JSON."
                    },
                    new()
                    {
                        Role = "user",
                        Content = $"{prompt}\n\n{formatInstructions}"
                    }
                }
            };

            string payloadJson = JsonSerializer.Serialize(payload, JsonOptions);
            const int maxAttempts = 3;

            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                using HttpRequestMessage apiRequest = new(HttpMethod.Post, _options.ApiUrl);
                apiRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                apiRequest.Content = new StringContent(payloadJson, Encoding.UTF8, "application/json");

                using CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(TimeSpan.FromSeconds(25));

                using HttpResponseMessage response = await client.SendAsync(apiRequest, timeoutCts.Token);
                string raw = await response.Content.ReadAsStringAsync(timeoutCts.Token);

                if (response.IsSuccessStatusCode)
                {
                    ChatCompletionsResponse? completion = JsonSerializer.Deserialize<ChatCompletionsResponse>(raw, JsonOptions);
                    string content = completion?.Choices?.FirstOrDefault()?.Message?.Content?.Trim() ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(content))
                    {
                        throw new InvalidOperationException("AI-сервис вернул пустой ответ.");
                    }

                    return ParseGeneratedRecipe(content, request);
                }

                bool canRetry = attempt < maxAttempts && IsTransient(response.StatusCode);
                _logger.LogWarning(
                    "AI completion failed. Attempt={Attempt}; Status={Status}; Body={Body}",
                    attempt,
                    response.StatusCode,
                    Truncate(raw, 300));

                if (!canRetry)
                {
                    throw new InvalidOperationException("AI-сервис вернул ошибку при генерации рецепта.");
                }

                await Task.Delay(TimeSpan.FromMilliseconds(250 * attempt), cancellationToken);
            }

            throw new InvalidOperationException("AI-сервис временно недоступен.");
        }

        private static RecipeGenerationRequest NormalizeRequest(RecipeGenerationRequest request)
        {
            return new RecipeGenerationRequest
            {
                UserId = Math.Max(0, request.UserId),
                DishName = InputSanitizer.Clean(request.DishName, 120),
                MealType = InputSanitizer.Clean(request.MealType, 50),
                IncludeProducts = InputSanitizer.Clean(request.IncludeProducts, 1000),
                ExcludeProducts = InputSanitizer.Clean(request.ExcludeProducts, 1000),
                Vitamins = InputSanitizer.CleanList(request.Vitamins, maxItems: 20, maxItemLength: 50),
                Calories = Math.Clamp(request.Calories, 0, 5000),
                Portions = Math.Clamp(request.Portions, 1, 20),
                Proteins = Math.Clamp(request.Proteins, 0, 1000),
                Fats = Math.Clamp(request.Fats, 0, 1000),
                Carbs = Math.Clamp(request.Carbs, 0, 1000),
                Fiber = Math.Clamp(request.Fiber, 0, 1000),
                CookingTimeMinutes = Math.Clamp(request.CookingTimeMinutes, 1, 720),
                WorkoutStage = InputSanitizer.Clean(request.WorkoutStage, 100),
                MacroMarker = InputSanitizer.Clean(request.MacroMarker, 500),
                MicroMarker = InputSanitizer.Clean(request.MicroMarker, 500),
                PromptInstruction = InputSanitizer.Clean(request.PromptInstruction, 1000),
                SatietyIndex = Math.Clamp(request.SatietyIndex, 1, 100),
                FridgeMode = InputSanitizer.Clean(request.FridgeMode, 32),
                FridgeProducts = InputSanitizer.CleanList(request.FridgeProducts, maxItems: 40, maxItemLength: 40)
            };
        }

        private static GeneratedRecipeDto ParseGeneratedRecipe(string modelContent, RecipeGenerationRequest request)
        {
            string json = ExtractJson(modelContent);
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = SelectPayloadRoot(document.RootElement);

            string title = GetRequiredString(root, "Название блюда не получено от AI-сервиса.", "title", "name", "dishName", "dish");
            string imageUrlRaw = GetRequiredString(root, "Ссылка на изображение не получена от AI-сервиса.", "imageUrl", "image_url", "image", "photoUrl", "pictureUrl");
            if (!InputSanitizer.TryGetSafeHttpUri(imageUrlRaw, out Uri? imageUri) || imageUri is null || imageUri.Scheme != Uri.UriSchemeHttps)
            {
                throw new InvalidOperationException("AI-сервис вернул небезопасную ссылку на изображение.");
            }

            List<string> ingredients = InputSanitizer.CleanList(
                GetRequiredStringList(root, "AI-сервис не вернул список ингредиентов.", "ingredients", "ingredientList", "products", "items"),
                maxItems: 100,
                maxItemLength: 160);

            List<string> steps = InputSanitizer.CleanList(
                GetRequiredStringList(root, "AI-сервис не вернул пошаговый рецепт.", "steps", "instructions", "method", "recipeSteps"),
                maxItems: 100,
                maxItemLength: 300);

            return new GeneratedRecipeDto
            {
                Title = InputSanitizer.Clean(title, 200),
                AuthorName = "AI Chef",
                Description = InputSanitizer.Clean(GetString(root, "Рецепт сгенерирован AI-сервисом.", "description", "summary"), 2000),
                ImageUrl = imageUri.ToString(),
                Price = 0,
                Proteins = Math.Max(0, GetInt(root, request.Proteins, "proteins", "protein")),
                Fats = Math.Max(0, GetInt(root, request.Fats, "fats", "fat")),
                Carbs = Math.Max(0, GetInt(root, request.Carbs, "carbs", "carbohydrates")),
                Fiber = Math.Max(0, GetInt(root, request.Fiber, "fiber", "fibre")),
                Calories = Math.Max(0, GetInt(root, request.Calories, "calories", "kcal")),
                MealType = InputSanitizer.Clean(GetString(root, request.MealType, "mealType", "meal_type"), 50),
                Portions = Math.Clamp(GetInt(root, request.Portions, "portions", "servings"), 1, 20),
                Vitamins = InputSanitizer.Clean(GetString(root, ResolveFallbackValue(string.Join(", ", request.Vitamins)), "vitamins"), 500),
                MacroElements = InputSanitizer.Clean(GetString(root, ResolveFallbackValue(request.MacroMarker), "macroElements", "macro_elements"), 500),
                MicroElements = InputSanitizer.Clean(GetString(root, ResolveFallbackValue(request.MicroMarker), "microElements", "micro_elements"), 500),
                CookingTimeMinutes = Math.Clamp(GetInt(root, request.CookingTimeMinutes, "cookingTimeMinutes", "cooking_time_minutes", "cookingTime"), 1, 720),
                SatietyIndex = Math.Clamp(GetInt(root, request.SatietyIndex, "satietyIndex", "satiety_index"), 1, 100),
                Workout = InputSanitizer.Clean(GetString(root, request.WorkoutStage, "workout", "workoutStage"), 100),
                Ingredients = ingredients,
                Steps = steps
            };
        }

        private static JsonElement SelectPayloadRoot(JsonElement root)
        {
            if (root.ValueKind != JsonValueKind.Object)
            {
                return root;
            }

            if (TryGetProperty(root, out JsonElement nested, "recipe", "result", "data") &&
                nested.ValueKind == JsonValueKind.Object)
            {
                return nested;
            }

            return root;
        }

        private static string BuildPrompt(RecipeGenerationRequest request)
        {
            StringBuilder sb = new();
            sb.AppendLine("Сгенерируй рецепт строго под параметры пользователя.");
            sb.AppendLine($"Название блюда: {request.DishName}");
            sb.AppendLine($"Тип приёма пищи: {request.MealType}");
            sb.AppendLine($"Добавить продукты: {request.IncludeProducts}");
            sb.AppendLine($"Исключить продукты: {request.ExcludeProducts}");
            sb.AppendLine($"Режим холодильника: {request.FridgeMode}");
            sb.AppendLine($"Продукты из холодильника: {string.Join(", ", request.FridgeProducts)}");
            sb.AppendLine($"Калории: {request.Calories}");
            sb.AppendLine($"Порции: {request.Portions}");
            sb.AppendLine($"Белки/Жиры/Углеводы/Клетчатка: {request.Proteins}/{request.Fats}/{request.Carbs}/{request.Fiber}");
            sb.AppendLine($"Время приготовления (мин): {request.CookingTimeMinutes}");
            sb.AppendLine($"Этап тренировки: {request.WorkoutStage}");
            sb.AppendLine($"Витамины: {string.Join(", ", request.Vitamins)}");
            sb.AppendLine($"Макроэлементы: {request.MacroMarker}");
            sb.AppendLine($"Микроэлементы: {request.MicroMarker}");
            if (!string.IsNullOrWhiteSpace(request.PromptInstruction))
            {
                sb.AppendLine($"Дополнительные инструкции: {request.PromptInstruction}");
            }

            sb.AppendLine($"Индекс насыщения: {request.SatietyIndex}");
            sb.AppendLine("Верни JSON с полями title, imageUrl, ingredients, steps и дополнительными параметрами.");
            return sb.ToString();
        }

        private static string ResolveFallbackValue(string? raw)
        {
            return string.IsNullOrWhiteSpace(raw) ? "Не указано" : raw.Trim();
        }

        private static string ExtractJson(string text)
        {
            string trimmed = text.Trim();
            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                trimmed = Regex.Replace(trimmed, "^```[a-zA-Z]*", string.Empty).Trim();
                trimmed = Regex.Replace(trimmed, "```$", string.Empty).Trim();
            }

            int firstBrace = trimmed.IndexOf('{');
            int lastBrace = trimmed.LastIndexOf('}');
            if (firstBrace >= 0 && lastBrace > firstBrace)
            {
                return trimmed.Substring(firstBrace, lastBrace - firstBrace + 1);
            }

            return trimmed;
        }

        private static string GetRequiredString(JsonElement root, string error, params string[] names)
        {
            string value = GetString(root, string.Empty, names);
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new InvalidOperationException(error);
            }

            return value;
        }

        private static List<string> GetRequiredStringList(JsonElement root, string error, params string[] names)
        {
            List<string> items = GetStringList(root, names);
            if (items.Count == 0)
            {
                throw new InvalidOperationException(error);
            }

            return items;
        }

        private static string GetString(JsonElement root, string fallback, params string[] names)
        {
            if (TryGetProperty(root, out JsonElement property, names) &&
                property.ValueKind == JsonValueKind.String)
            {
                string? value = property.GetString();
                if (!string.IsNullOrWhiteSpace(value))
                {
                    return value.Trim();
                }
            }

            return fallback;
        }

        private static int GetInt(JsonElement root, int fallback, params string[] names)
        {
            if (TryGetProperty(root, out JsonElement property, names))
            {
                if (property.ValueKind == JsonValueKind.Number && property.TryGetInt32(out int value))
                {
                    return value;
                }

                if (property.ValueKind == JsonValueKind.String &&
                    int.TryParse(property.GetString(), out int parsed))
                {
                    return parsed;
                }
            }

            return fallback;
        }

        private static List<string> GetStringList(JsonElement root, params string[] names)
        {
            if (!TryGetProperty(root, out JsonElement property, names))
            {
                return new List<string>();
            }

            if (property.ValueKind == JsonValueKind.Array)
            {
                return property
                    .EnumerateArray()
                    .SelectMany(item =>
                    {
                        if (item.ValueKind == JsonValueKind.String)
                        {
                            return new[] { item.GetString()?.Trim() ?? string.Empty };
                        }

                        if (item.ValueKind == JsonValueKind.Object &&
                            TryGetProperty(item, out JsonElement textValue, "text", "value") &&
                            textValue.ValueKind == JsonValueKind.String)
                        {
                            return new[] { textValue.GetString()?.Trim() ?? string.Empty };
                        }

                        return Array.Empty<string>();
                    })
                    .Where(item => !string.IsNullOrWhiteSpace(item))
                    .ToList();
            }

            if (property.ValueKind == JsonValueKind.String)
            {
                string raw = property.GetString() ?? string.Empty;
                return raw
                    .Split(new[] { '\n', ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(line => Regex.Replace(line, @"^\d+[\).\s-]+", string.Empty).Trim())
                    .Where(item => !string.IsNullOrWhiteSpace(item))
                    .ToList();
            }

            return new List<string>();
        }

        private static bool TryGetProperty(JsonElement root, out JsonElement value, params string[] names)
        {
            value = default;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            HashSet<string> normalizedNames = names
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Select(NormalizeName)
                .ToHashSet(StringComparer.Ordinal);

            foreach (JsonProperty property in root.EnumerateObject())
            {
                if (normalizedNames.Contains(NormalizeName(property.Name)))
                {
                    value = property.Value;
                    return true;
                }
            }

            return false;
        }

        private static string NormalizeName(string name)
        {
            StringBuilder sb = new(name.Length);
            foreach (char ch in name)
            {
                if (char.IsLetterOrDigit(ch))
                {
                    sb.Append(char.ToLowerInvariant(ch));
                }
            }

            return sb.ToString();
        }

        private static DateTimeOffset ResolveTokenExpiration(long expiresAt)
        {
            if (expiresAt <= 0)
            {
                return DateTimeOffset.UtcNow.AddMinutes(25);
            }

            try
            {
                if (expiresAt > 10_000_000_000)
                {
                    return DateTimeOffset.FromUnixTimeMilliseconds(expiresAt);
                }

                return DateTimeOffset.FromUnixTimeSeconds(expiresAt);
            }
            catch
            {
                return DateTimeOffset.UtcNow.AddMinutes(25);
            }
        }

        private static bool IsTransient(HttpStatusCode statusCode)
        {
            int code = (int)statusCode;
            return code == 408 || code == 425 || code == 429 || code >= 500;
        }

        private static string Truncate(string? value, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            string trimmed = value.Trim();
            return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
        }

        private string ResolveApiKey()
        {
            SecretValue? secret = _secretProvider.GetOptionalSecret("GIGACHAT_API_KEY", _options.ApiKey);
            if (secret is null || string.IsNullOrWhiteSpace(secret.Value))
            {
                throw new InvalidOperationException(
                    "AI service is not configured. Set GIGACHAT_API_KEY or GIGACHAT_API_KEY_FILE.");
            }

            string normalized = secret.Value.Trim();
            string fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized))).ToLowerInvariant();
            if (!string.Equals(_apiKeyFingerprint, fingerprint, StringComparison.Ordinal))
            {
                _apiKeyFingerprint = fingerprint;
                _accessToken = string.Empty;
                _accessTokenExpiresAt = DateTimeOffset.MinValue;
                _logger.LogInformation("SecurityEvent={Event} Source={Source}", "GigaChatApiKeyReloaded", secret.Source);
            }

            return normalized;
        }

        private sealed class OAuthTokenResponse
        {
            [JsonPropertyName("access_token")]
            public string AccessToken { get; set; } = string.Empty;

            [JsonPropertyName("expires_at")]
            public long ExpiresAt { get; set; }
        }

        private sealed class ChatCompletionsRequest
        {
            [JsonPropertyName("model")]
            public string Model { get; set; } = string.Empty;

            [JsonPropertyName("temperature")]
            public decimal Temperature { get; set; }

            [JsonPropertyName("max_tokens")]
            public int MaxTokens { get; set; }

            [JsonPropertyName("messages")]
            public List<ChatMessage> Messages { get; set; } = new();
        }

        private sealed class ChatMessage
        {
            [JsonPropertyName("role")]
            public string Role { get; set; } = string.Empty;

            [JsonPropertyName("content")]
            public string Content { get; set; } = string.Empty;
        }

        private sealed class ChatCompletionsResponse
        {
            [JsonPropertyName("choices")]
            public List<ChatChoice> Choices { get; set; } = new();
        }

        private sealed class ChatChoice
        {
            [JsonPropertyName("message")]
            public ChatMessage? Message { get; set; }
        }
    }
}

