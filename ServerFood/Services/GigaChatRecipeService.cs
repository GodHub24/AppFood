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
                throw new InvalidOperationException("Р”Р»СЏ РіРµРЅРµСЂР°С†РёРё РЅСѓР¶РЅРѕ СѓРєР°Р·Р°С‚СЊ РЅР°Р·РІР°РЅРёРµ Р±Р»СЋРґР°.");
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
                throw new InvalidOperationException("AI-СЃРµСЂРІРёСЃ РІСЂРµРјРµРЅРЅРѕ РЅРµРґРѕСЃС‚СѓРїРµРЅ.");
            }

            return new RecipeGenerationResponse
            {
                Message = "Р РµС†РµРїС‚ СЃРіРµРЅРµСЂРёСЂРѕРІР°РЅ AI-СЃРµСЂРІРёСЃРѕРј.",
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
                    ? "Р Р°СЃРїРѕР·РЅР°РЅРЅС‹Рµ РїСЂРѕРґСѓРєС‚С‹ РЅРµ РЅР°Р№РґРµРЅС‹. Р”РѕР±Р°РІСЊС‚Рµ РїСЂРѕРґСѓРєС‚С‹ РІСЂСѓС‡РЅСѓСЋ."
                    : "РЎРїРёСЃРѕРє РїСЂРѕРґСѓРєС‚РѕРІ РѕР±РЅРѕРІР»С‘РЅ. РџСЂРё РЅРµРѕР±С…РѕРґРёРјРѕСЃС‚Рё РѕС‚СЂРµРґР°РєС‚РёСЂСѓР№С‚Рµ РµРіРѕ РІСЂСѓС‡РЅСѓСЋ.",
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
                            throw new InvalidOperationException("AI OAuth РѕС‚РІРµС‚ РЅРµ СЃРѕРґРµСЂР¶РёС‚ access token.");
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
                        throw new InvalidOperationException("РќРµ СѓРґР°Р»РѕСЃСЊ РїРѕР»СѓС‡РёС‚СЊ С‚РѕРєРµРЅ AI-СЃРµСЂРІРёСЃР°.");
                    }

                    await Task.Delay(TimeSpan.FromMilliseconds(200 * attempt), cancellationToken);
                }
            }
            catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException("РџСЂРµРІС‹С€РµРЅРѕ РІСЂРµРјСЏ РѕР¶РёРґР°РЅРёСЏ AI OAuth.", ex);
            }
            finally
            {
                _tokenLock.Release();
            }

            throw new InvalidOperationException("РќРµ СѓРґР°Р»РѕСЃСЊ РїРѕР»СѓС‡РёС‚СЊ С‚РѕРєРµРЅ AI-СЃРµСЂРІРёСЃР°.");
        }

        private async Task<GeneratedRecipeDto> GenerateRecipeViaApiAsync(
            RecipeGenerationRequest request,
            string prompt,
            string accessToken,
            CancellationToken cancellationToken)
        {
            using HttpClient client = _httpClientFactory.CreateClient("GigaChat");

            string formatInstructions =
                "Р’РµСЂРЅРё С‚РѕР»СЊРєРѕ JSON Р±РµР· markdown Рё РєРѕРјРјРµРЅС‚Р°СЂРёРµРІ. " +
                "РћР±СЏР·Р°С‚РµР»СЊРЅС‹Рµ РїРѕР»СЏ: title, imageUrl, ingredients, steps. " +
                "imageUrl РґРѕР»Р¶РµРЅ Р±С‹С‚СЊ HTTPS-СЃСЃС‹Р»РєРѕР№ РЅР° РёР·РѕР±СЂР°Р¶РµРЅРёРµ РіРѕС‚РѕРІРѕРіРѕ Р±Р»СЋРґР°. " +
                "РџРѕР»СЏ vitamins, macroElements Рё microElements Р·Р°РїРѕР»РЅСЏР№ РєРѕРЅРєСЂРµС‚РЅС‹РјРё Р·РЅР°С‡РµРЅРёСЏРјРё.";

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
                        Content = "РўС‹ С€РµС„-РїРѕРІР°СЂ Рё РЅСѓС‚СЂРёС†РёРѕР»РѕРі. Р’РѕР·РІСЂР°С‰Р°Р№ С‚РѕР»СЊРєРѕ РІР°Р»РёРґРЅС‹Р№ JSON."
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
                        throw new InvalidOperationException("AI-СЃРµСЂРІРёСЃ РІРµСЂРЅСѓР» РїСѓСЃС‚РѕР№ РѕС‚РІРµС‚.");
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
                    throw new InvalidOperationException("AI-СЃРµСЂРІРёСЃ РІРµСЂРЅСѓР» РѕС€РёР±РєСѓ РїСЂРё РіРµРЅРµСЂР°С†РёРё СЂРµС†РµРїС‚Р°.");
                }

                await Task.Delay(TimeSpan.FromMilliseconds(250 * attempt), cancellationToken);
            }

            throw new InvalidOperationException("AI-СЃРµСЂРІРёСЃ РІСЂРµРјРµРЅРЅРѕ РЅРµРґРѕСЃС‚СѓРїРµРЅ.");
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
            JsonElement root;
            try
            {
                string json = ExtractJson(modelContent);
                using JsonDocument document = JsonDocument.Parse(json);
                root = SelectPayloadRoot(document.RootElement).Clone();
            }
            catch (JsonException)
            {
                return BuildFallbackGeneratedRecipeFromText(modelContent, request);
            }

            string title = InputSanitizer.Clean(
                GetString(root, ResolveFallbackValue(request.DishName), "title", "name", "dishName", "dish"),
                200);
            if (string.IsNullOrWhiteSpace(title))
            {
                title = "Новый рецепт";
            }

            string imageUrlRaw = GetString(root, string.Empty, "imageUrl", "image_url", "image", "photoUrl", "pictureUrl");
            string imageUrl = InputSanitizer.TryGetSafeHttpUri(imageUrlRaw, out Uri? imageUri) &&
                              imageUri is not null &&
                              imageUri.Scheme == Uri.UriSchemeHttps
                ? imageUri.ToString()
                : BuildFallbackImageUrl(title);

            string description = InputSanitizer.Clean(
                GetString(root, "Рецепт сгенерирован AI-сервисом.", "description", "summary"),
                2000);

            List<string> ingredientsRaw = GetStringList(
                root,
                "ingredients", "ingredientList", "products", "items",
                "ingredientsText", "ingredient_text", "ingredients_list",
                "ингредиенты", "продукты");

            if (ingredientsRaw.Count == 0)
            {
                ingredientsRaw.AddRange(SplitNaturalList(request.IncludeProducts));
            }

            if (ingredientsRaw.Count == 0)
            {
                ingredientsRaw.AddRange(request.FridgeProducts);
            }

            if (ingredientsRaw.Count == 0)
            {
                ingredientsRaw.Add("Ингредиенты уточняются по описанию блюда.");
            }

            List<string> ingredients = InputSanitizer.CleanList(
                ingredientsRaw,
                maxItems: 100,
                maxItemLength: 160);

            List<string> stepsRaw = GetStringList(
                root,
                "steps", "instructions", "method", "recipeSteps",
                "stepsText", "instructionsText", "recipeText",
                "шаги", "приготовление");

            if (stepsRaw.Count == 0 && !string.IsNullOrWhiteSpace(description))
            {
                stepsRaw.AddRange(SplitNaturalList(description));
            }

            if (stepsRaw.Count == 0)
            {
                stepsRaw.AddRange(SplitNaturalList(modelContent));
            }

            if (stepsRaw.Count == 0)
            {
                stepsRaw.Add("Подготовьте ингредиенты.");
                stepsRaw.Add("Смешайте ингредиенты и приготовьте блюдо до готовности.");
                stepsRaw.Add("Подавайте блюдо и при необходимости скорректируйте вкус.");
            }

            List<string> steps = InputSanitizer.CleanList(
                stepsRaw,
                maxItems: 100,
                maxItemLength: 300);

            return new GeneratedRecipeDto
            {
                Title = title,
                AuthorName = "AI Chef",
                Description = description,
                ImageUrl = imageUrl,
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

        private static GeneratedRecipeDto BuildFallbackGeneratedRecipeFromText(string modelContent, RecipeGenerationRequest request)
        {
            string title = InputSanitizer.Clean(ResolveFallbackValue(request.DishName), 200);
            if (string.IsNullOrWhiteSpace(title))
            {
                title = "Новый рецепт";
            }

            List<string> ingredients = InputSanitizer.CleanList(
                SplitNaturalList(request.IncludeProducts).Concat(request.FridgeProducts).ToList(),
                maxItems: 100,
                maxItemLength: 160);
            if (ingredients.Count == 0)
            {
                ingredients.Add("Ингредиенты уточняются по описанию блюда.");
            }

            List<string> steps = InputSanitizer.CleanList(
                SplitNaturalList(modelContent),
                maxItems: 100,
                maxItemLength: 300);
            if (steps.Count == 0)
            {
                steps.Add("Подготовьте ингредиенты.");
                steps.Add("Смешайте ингредиенты и приготовьте блюдо до готовности.");
                steps.Add("Подавайте блюдо и при необходимости скорректируйте вкус.");
            }

            string description = InputSanitizer.Clean(modelContent, 2000);
            if (string.IsNullOrWhiteSpace(description))
            {
                description = "Рецепт сгенерирован AI-сервисом.";
            }

            return new GeneratedRecipeDto
            {
                Title = title,
                AuthorName = "AI Chef",
                Description = description,
                ImageUrl = BuildFallbackImageUrl(title),
                Price = 0,
                Proteins = request.Proteins,
                Fats = request.Fats,
                Carbs = request.Carbs,
                Fiber = request.Fiber,
                Calories = request.Calories,
                MealType = request.MealType,
                Portions = Math.Clamp(request.Portions, 1, 20),
                Vitamins = ResolveFallbackValue(string.Join(", ", request.Vitamins)),
                MacroElements = ResolveFallbackValue(request.MacroMarker),
                MicroElements = ResolveFallbackValue(request.MicroMarker),
                CookingTimeMinutes = Math.Clamp(request.CookingTimeMinutes, 1, 720),
                SatietyIndex = Math.Clamp(request.SatietyIndex, 1, 100),
                Workout = request.WorkoutStage,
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
            sb.AppendLine("РЎРіРµРЅРµСЂРёСЂСѓР№ СЂРµС†РµРїС‚ СЃС‚СЂРѕРіРѕ РїРѕРґ РїР°СЂР°РјРµС‚СЂС‹ РїРѕР»СЊР·РѕРІР°С‚РµР»СЏ.");
            sb.AppendLine($"РќР°Р·РІР°РЅРёРµ Р±Р»СЋРґР°: {request.DishName}");
            sb.AppendLine($"РўРёРї РїСЂРёС‘РјР° РїРёС‰Рё: {request.MealType}");
            sb.AppendLine($"Р”РѕР±Р°РІРёС‚СЊ РїСЂРѕРґСѓРєС‚С‹: {request.IncludeProducts}");
            sb.AppendLine($"РСЃРєР»СЋС‡РёС‚СЊ РїСЂРѕРґСѓРєС‚С‹: {request.ExcludeProducts}");
            sb.AppendLine($"Р РµР¶РёРј С…РѕР»РѕРґРёР»СЊРЅРёРєР°: {request.FridgeMode}");
            sb.AppendLine($"РџСЂРѕРґСѓРєС‚С‹ РёР· С…РѕР»РѕРґРёР»СЊРЅРёРєР°: {string.Join(", ", request.FridgeProducts)}");
            sb.AppendLine($"РљР°Р»РѕСЂРёРё: {request.Calories}");
            sb.AppendLine($"РџРѕСЂС†РёРё: {request.Portions}");
            sb.AppendLine($"Р‘РµР»РєРё/Р–РёСЂС‹/РЈРіР»РµРІРѕРґС‹/РљР»РµС‚С‡Р°С‚РєР°: {request.Proteins}/{request.Fats}/{request.Carbs}/{request.Fiber}");
            sb.AppendLine($"Р’СЂРµРјСЏ РїСЂРёРіРѕС‚РѕРІР»РµРЅРёСЏ (РјРёРЅ): {request.CookingTimeMinutes}");
            sb.AppendLine($"Р­С‚Р°Рї С‚СЂРµРЅРёСЂРѕРІРєРё: {request.WorkoutStage}");
            sb.AppendLine($"Р’РёС‚Р°РјРёРЅС‹: {string.Join(", ", request.Vitamins)}");
            sb.AppendLine($"РњР°РєСЂРѕСЌР»РµРјРµРЅС‚С‹: {request.MacroMarker}");
            sb.AppendLine($"РњРёРєСЂРѕСЌР»РµРјРµРЅС‚С‹: {request.MicroMarker}");
            if (!string.IsNullOrWhiteSpace(request.PromptInstruction))
            {
                sb.AppendLine($"Р”РѕРїРѕР»РЅРёС‚РµР»СЊРЅС‹Рµ РёРЅСЃС‚СЂСѓРєС†РёРё: {request.PromptInstruction}");
            }

            sb.AppendLine($"РРЅРґРµРєСЃ РЅР°СЃС‹С‰РµРЅРёСЏ: {request.SatietyIndex}");
            sb.AppendLine("Р’РµСЂРЅРё JSON СЃ РїРѕР»СЏРјРё title, imageUrl, ingredients, steps Рё РґРѕРїРѕР»РЅРёС‚РµР»СЊРЅС‹РјРё РїР°СЂР°РјРµС‚СЂР°РјРё.");
            return sb.ToString();
        }

        private static string ResolveFallbackValue(string? raw)
        {
            return string.IsNullOrWhiteSpace(raw) ? "РќРµ СѓРєР°Р·Р°РЅРѕ" : raw.Trim();
        }

        private static string BuildFallbackImageUrl(string seedSource)
        {
            string safeSeed = string.IsNullOrWhiteSpace(seedSource)
                ? "delvian-recipe"
                : seedSource.Trim().ToLowerInvariant();

            return $"https://picsum.photos/seed/{Uri.EscapeDataString(safeSeed.Replace(' ', '-'))}/1024/768";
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

            return ParseStringListFromJsonValue(property);
        }

        private static List<string> ParseStringListFromJsonValue(JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Array)
            {
                return value
                    .EnumerateArray()
                    .SelectMany(item =>
                    {
                        if (item.ValueKind == JsonValueKind.String)
                        {
                            return new[] { item.GetString()?.Trim() ?? string.Empty };
                        }

                        if (item.ValueKind == JsonValueKind.Object &&
                            TryGetProperty(item, out JsonElement textValue, "text", "value", "name", "ingredient", "product", "item", "step") &&
                            textValue.ValueKind == JsonValueKind.String)
                        {
                            return new[] { textValue.GetString()?.Trim() ?? string.Empty };
                        }

                        return Array.Empty<string>();
                    })
                    .Where(item => !string.IsNullOrWhiteSpace(item))
                    .ToList();
            }

            if (value.ValueKind == JsonValueKind.String)
            {
                return SplitNaturalList(value.GetString());
            }

            if (value.ValueKind == JsonValueKind.Object &&
                TryGetProperty(value, out JsonElement nested, "items", "list", "values", "ingredients", "steps", "instructions", "products"))
            {
                return ParseStringListFromJsonValue(nested);
            }

            return new List<string>();
        }

        private static List<string> SplitNaturalList(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return new List<string>();
            }

            string normalized = raw.Replace("\r", "\n");
            string[] baseSplit = normalized
                .Split(new[] { '\n', ';', '|' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            List<string> chunks = baseSplit
                .Select(chunk => Regex.Replace(chunk, @"^(\d+[\).\s-]+|[-•*]+\s*)", string.Empty).Trim())
                .Where(chunk => !string.IsNullOrWhiteSpace(chunk))
                .ToList();

            if (chunks.Count <= 1 && normalized.Contains(',', StringComparison.Ordinal))
            {
                chunks = normalized
                    .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(chunk => Regex.Replace(chunk, @"^(\d+[\).\s-]+|[-•*]+\s*)", string.Empty).Trim())
                    .Where(chunk => !string.IsNullOrWhiteSpace(chunk))
                    .ToList();
            }

            return chunks;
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


