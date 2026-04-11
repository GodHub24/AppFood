using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using ServerFood.DTOs;
using ServerFood.Helpers;
using ServerFood.Options;

namespace ServerFood.Services
{
    public interface IGigaChatRecipeService
    {
        Task<RecipeGenerationResponse> GenerateRecipeAsync(RecipeGenerationRequest request, CancellationToken cancellationToken);
        Task<FridgeAnalyzeResponse> AnalyzeFridgeAsync(IFormFile? photo, string? manualProducts, CancellationToken cancellationToken);
    }

    public sealed class GigaChatRecipeService : IGigaChatRecipeService
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly AiProvidersOptions _options;
        private readonly ILogger<GigaChatRecipeService> _logger;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ISecretProvider _secretProvider;

        public GigaChatRecipeService(
            IOptions<AiProvidersOptions> options,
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

            string prompt = BuildPrompt(normalized);

            GeneratedRecipeDto recipe;
            try
            {
                recipe = await GenerateRecipeViaApiAsync(normalized, prompt, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "AI generation failed; returning fallback recipe.");
                recipe = BuildFallbackGeneratedRecipeFromText(string.Empty, normalized);
            }

            return new RecipeGenerationResponse
            {
                Message = "Рецепт успешно сгенерирован.",
                Prompt = prompt,
                Recipe = recipe
            };
        }

        public async Task<FridgeAnalyzeResponse> AnalyzeFridgeAsync(
            IFormFile? photo,
            string? manualProducts,
            CancellationToken cancellationToken)
        {
            HashSet<string> products = new(StringComparer.OrdinalIgnoreCase);

            foreach (string item in SplitNaturalList(manualProducts))
            {
                string value = InputSanitizer.Clean(item, 40);
                if (!string.IsNullOrWhiteSpace(value))
                {
                    products.Add(value);
                }
            }

            if (photo is not null)
            {
                try
                {
                    using MemoryStream buffer = new();
                    await photo.CopyToAsync(buffer, cancellationToken);
                    IReadOnlyCollection<string> detected = await AnalyzeFridgePhotoViaApiAsync(
                        buffer.ToArray(),
                        photo.ContentType,
                        cancellationToken);

                    foreach (string product in detected)
                    {
                        products.Add(product);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to analyze fridge photo via vision model.");
                }

                if (products.Count == 0)
                {
                    string sanitized = Path.GetFileNameWithoutExtension(photo.FileName);
                    foreach (string token in Regex.Split(sanitized, @"[\s_\-\.,;]+", RegexOptions.Compiled))
                    {
                        string value = InputSanitizer.Clean(token, 40);
                        if (value.Length >= 2)
                        {
                            products.Add(value);
                        }
                    }
                }
            }

            List<string> result = products.Take(60).ToList();
            return new FridgeAnalyzeResponse
            {
                Message = result.Count == 0
                    ? "Не удалось определить продукты. Добавьте их вручную."
                    : "Список продуктов обновлён.",
                Products = result
            };
        }

        private string ResolveFalApiKey()
        {
            SecretValue? secret = _secretProvider.GetOptionalSecret("FAL_API_KEY", _options.Fal.ApiKey);
            if (secret is null || string.IsNullOrWhiteSpace(secret.Value))
            {
                throw new InvalidOperationException(
                    "AI-сервис не настроен. Укажите FAL_API_KEY или FAL_API_KEY_FILE.");
            }

            return secret.Value.Trim();
        }

        private async Task<GeneratedRecipeDto> GenerateRecipeViaApiAsync(
            RecipeGenerationRequest request,
            string prompt,
            CancellationToken cancellationToken)
        {
            string formatInstructions =
                "Верни строго JSON без markdown и комментариев. " +
                "Обязательные поля: title, description, imageUrl, ingredients, steps. " +
                "imageUrl должен быть HTTPS-ссылкой на готовое блюдо. " +
                "Также добавь vitamins, macroElements и microElements. " +
                "Все поля, включая название блюда, ингредиенты и шаги, только на русском языке. " +
                "Пиши ярко, но кратко. " +
                "Название блюда делай в ресторанном, но понятном стиле. " +
                "Шаги только на русском, без шаблонов и без английских слов. " +
                "Сформируй подробный пошаговый рецепт минимум из 8 шагов. " +
                "Каждый шаг должен содержать: конкретное действие, время (минуты), режим нагрева/температуру при необходимости и признак готовности. " +
                "Если входных ингредиентов мало (даже один), всё равно придумай полноценное блюдо по фильтрам пользователя. " +
                "Разрешено добавлять уместные базовые ингредиенты (масло, специи, соусы, зелень и т.п.), если они не исключены пользователем. " +
                "title обязан быть конкретным, коротким и аппетитным, без шаблонных слов вроде 'рецепт', 'блюдо', 'сбалансированный'. " +
                "description сделай одной короткой живой фразой на русском, без шаблонов и без повторения входного промпта. " +
                "КБЖУ и калории должны быть правдоподобны и согласованы с ингредиентами, порциями и способом приготовления.";

            const int maxAttempts = 3;
            Exception? lastError = null;
            GeneratedRecipeDto? bestRecipe = null;
            int bestRecipeScore = int.MinValue;

            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                try
                {
                    string attemptPrompt = BuildAttemptPrompt(prompt, attempt);
                    using CancellationTokenSource attemptTimeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    attemptTimeoutCts.CancelAfter(TimeSpan.FromSeconds(30));

                    string raw = await InvokeFalModelAsync(
                        _options.Fal.RecipeModel,
                        new
                        {
                            model = _options.Fal.RecipeLlmModelName,
                            prompt = $"{attemptPrompt}\n\n{formatInstructions}",
                            max_tokens = Math.Clamp(_options.Fal.RecipeMaxTokens, 256, 8192),
                            temperature = 0.3m
                        },
                        attemptTimeoutCts.Token);

                    string content = ParseCompletionContent(raw);
                    if (string.IsNullOrWhiteSpace(content))
                    {
                        content = raw;
                    }

                    GeneratedRecipeDto parsed = ParseGeneratedRecipe(content, request);
                    int score = (parsed.Steps?.Count ?? 0) * 100 + (parsed.Ingredients?.Count ?? 0);
                    if (score > bestRecipeScore)
                    {
                        bestRecipe = parsed;
                        bestRecipeScore = score;
                    }

                    if (IsRecipeDetailedEnough(parsed, out string reason))
                    {
                        string generatedImageUrl = await TryGenerateImageUrlAsync(
                            parsed.Title,
                            parsed.Ingredients,
                            cancellationToken);
                        if (!string.IsNullOrWhiteSpace(generatedImageUrl))
                        {
                            parsed.ImageUrl = generatedImageUrl;
                        }

                        return parsed;
                    }

                    _logger.LogWarning(
                        "AI recipe content insufficient. Attempt={Attempt}; Reason={Reason}; Steps={Steps}; Ingredients={Ingredients}; Title={Title}",
                        attempt,
                        reason,
                        parsed.Steps.Count,
                        parsed.Ingredients.Count,
                        Truncate(parsed.Title, 120));
                }
                catch (Exception ex)
                {
                    lastError = ex;
                    _logger.LogWarning(ex, "fal recipe generation attempt failed. Attempt={Attempt}", attempt);
                }

                if (attempt < maxAttempts)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(350 * attempt), cancellationToken);
                }
            }

            if (bestRecipe is not null)
            {
                _logger.LogWarning("Using best-effort recipe fallback after AI retries were exhausted.");
                bestRecipe.Steps = NormalizeSteps(bestRecipe.Steps);
                if (bestRecipe.Steps.Count < 8)
                {
                    bestRecipe.Steps = BuildStructuredFallbackSteps(
                        request,
                        bestRecipe.Ingredients,
                        bestRecipe.Title,
                        string.Join(". ", bestRecipe.Steps));
                }

                if (string.IsNullOrWhiteSpace(bestRecipe.ImageUrl))
                {
                    bestRecipe.ImageUrl = RecipeImageUrlBuilder.BuildUrl(bestRecipe.Title, string.Empty, null);
                }

                return bestRecipe;
            }

            _logger.LogWarning(lastError, "AI recipe generation failed after all attempts. Returning resilient fallback recipe.");
            return BuildFallbackGeneratedRecipeFromText(string.Empty, request);
        }

        private async Task<string> TryGenerateImageUrlAsync(
            string recipeTitle,
            IReadOnlyList<string> recipeIngredients,
            CancellationToken cancellationToken)
        {
            try
            {
                string title = InputSanitizer.Clean(recipeTitle, 140);
                if (string.IsNullOrWhiteSpace(title))
                {
                    title = "аппетитное блюдо";
                }

                List<string> ingredientNames = recipeIngredients
                    .Select(ExtractIngredientName)
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Take(5)
                    .ToList();

                string ingredientHint = ingredientNames.Count > 0
                    ? $"Ключевые ингредиенты: {string.Join(", ", ingredientNames)}. "
                    : string.Empty;

                string prompt =
                    $"Фотореалистичное фото готового блюда «{title}». " +
                    ingredientHint +
                    "Изображение должно соответствовать рецепту и подаче именно этого блюда. " +
                    "Блюдо должно выглядеть красиво и аккуратно: чистая аккуратная тарелка, гармоничная сервировка, аккуратная порция и естественная фактура ингредиентов. " +
                    "Качественное мягкое освещение (как в фуд-съёмке), без пересветов и резких теней, аппетитная композиция крупным планом. " +
                    "Натуральный стиль, без текста, без водяных знаков, без коллажа, без людей.";
                using CancellationTokenSource imageTimeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                int imageTimeoutSeconds = Math.Clamp(_options.Fal.RequestTimeoutSeconds, 20, 180);
                imageTimeoutCts.CancelAfter(TimeSpan.FromSeconds(imageTimeoutSeconds));

                string raw = await InvokeFalModelAsync(
                    _options.Fal.ImageModel,
                    new
                    {
                        prompt,
                        num_images = 1,
                        image_size = "landscape_4_3"
                    },
                    imageTimeoutCts.Token);

                string imageUrl = TryExtractImageUrl(raw);
                if (InputSanitizer.TryGetSafeHttpUri(imageUrl, out Uri? uri) &&
                    uri is not null &&
                    uri.Scheme == Uri.UriSchemeHttps)
                {
                    return uri.ToString();
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning("fal.ai image generation timed out, fallback image URL will be used.");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "fal.ai image generation failed, fallback image URL will be used.");
            }

            return RecipeImageUrlBuilder.BuildUrl(recipeTitle, string.Empty, null);
        }

        private async Task<IReadOnlyCollection<string>> AnalyzeFridgePhotoViaApiAsync(
            byte[] photoBytes,
            string? contentType,
            CancellationToken cancellationToken)
        {
            if (photoBytes.Length == 0)
            {
                return Array.Empty<string>();
            }

            string mediaType = string.IsNullOrWhiteSpace(contentType) ? "image/jpeg" : contentType.Trim().ToLowerInvariant();
            if (mediaType == "image/jpg")
            {
                mediaType = "image/jpeg";
            }

            string dataUrl = $"data:{mediaType};base64,{Convert.ToBase64String(photoBytes)}";
            string raw = await InvokeFalModelAsync(
                _options.Fal.VisionModel,
                new
                {
                    prompt = "Определи продукты питания на фото холодильника. Верни строго JSON без текста: {\"products\":[\"продукт1\",\"продукт2\"]}.",
                    image_url = dataUrl,
                    image_urls = new[] { dataUrl },
                    images = new[] { dataUrl },
                    max_tokens = 400
                },
                cancellationToken);

            string completionText = ParseCompletionContent(raw);
            if (string.IsNullOrWhiteSpace(completionText))
            {
                completionText = raw;
            }

            List<string> products = ParseProductsFromText(completionText);
            return InputSanitizer.CleanList(products, maxItems: 60, maxItemLength: 40);
        }

        private async Task<string> InvokeFalModelAsync(string modelId, object payload, CancellationToken cancellationToken)
        {
            string apiKey = ResolveFalApiKey();
            using HttpClient client = _httpClientFactory.CreateClient("Fal");
            string baseUrl = (_options.Fal.QueueApiUrl ?? "https://queue.fal.run").TrimEnd('/');

            using HttpRequestMessage request = new(HttpMethod.Post, $"{baseUrl}/{modelId.TrimStart('/')}");
            request.Headers.TryAddWithoutValidation("Authorization", $"Key {apiKey}");
            request.Content = new StringContent(JsonSerializer.Serialize(payload, JsonOptions), Encoding.UTF8, "application/json");

            using CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(_options.Fal.RequestTimeoutSeconds, 5, 180)));

            using HttpResponseMessage response = await client.SendAsync(request, timeoutCts.Token);
            string createRaw = await response.Content.ReadAsStringAsync(timeoutCts.Token);
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"fal.ai request failed: {response.StatusCode} {Truncate(createRaw, 300)}");
            }

            int delayMs = Math.Clamp(_options.Fal.PollDelayMs, 200, 5000);
            string resultUrl;
            if (TryExtractPollUrl(createRaw, out string pollUrl))
            {
                resultUrl = pollUrl;
            }
            else if (TryExtractRequestId(createRaw, out string requestId))
            {
                resultUrl = $"{baseUrl}/{modelId.TrimStart('/')}/requests/{requestId}";
            }
            else
            {
                return createRaw;
            }

            while (!timeoutCts.IsCancellationRequested)
            {
                string statusRaw = await SendFalGetAsync(client, resultUrl, apiKey, timeoutCts.Token);
                string status = ParseFalStatus(statusRaw);

                if (HasOutputPayload(statusRaw))
                {
                    return statusRaw;
                }

                if (string.Equals(status, "completed", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(status, "succeeded", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(status, "done", StringComparison.OrdinalIgnoreCase))
                {
                    return statusRaw;
                }

                if (string.Equals(status, "failed", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(status, "error", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(status, "canceled", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException($"fal.ai request failed with status '{status}'.");
                }

                await Task.Delay(delayMs, timeoutCts.Token);
            }

            throw new TimeoutException("fal.ai request timed out.");
        }

        private static async Task<string> SendFalGetAsync(
            HttpClient client,
            string url,
            string apiKey,
            CancellationToken cancellationToken)
        {
            using HttpRequestMessage request = new(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("Authorization", $"Key {apiKey}");
            using HttpResponseMessage response = await client.SendAsync(request, cancellationToken);
            string raw = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(
                    $"fal.ai poll failed: {(int)response.StatusCode} {response.StatusCode}; body={Truncate(raw, 300)}");
            }

            return raw;
        }

        private static string ParseCompletionContent(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            try
            {
                using JsonDocument doc = JsonDocument.Parse(raw);
                JsonElement root = doc.RootElement;

                if (TryGetProperty(root, out JsonElement choices, "choices") && choices.ValueKind == JsonValueKind.Array)
                {
                    JsonElement firstChoice = choices.EnumerateArray().FirstOrDefault();
                    if (TryGetProperty(firstChoice, out JsonElement message, "message") &&
                        TryGetProperty(message, out JsonElement content, "content"))
                    {
                        return ParseContentElement(content);
                    }
                }

                if (TryGetProperty(root, out JsonElement output, "output", "result", "data"))
                {
                    return ParseContentElement(output);
                }

                return string.Empty;
            }
            catch
            {
                return raw;
            }
        }

        private static string ParseContentElement(JsonElement content)
        {
            if (content.ValueKind == JsonValueKind.String)
            {
                return content.GetString() ?? string.Empty;
            }

            if (content.ValueKind == JsonValueKind.Array)
            {
                StringBuilder sb = new();
                foreach (JsonElement item in content.EnumerateArray())
                {
                    string text = ParseContentElement(item);
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        sb.Append(text);
                    }
                }

                return sb.ToString();
            }

            if (content.ValueKind == JsonValueKind.Object &&
                TryGetProperty(content, out JsonElement textNode, "text", "content", "answer"))
            {
                return ParseContentElement(textNode);
            }

            return string.Empty;
        }

        private static List<string> ParseProductsFromText(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return new List<string>();
            }

            try
            {
                string json = ExtractJson(raw);
                using JsonDocument doc = JsonDocument.Parse(json);
                List<string> list = GetStringList(doc.RootElement, "products", "ingredients", "items", "list");
                if (list.Count > 0)
                {
                    return list;
                }
            }
            catch
            {
            }

            return SplitNaturalList(raw);
        }

        private static bool TryExtractRequestId(string raw, out string requestId)
        {
            requestId = string.Empty;
            try
            {
                using JsonDocument doc = JsonDocument.Parse(raw);
                string candidate = GetString(doc.RootElement, string.Empty, "request_id", "requestId", "id");
                if (string.IsNullOrWhiteSpace(candidate))
                {
                    candidate = GetString(doc.RootElement, string.Empty, "response_url", "responseUrl", "status_url", "statusUrl");
                }

                requestId = NormalizeFalRequestId(candidate);
                return !string.IsNullOrWhiteSpace(requestId);
            }
            catch
            {
                return false;
            }
        }

        private static bool TryExtractPollUrl(string raw, out string pollUrl)
        {
            pollUrl = string.Empty;
            try
            {
                using JsonDocument doc = JsonDocument.Parse(raw);
                string candidate = GetString(doc.RootElement, string.Empty, "response_url", "responseUrl", "status_url", "statusUrl");
                if (string.IsNullOrWhiteSpace(candidate) ||
                    !Uri.TryCreate(candidate.Trim(), UriKind.Absolute, out Uri? uri) ||
                    uri is null)
                {
                    return false;
                }

                string path = uri.AbsolutePath;
                if (path.EndsWith("/status", StringComparison.OrdinalIgnoreCase))
                {
                    path = path[..^"/status".Length];
                }

                UriBuilder builder = new(uri)
                {
                    Path = path,
                    Query = string.Empty,
                    Fragment = string.Empty
                };

                pollUrl = builder.Uri.ToString().TrimEnd('/');
                return !string.IsNullOrWhiteSpace(pollUrl);
            }
            catch
            {
                return false;
            }
        }

        private static string NormalizeFalRequestId(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            string requestId = value.Trim().Trim('"');
            int requestsIndex = requestId.IndexOf("/requests/", StringComparison.OrdinalIgnoreCase);
            if (requestsIndex >= 0)
            {
                requestId = requestId[(requestsIndex + "/requests/".Length)..];
            }

            requestId = requestId.Trim('/');
            if (requestId.EndsWith("/status", StringComparison.OrdinalIgnoreCase))
            {
                requestId = requestId[..^"/status".Length];
            }

            int slashIndex = requestId.IndexOf('/');
            if (slashIndex >= 0)
            {
                requestId = requestId[..slashIndex];
            }

            int queryIndex = requestId.IndexOfAny(new[] { '?', '#' });
            if (queryIndex >= 0)
            {
                requestId = requestId[..queryIndex];
            }

            return requestId.Trim();
        }

        private static string ParseFalStatus(string raw)
        {
            try
            {
                using JsonDocument doc = JsonDocument.Parse(raw);
                return GetString(doc.RootElement, string.Empty, "status", "state");
            }
            catch
            {
                return string.Empty;
            }
        }

        private static bool HasOutputPayload(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }

            return raw.Contains("\"output\"", StringComparison.OrdinalIgnoreCase) ||
                   raw.Contains("\"images\"", StringComparison.OrdinalIgnoreCase) ||
                   raw.Contains("\"choices\"", StringComparison.OrdinalIgnoreCase);
        }

        private static string TryExtractImageUrl(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            try
            {
                using JsonDocument doc = JsonDocument.Parse(raw);
                return FindImageUrl(doc.RootElement);
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string FindImageUrl(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.String)
            {
                return element.GetString() ?? string.Empty;
            }

            if (element.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in element.EnumerateArray())
                {
                    string found = FindImageUrl(item);
                    if (!string.IsNullOrWhiteSpace(found))
                    {
                        return found;
                    }
                }

                return string.Empty;
            }

            if (element.ValueKind != JsonValueKind.Object)
            {
                return string.Empty;
            }

            foreach (string key in new[] { "image_url", "imageUrl", "url", "src", "href", "image" })
            {
                if (TryGetProperty(element, out JsonElement direct, key))
                {
                    string value = FindImageUrl(direct);
                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        return value;
                    }
                }
            }

            foreach (string key in new[] { "images", "output", "result", "data", "response" })
            {
                if (TryGetProperty(element, out JsonElement nested, key))
                {
                    string value = FindImageUrl(nested);
                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        return value;
                    }
                }
            }

            return string.Empty;
        }

        private static RecipeGenerationRequest NormalizeRequest(RecipeGenerationRequest request)
        {
            return new RecipeGenerationRequest
            {
                UserId = Math.Max(0, request.UserId),
                DishName = InputSanitizer.Clean(request.DishName, 120),
                MealType = InputSanitizer.Clean(request.MealType, 50),
                DishTypes = request.DishTypes
                    .Select(value => InputSanitizer.Clean(value, 50))
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Take(1)
                    .ToList(),
                IncludeProducts = InputSanitizer.Clean(request.IncludeProducts, 1000),
                ExcludeProducts = InputSanitizer.Clean(request.ExcludeProducts, 1000),
                CostBudget = Math.Clamp(request.CostBudget, 0, 100000),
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

                if (TryExtractRecipePayloadFromCompletionEnvelope(root, out JsonElement payloadRoot))
                {
                    root = payloadRoot;
                }
            }
            catch (JsonException)
            {
                return BuildFallbackGeneratedRecipeFromText(modelContent, request);
            }

            string title = InputSanitizer.Clean(
                GetString(root, string.Empty, "title", "name", "dishName", "dish"),
                200);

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
            ingredients = NormalizeIngredientsWithAmounts(ingredients);
            ingredients = EnsureDishHasEnoughIngredients(request, ingredients);
            if (CountCyrillicEntries(ingredients) < Math.Max(1, ingredients.Count / 2))
            {
                ingredients = BuildRussianIngredientFallback(request);
            }
            if (string.IsNullOrWhiteSpace(title) || IsGenericTitle(title))
            {
                title = BuildFallbackTitle(request, ingredients);
            }
            else if (!HasCyrillic(title))
            {
                title = BuildFallbackTitle(request, ingredients);
            }

            if (IsPromptArtifactText(description) || !HasCyrillic(description))
            {
                description = BuildFallbackDescription(title, ingredients);
            }

            string imageUrlRaw = GetString(root, string.Empty, "imageUrl", "image_url", "image", "photoUrl", "pictureUrl");
            string imageUrl = InputSanitizer.TryGetSafeHttpUri(imageUrlRaw, out Uri? imageUri) &&
                              imageUri is not null &&
                              imageUri.Scheme == Uri.UriSchemeHttps
                ? imageUri.ToString()
                : BuildFallbackImageUrl(title, ingredients, request.IncludeProducts);

            List<string> stepsRaw = GetStringList(
                root,
                false,
                "steps", "instructions", "method", "recipeSteps",
                "stepsText", "instructionsText", "recipeText",
                "recipe", "instruction", "preparation",
                "шаги", "приготовление");

            if (stepsRaw.Count == 0 && !string.IsNullOrWhiteSpace(description))
            {
                stepsRaw.AddRange(SplitNaturalList(description, allowCommaSplit: false));
            }

            if (stepsRaw.Count == 0)
            {
                stepsRaw.AddRange(SplitNaturalList(modelContent, allowCommaSplit: false));
            }

            List<string> steps = NormalizeSteps(InputSanitizer.CleanList(
                stepsRaw,
                maxItems: 100,
                maxItemLength: 300));
            if (steps.Count < 8 || CountCyrillicEntries(steps) < Math.Max(2, steps.Count / 2))
            {
                steps = BuildStructuredFallbackSteps(request, ingredients, title, modelContent);
            }

            return new GeneratedRecipeDto
            {
                Title = title,
                AuthorName = "ИИ Шеф",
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
            string safeModelContent = IsPromptArtifactText(modelContent)
                ? string.Empty
                : modelContent;

            List<string> ingredients = InputSanitizer.CleanList(
                SplitNaturalList(request.IncludeProducts).Concat(request.FridgeProducts).ToList(),
                maxItems: 100,
                maxItemLength: 160);
            ingredients = NormalizeIngredientsWithAmounts(ingredients);
            ingredients = EnsureDishHasEnoughIngredients(request, ingredients);
            if (ingredients.Count == 0)
            {
                ingredients.Add("Ингредиенты уточняются по описанию блюда.");
            }

            string title = BuildFallbackTitle(request, ingredients);

            List<string> steps = NormalizeSteps(InputSanitizer.CleanList(
                SplitNaturalList(safeModelContent, allowCommaSplit: false),
                maxItems: 100,
                maxItemLength: 300));
            if (steps.Count < 8)
            {
                steps = BuildStructuredFallbackSteps(request, ingredients, title, safeModelContent);
            }

            string description = InputSanitizer.Clean(safeModelContent, 2000);
            if (string.IsNullOrWhiteSpace(description) || IsPromptArtifactText(description) || !HasCyrillic(description))
            {
                description = BuildFallbackDescription(title, ingredients);
            }

            return new GeneratedRecipeDto
            {
                Title = title,
                AuthorName = "ИИ Шеф",
                Description = description,
                ImageUrl = BuildFallbackImageUrl(title, ingredients, request.IncludeProducts),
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

        private static bool TryExtractRecipePayloadFromCompletionEnvelope(JsonElement root, out JsonElement payload)
        {
            payload = default;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            if (!TryGetProperty(root, out JsonElement choices, "choices") || choices.ValueKind != JsonValueKind.Array)
            {
                return false;
            }

            JsonElement firstChoice = choices.EnumerateArray().FirstOrDefault();
            if (firstChoice.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            if (!TryGetProperty(firstChoice, out JsonElement message, "message") || message.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            if (!TryGetProperty(message, out JsonElement contentElement, "content") ||
                contentElement.ValueKind != JsonValueKind.String)
            {
                return false;
            }

            string? content = contentElement.GetString();
            if (string.IsNullOrWhiteSpace(content))
            {
                return false;
            }

            try
            {
                string contentJson = ExtractJson(content);
                using JsonDocument nested = JsonDocument.Parse(contentJson);
                payload = SelectPayloadRoot(nested.RootElement).Clone();
                return true;
            }
            catch (JsonException)
            {
                return false;
            }
        }

        private static string BuildPrompt(RecipeGenerationRequest request)
        {
            StringBuilder sb = new();
            sb.AppendLine("Роль: ты креативный шеф-повар высокого уровня и эксперт по домашней кухне.");
            sb.AppendLine("Цель: придумать вкусный, реалистичный и практически выполнимый рецепт для обычной кухни.");
            sb.AppendLine("Сгенерируй рецепт строго по параметрам пользователя.");
            sb.AppendLine(string.IsNullOrWhiteSpace(request.DishName)
                ? "Название блюда: придумай понятное и естественное русское название."
                : $"Название блюда: {request.DishName}");
            sb.AppendLine($"Тип приёма пищи: {request.MealType}");
            sb.AppendLine($"Тип блюда: {(request.DishTypes.Count == 0 ? "Не указан" : request.DishTypes[0])}");
            sb.AppendLine($"Добавить ингредиенты: {request.IncludeProducts}");
            sb.AppendLine($"Исключить ингредиенты: {request.ExcludeProducts}");
            sb.AppendLine($"Бюджет (руб): {request.CostBudget}");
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
            sb.AppendLine("Пиши ярко, но кратко.");
            sb.AppendLine("Пиши title, description и steps только на русском языке.");
            sb.AppendLine("Каждый ингредиент указывай с количеством и единицей (г, мл, шт., ч.л., ст.л. или 'по вкусу').");
            sb.AppendLine("Шаги только на русском, без шаблонов.");
            sb.AppendLine("Сделай рецепт максимально подробным и именно пошаговым.");
            sb.AppendLine("Минимум 8 шагов приготовления.");
            sb.AppendLine("Для каждого шага укажи: действие, время, режим нагрева/температуру (если применимо) и понятный признак готовности.");
            sb.AppendLine("Название блюда должно быть коротким (2-5 слов), аппетитным, в ресторанном, но понятном стиле и без шаблонов вроде 'Домашний рецепт', 'Авторский рецепт', 'Delvian', 'AI', 'Сбалансированный рецепт'.");
            sb.AppendLine("Описание (description) сделай одной короткой живой фразой на русском, без шаблонов и без повторения пользовательского промпта.");
            sb.AppendLine("Если пользователь передал только продукты, сам придумай подходящее блюдо и дополни состав уместными ингредиентами.");
            sb.AppendLine("КБЖУ и калории указывай реалистично: значения должны соответствовать списку ингредиентов, числу порций и шагам приготовления.");
            sb.AppendLine("Верни только JSON с полями title, description, imageUrl, ingredients, steps и nutrition-полями.");
            return sb.ToString();
        }

        private static string ResolveFallbackValue(string? raw)
        {
            return string.IsNullOrWhiteSpace(raw) ? "Не указано" : raw.Trim();
        }

        private static string BuildFallbackTitle(RecipeGenerationRequest request, IReadOnlyList<string>? normalizedIngredients = null)
        {
            string requested = InputSanitizer.Clean(request.DishName, 120);
            if (!string.IsNullOrWhiteSpace(requested) && !IsGenericTitle(requested))
            {
                return requested;
            }

            string dishType = request.DishTypes.FirstOrDefault() ?? string.Empty;
            dishType = InputSanitizer.Clean(dishType, 60);

            string mealType = InputSanitizer.Clean(request.MealType, 60);
            if (string.Equals(mealType, "Любой", StringComparison.OrdinalIgnoreCase))
            {
                mealType = string.Empty;
            }

            List<string> ingredientNames = new();
            if (normalizedIngredients is not null)
            {
                ingredientNames.AddRange(normalizedIngredients
                    .Select(ExtractIngredientName)
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .Distinct(StringComparer.OrdinalIgnoreCase));
            }

            string classicTitle = TryBuildClassicTitle(dishType, ingredientNames);
            if (!string.IsNullOrWhiteSpace(classicTitle))
            {
                return classicTitle;
            }

            if (ingredientNames.Count >= 2)
            {
                return BuildDishTypeTitle(dishType, mealType, ingredientNames[0], ingredientNames[1]);
            }

            if (ingredientNames.Count == 1)
            {
                return BuildDishTypeTitle(dishType, mealType, ingredientNames[0], null);
            }

            if (!string.IsNullOrWhiteSpace(dishType) || !string.IsNullOrWhiteSpace(mealType))
            {
                return BuildDishTypeTitle(dishType, mealType, null, null);
            }

            return "Овощное рагу с травами";
        }

        private static string BuildDishTypeTitle(string? dishType, string? mealType, string? ingredient1, string? ingredient2)
        {
            string type = InputSanitizer.Clean(dishType, 80);
            string meal = InputSanitizer.Clean(mealType, 80);
            if (string.Equals(meal, "Любой", StringComparison.OrdinalIgnoreCase))
            {
                meal = string.Empty;
            }

            string pair = string.Empty;
            string single = string.Empty;
            if (!string.IsNullOrWhiteSpace(ingredient1) && !string.IsNullOrWhiteSpace(ingredient2))
            {
                pair = $"{ingredient1} и {ingredient2}";
            }
            else if (!string.IsNullOrWhiteSpace(ingredient1))
            {
                single = ingredient1;
            }

            if (type.Contains("Первые", StringComparison.OrdinalIgnoreCase))
            {
                return !string.IsNullOrWhiteSpace(pair)
                    ? $"Нежный суп с {pair}"
                    : !string.IsNullOrWhiteSpace(single)
                        ? $"Нежный суп с {single}"
                        : "Овощной крем-суп";
            }

            if (type.Contains("Вторые", StringComparison.OrdinalIgnoreCase))
            {
                return !string.IsNullOrWhiteSpace(pair)
                    ? $"Рагу из {pair}"
                    : !string.IsNullOrWhiteSpace(single)
                        ? $"Запечённое {single} с травами"
                        : "Сытное рагу с овощами";
            }

            if (type.Contains("Салат", StringComparison.OrdinalIgnoreCase))
            {
                return !string.IsNullOrWhiteSpace(pair)
                    ? $"Свежий салат с {pair}"
                    : !string.IsNullOrWhiteSpace(single)
                        ? $"Свежий салат с {single}"
                        : "Свежий сезонный салат";
            }

            if (type.Contains("Закуск", StringComparison.OrdinalIgnoreCase))
            {
                return !string.IsNullOrWhiteSpace(pair)
                    ? $"Тёплая закуска с {pair}"
                    : !string.IsNullOrWhiteSpace(single)
                        ? $"Тёплая закуска с {single}"
                        : "Тёплая закуска с травами";
            }

            if (type.Contains("Выпеч", StringComparison.OrdinalIgnoreCase))
            {
                return !string.IsNullOrWhiteSpace(pair)
                    ? $"Румяная выпечка с {pair}"
                    : !string.IsNullOrWhiteSpace(single)
                        ? $"Румяная выпечка с {single}"
                        : "Домашняя румяная выпечка";
            }

            if (type.Contains("Напит", StringComparison.OrdinalIgnoreCase))
            {
                return !string.IsNullOrWhiteSpace(pair)
                    ? $"Освежающий напиток с {pair}"
                    : !string.IsNullOrWhiteSpace(single)
                        ? $"Освежающий напиток с {single}"
                        : "Освежающий фруктовый напиток";
            }

            if (type.Contains("Десерт", StringComparison.OrdinalIgnoreCase))
            {
                return !string.IsNullOrWhiteSpace(pair)
                    ? $"Нежный десерт с {pair}"
                    : !string.IsNullOrWhiteSpace(single)
                        ? $"Нежный десерт с {single}"
                        : "Нежный сливочный десерт";
            }

            if (type.Contains("Гарнир", StringComparison.OrdinalIgnoreCase))
            {
                return !string.IsNullOrWhiteSpace(pair)
                    ? $"Ароматный гарнир с {pair}"
                    : !string.IsNullOrWhiteSpace(single)
                        ? $"Ароматный гарнир с {single}"
                        : "Ароматный гарнир";
            }

            if (!string.IsNullOrWhiteSpace(meal))
            {
                string loweredMeal = meal.ToLowerInvariant();
                if (!string.IsNullOrWhiteSpace(pair))
                {
                    return $"Сытный {loweredMeal} с {pair}";
                }

                if (!string.IsNullOrWhiteSpace(single))
                {
                    return $"Сытный {loweredMeal} с {single}";
                }

                return $"Сытный {loweredMeal}";
            }

            if (!string.IsNullOrWhiteSpace(pair))
            {
                return $"Рагу из {pair}";
            }

            if (!string.IsNullOrWhiteSpace(single))
            {
                return $"Запечённое {single} с травами";
            }

            return "Овощное рагу с травами";
        }

        private static string TryBuildClassicTitle(string dishType, IReadOnlyList<string> ingredientNames)
        {
            if (ingredientNames.Count == 0)
            {
                return string.Empty;
            }

            bool hasEgg = ContainsAnyIngredient(ingredientNames, "яйц");
            bool hasMilk = ContainsAnyIngredient(ingredientNames, "молок", "кефир", "сливк");
            bool hasFlour = ContainsAnyIngredient(ingredientNames, "мука");
            bool hasCurd = ContainsAnyIngredient(ingredientNames, "творог");
            bool hasBanana = ContainsAnyIngredient(ingredientNames, "банан");
            bool hasApple = ContainsAnyIngredient(ingredientNames, "яблок");
            bool hasChicken = ContainsAnyIngredient(ingredientNames, "куриц", "филе");
            bool hasRice = ContainsAnyIngredient(ingredientNames, "рис");
            bool hasPotato = ContainsAnyIngredient(ingredientNames, "картоф");
            bool hasMeat = ContainsAnyIngredient(ingredientNames, "говяд", "свинин", "фарш", "мяс");
            bool hasCucumber = ContainsAnyIngredient(ingredientNames, "огур");
            bool hasTomato = ContainsAnyIngredient(ingredientNames, "томат", "помидор");
            bool hasMushroom = ContainsAnyIngredient(ingredientNames, "гриб", "шампиньон");
            bool isDrink = dishType.Contains("Напит", StringComparison.OrdinalIgnoreCase);
            bool isDessert = dishType.Contains("Десерт", StringComparison.OrdinalIgnoreCase);
            bool isSalad = dishType.Contains("Салат", StringComparison.OrdinalIgnoreCase);
            bool isFirst = dishType.Contains("Первые", StringComparison.OrdinalIgnoreCase);
            bool isPastry = dishType.Contains("Выпеч", StringComparison.OrdinalIgnoreCase);

            if ((isDrink || isDessert) && hasBanana && hasMilk)
            {
                return "Банановый смузи";
            }

            if ((isPastry || isDessert || dishType.Contains("Вторые", StringComparison.OrdinalIgnoreCase)) && hasEgg && hasMilk && hasFlour)
            {
                return "Пышные оладьи на молоке";
            }

            if ((isDessert || isPastry || dishType.Contains("Вторые", StringComparison.OrdinalIgnoreCase)) && hasCurd && hasEgg)
            {
                return "Творожные сырники";
            }

            if (isFirst && hasChicken && hasRice)
            {
                return "Куриный суп с рисом";
            }

            if (isFirst && hasMushroom)
            {
                return "Грибной крем-суп";
            }

            if (hasChicken && hasRice)
            {
                return "Курица с рисом на сковороде";
            }

            if (hasPotato && hasMeat)
            {
                return "Картофельная запеканка с мясом";
            }

            if (isSalad && hasCucumber && hasTomato)
            {
                return "Салат из огурцов и томатов";
            }

            if (isDessert && hasApple)
            {
                return "Яблочный десерт с корицей";
            }

            return string.Empty;
        }

        private static bool ContainsAnyIngredient(IEnumerable<string> ingredients, params string[] markers)
        {
            foreach (string raw in ingredients)
            {
                string value = raw.ToLowerInvariant();
                foreach (string marker in markers)
                {
                    if (value.Contains(marker, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool IsGenericTitle(string value)
        {
            string normalized = InputSanitizer.Clean(value, 200).ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(normalized))
            {
                return true;
            }

            return normalized is "домашний рецепт" or "адаптированный домашний рецепт" or "not specified" ||
                   normalized.Contains("авторский рецепт", StringComparison.Ordinal) ||
                   normalized.Contains("сбалансированный рецепт", StringComparison.Ordinal) ||
                   normalized.Contains("рецепт на", StringComparison.Ordinal) ||
                   normalized.Contains("блюдо шефа", StringComparison.Ordinal) ||
                   normalized.Contains("авторское блюдо", StringComparison.Ordinal) ||
                   normalized.Contains("горячее блюдо", StringComparison.Ordinal) ||
                   normalized.Contains("домашнее блюдо", StringComparison.Ordinal) ||
                   normalized.Contains("сезонное блюдо", StringComparison.Ordinal) ||
                   normalized.Contains("делвиан", StringComparison.Ordinal) ||
                   normalized.Contains("delvian", StringComparison.Ordinal) ||
                   normalized.Equals("ai", StringComparison.Ordinal) ||
                   normalized.Contains(" ai ", StringComparison.Ordinal);
        }

        private static string BuildFallbackDescription(string? title, IReadOnlyList<string> ingredients)
        {
            string safeTitle = InputSanitizer.Clean(title, 120);
            if (string.IsNullOrWhiteSpace(safeTitle))
            {
                safeTitle = "Овощное рагу";
            }

            List<string> names = ingredients
                .Select(ExtractIngredientName)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(3)
                .ToList();

            if (names.Count >= 2)
            {
                return $"«{safeTitle}» — яркое домашнее блюдо с акцентом на {names[0]} и {names[1]}, с понятными шагами и выразительным вкусом.";
            }

            if (names.Count == 1)
            {
                return $"«{safeTitle}» — аппетитное блюдо с акцентом на {names[0]} и аккуратной пошаговой подачей.";
            }

            return $"«{safeTitle}» — ароматное блюдо с насыщенным вкусом и подробным пошаговым приготовлением.";
        }

        private static string ExtractIngredientName(string raw)
        {
            string value = InputSanitizer.Clean(raw, 160);
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            string[] separators = { " — ", " - ", " – ", ": ", " = " };
            foreach (string separator in separators)
            {
                int idx = value.IndexOf(separator, StringComparison.Ordinal);
                if (idx > 0)
                {
                    return value[..idx].Trim();
                }
            }

            return value.Trim();
        }

        private static List<string> BuildStructuredFallbackSteps(
            RecipeGenerationRequest request,
            IReadOnlyList<string> ingredients,
            string title,
            string? modelContent = null)
        {
            List<string> ingredientNames = ingredients
                .Select(ExtractIngredientName)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(8)
                .ToList();

            string ingredientSummary = ingredientNames.Count > 0
                ? string.Join(", ", ingredientNames.Take(4))
                : "подготовленные продукты";

            int totalMinutes = Math.Clamp(request.CookingTimeMinutes, 12, 180);
            int prepMinutes = Math.Clamp(totalMinutes / 4, 5, 25);
            int cookMinutes = Math.Clamp(totalMinutes / 2, 8, 70);
            int finishMinutes = Math.Max(3, totalMinutes - prepMinutes - cookMinutes);

            List<string> steps = new()
            {
                $"Промойте и обсушите {ingredientSummary}; нарежьте продукты на кусочки одинакового размера, чтобы «{title}» готовился равномерно (примерно {prepMinutes} мин).",
                "Разогрейте сковороду или сотейник на среднем огне, добавьте 1 ст. л. масла и сначала прогрейте более плотные ингредиенты около 3 минут, помешивая.",
                $"Добавьте остальные ингредиенты, приправьте солью и специями по вкусу, убавьте огонь до среднего-низкого и готовьте под крышкой около {cookMinutes} мин, периодически перемешивая.",
                $"Проверьте текстуру: продукты должны стать мягкими, но не разваренными; при необходимости влейте 2 ст. л. воды и доведите до нужной консистенции за {finishMinutes} мин.",
                "Снимите крышку и на среднем огне выпарите лишнюю влагу около 2 минут, пока вкус не станет более концентрированным.",
                $"Попробуйте блюдо и отрегулируйте баланс: добавьте кислоту (сок лимона) или щепотку сахара, если требуется выровнять вкус.",
                "Выключите огонь, вмешайте финальные ароматические добавки (зелень, чеснок, специи) и дайте блюду отдохнуть 3 минуты.",
                $"Подавайте горячим на подогретой тарелке, при желании добавьте соус или гарнир, чтобы подчеркнуть вкус «{title}»."
            };

            if (!string.IsNullOrWhiteSpace(modelContent))
            {
                List<string> fromModel = NormalizeSteps(InputSanitizer.CleanList(
                    SplitNaturalList(modelContent, allowCommaSplit: false),
                    maxItems: 100,
                    maxItemLength: 300));

                foreach (string step in fromModel)
                {
                    if (steps.Count >= 10)
                    {
                        break;
                    }

                    if (step.Length >= 35 && !steps.Any(existing => string.Equals(existing, step, StringComparison.OrdinalIgnoreCase)))
                    {
                        steps.Add(step);
                    }
                }
            }

            List<string> normalized = NormalizeSteps(steps).Take(12).ToList();
            while (normalized.Count < 8)
            {
                normalized.Add("Перед подачей попробуйте блюдо ещё раз и при необходимости аккуратно скорректируйте соль, кислоту и густоту соуса.");
            }

            return NormalizeSteps(normalized).Take(12).ToList();
        }

        private static string BuildFallbackImageUrl(string seedSource, IEnumerable<string>? ingredients = null, string? query = null)
        {
            return RecipeImageUrlBuilder.BuildUrl(seedSource, ingredients, query);
        }

        private static List<string> NormalizeIngredientsWithAmounts(List<string> ingredients)
        {
            return ingredients
                .Select(NormalizeIngredientWithAmount)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(100)
                .ToList();
        }

        private static string NormalizeIngredientWithAmount(string raw)
        {
            string value = InputSanitizer.Clean(raw, 160);
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            if (TrySplitIngredient(value, out string titleWithAmount, out string amount))
            {
                return $"{titleWithAmount} — {amount}";
            }

            string title = value.Trim(' ', ',', '.', ';', ':');
            string inferredAmount = InferIngredientAmount(title);
            return $"{title} — {inferredAmount}";
        }

        private static bool TrySplitIngredient(string value, out string title, out string amount)
        {
            title = string.Empty;
            amount = string.Empty;

            string[] separators = { " — ", " - ", " – ", ": ", " = " };
            foreach (string separator in separators)
            {
                int separatorIndex = value.IndexOf(separator, StringComparison.Ordinal);
                if (separatorIndex <= 0)
                {
                    continue;
                }

                string parsedTitle = value[..separatorIndex].Trim();
                string parsedAmount = value[(separatorIndex + separator.Length)..].Trim();
                if (string.IsNullOrWhiteSpace(parsedTitle) || string.IsNullOrWhiteSpace(parsedAmount))
                {
                    continue;
                }

                title = parsedTitle;
                amount = parsedAmount;
                return true;
            }

            Match match = Regex.Match(
                value,
                @"^(?<title>.+?)\s+(?<amount>\d+[.,]?\d*\s?(г|гр|кг|мл|л|шт\.?|ч\.л\.?|ст\.л\.?|зубчик(а|ов)?|пучок|щепотка|стакан(а|ов)?|ломтик(а|ов)?))$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

            if (!match.Success)
            {
                return false;
            }

            string parsedTitleFromTail = match.Groups["title"].Value.Trim();
            string parsedAmountFromTail = match.Groups["amount"].Value.Trim();
            if (string.IsNullOrWhiteSpace(parsedTitleFromTail) || string.IsNullOrWhiteSpace(parsedAmountFromTail))
            {
                return false;
            }

            title = parsedTitleFromTail;
            amount = parsedAmountFromTail;
            return true;
        }

        private static string InferIngredientAmount(string ingredientTitle)
        {
            string normalized = ingredientTitle.ToLowerInvariant();
            if (normalized.Contains("по вкусу", StringComparison.OrdinalIgnoreCase))
            {
                return "по вкусу";
            }

            string[] countableHints =
            {
                "яйц", "помидор", "томат", "огур", "яблок", "банан", "лук", "морков",
                "перец", "картоф", "зубчик", "шампиньон", "гриб", "авокадо"
            };

            if (countableHints.Any(hint => normalized.Contains(hint, StringComparison.Ordinal)))
            {
                return "1 шт.";
            }

            string[] liquidHints =
            {
                "вода", "молок", "сливк", "бульон", "сок", "кефир", "йогурт", "соус"
            };

            if (liquidHints.Any(hint => normalized.Contains(hint, StringComparison.Ordinal)))
            {
                return "200 мл";
            }

            string[] spoonHints =
            {
                "масло", "уксус", "мед", "сироп", "паста", "горчица"
            };

            if (spoonHints.Any(hint => normalized.Contains(hint, StringComparison.Ordinal)))
            {
                return "1 ст. л.";
            }

            string[] tasteHints =
            {
                "соль", "перец", "приправ", "спец", "зелень"
            };

            if (tasteHints.Any(hint => normalized.Contains(hint, StringComparison.Ordinal)))
            {
                return "по вкусу";
            }

            return "100 г";
        }

        private static List<string> NormalizeSteps(List<string> rawSteps)
        {
            List<string> normalized = new();
            HashSet<string> stepKeys = new(StringComparer.Ordinal);
            foreach (string rawStep in rawSteps)
            {
                foreach (string chunk in SplitCompositeStep(rawStep))
                {
                    string step = InputSanitizer.Clean(chunk, 300);
                    if (string.IsNullOrWhiteSpace(step))
                    {
                        continue;
                    }

                    step = Regex.Replace(step, @"^\s*(шаг\s*\d+[:.)]*|\d+[).:]\s*|[-•*]\s*)", string.Empty, RegexOptions.IgnoreCase);
                    step = step.Trim();
                    if (string.IsNullOrWhiteSpace(step))
                    {
                        continue;
                    }

                    if (IsTechnicalStepNoise(step))
                    {
                        continue;
                    }

                    string dedupeKey = BuildStepDedupeKey(step);
                    if (string.IsNullOrWhiteSpace(dedupeKey) || !stepKeys.Add(dedupeKey))
                    {
                        continue;
                    }

                    normalized.Add(step);
                }
            }

            return normalized
                .Take(100)
                .ToList();
        }

        private static bool IsTechnicalStepNoise(string step)
        {
            string lower = step.Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(lower))
            {
                return true;
            }

            string[] markers =
            {
                "generate a recipe strictly matching",
                "dish name:",
                "meal type:",
                "dish type:",
                "include products:",
                "exclude products:",
                "budget limit",
                "fridge mode",
                "fridge products",
                "proteins/fats/carbs/fiber",
                "return json",
                "required fields",
                "calories:",
                "portions:",
                "satiety index:",
                "название блюда:",
                "тип приёма пищи:",
                "тип блюда:",
                "добавить ингредиенты:",
                "исключить ингредиенты:",
                "бюджет (руб):",
                "режим холодильника:",
                "продукты из холодильника:",
                "белки/жиры/углеводы/клетчатка:",
                "верни только json"
            };

            if (markers.Any(marker => lower.Contains(marker, StringComparison.Ordinal)))
            {
                return true;
            }

            if ((lower.Contains('{') || lower.Contains('}')) &&
                (lower.Contains("title", StringComparison.Ordinal) ||
                 lower.Contains("imageurl", StringComparison.Ordinal) ||
                 lower.Contains("ingredients", StringComparison.Ordinal) ||
                 lower.Contains("steps", StringComparison.Ordinal)))
            {
                return true;
            }

            return false;
        }

        private static bool IsPromptArtifactText(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            string lower = text.ToLowerInvariant();
            string[] markers =
            {
                "generate a recipe strictly matching",
                "dish name:",
                "meal type:",
                "dish type:",
                "include products:",
                "exclude products:",
                "budget limit",
                "fridge mode",
                "fridge products",
                "proteins/fats/carbs/fiber",
                "return json",
                "название блюда:",
                "тип приёма пищи:",
                "тип блюда:",
                "добавить ингредиенты:",
                "исключить ингредиенты:"
            };

            return markers.Any(marker => lower.Contains(marker, StringComparison.Ordinal));
        }

        private static string BuildAttemptPrompt(string basePrompt, int attempt)
        {
            return basePrompt;
        }

        private static bool IsRecipeDetailedEnough(GeneratedRecipeDto recipe, out string reason)
        {
            if (string.IsNullOrWhiteSpace(recipe.Title) || recipe.Title.Trim().Length < 4)
            {
                reason = "Title is empty or too short.";
                return false;
            }

            if (recipe.Ingredients.Count < 3)
            {
                reason = "Too few ingredients.";
                return false;
            }

            List<string> steps = NormalizeSteps(recipe.Steps);
            if (steps.Count < 8)
            {
                reason = "Too few steps.";
                return false;
            }

            int genericCount = steps.Count(IsGenericPlaceholderStep);
            if (genericCount >= Math.Max(2, steps.Count - 2))
            {
                reason = "Steps look generic/template.";
                return false;
            }

            int detailedCount = steps.Count(step =>
            {
                string lower = step.ToLowerInvariant();
                bool hasDuration = Regex.IsMatch(lower, @"\b\d+\s*(мин|сек|час)\b", RegexOptions.IgnoreCase);
                bool hasTemperature = Regex.IsMatch(lower, @"\b\d{2,3}\s*°?c\b", RegexOptions.IgnoreCase);
                bool hasTechnique = lower.Contains("обжар", StringComparison.Ordinal) ||
                                    lower.Contains("запек", StringComparison.Ordinal) ||
                                    lower.Contains("туш", StringComparison.Ordinal) ||
                                    lower.Contains("вар", StringComparison.Ordinal) ||
                                    lower.Contains("взб", StringComparison.Ordinal) ||
                                    lower.Contains("смеш", StringComparison.Ordinal);
                return hasDuration || hasTemperature || hasTechnique || step.Length >= 55;
            });

            if (detailedCount < Math.Max(5, steps.Count / 2))
            {
                reason = "Steps are not specific enough.";
                return false;
            }

            recipe.Steps = steps.Take(12).ToList();
            reason = string.Empty;
            return true;
        }

        private static bool IsGenericPlaceholderStep(string step)
        {
            string value = step.Trim().ToLowerInvariant();
            if (value.Length < 24)
            {
                return true;
            }

            string[] genericMarkers =
            {
                "подготовьте ингредиенты",
                "смешайте ингредиенты",
                "доведите до готовности",
                "подавайте блюдо",
                "по вкусу",
                "при необходимости скорректируйте"
            };

            return genericMarkers.Any(marker => value.Contains(marker, StringComparison.Ordinal));
        }

        private static IEnumerable<string> SplitCompositeStep(string raw)
        {
            string value = InputSanitizer.Clean(raw, 1200);
            if (string.IsNullOrWhiteSpace(value))
            {
                return Array.Empty<string>();
            }

            List<string> result = new();
            foreach (string chunk in value.Split(new[] { '\n', ';', '|' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string[] numberedParts = Regex.Split(
                    chunk,
                    @"\s+(?=(?:шаг\s*)?\d+[).:]\s+)",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                foreach (string part in numberedParts)
                {
                    string cleaned = part.Trim();
                    if (!string.IsNullOrWhiteSpace(cleaned))
                    {
                        result.Add(cleaned);
                    }
                }
            }

            return result;
        }

        private static string BuildStepDedupeKey(string step)
        {
            string value = step.ToLowerInvariant();
            value = Regex.Replace(value, @"^\s*(шаг\s*\d+[:.)]*|\d+[).:]\s*|[-•*]\s*)", string.Empty, RegexOptions.IgnoreCase);
            value = Regex.Replace(value, @"[^а-яa-z0-9\s]", " ", RegexOptions.IgnoreCase);
            value = Regex.Replace(value, @"\b(шаг|подготовьте|ингредиенты|добавьте|затем|после|перед|подавайте|блюдо)\b", " ", RegexOptions.IgnoreCase);
            value = Regex.Replace(value, @"\s+", " ").Trim();

            if (value.Length < 12)
            {
                value = Regex.Replace(step.ToLowerInvariant(), @"\s+", " ").Trim();
            }

            return value;
        }

        private static bool HasCyrillic(string value)
        {
            return !string.IsNullOrWhiteSpace(value) &&
                   Regex.IsMatch(value, "[А-Яа-яЁё]", RegexOptions.CultureInvariant);
        }

        private static int CountCyrillicEntries(IEnumerable<string> values)
        {
            return values.Count(HasCyrillic);
        }

        private static List<string> BuildRussianIngredientFallback(RecipeGenerationRequest request)
        {
            List<string> fallback = InputSanitizer.CleanList(
                SplitNaturalList(request.IncludeProducts).Concat(request.FridgeProducts).ToList(),
                maxItems: 100,
                maxItemLength: 160);
            fallback = NormalizeIngredientsWithAmounts(fallback);
            fallback = EnsureDishHasEnoughIngredients(request, fallback);
            if (fallback.Count == 0)
            {
                fallback.Add("Ингредиенты уточняются по описанию блюда.");
            }

            return fallback;
        }

        private static List<string> EnsureDishHasEnoughIngredients(
            RecipeGenerationRequest request,
            List<string> ingredients)
        {
            List<string> result = NormalizeIngredientsWithAmounts(ingredients);
            if (result.Count >= 6)
            {
                return result;
            }

            HashSet<string> exclusions = new(
                SplitNaturalList(request.ExcludeProducts)
                    .Select(value => InputSanitizer.Clean(value, 80).ToLowerInvariant())
                    .Where(value => !string.IsNullOrWhiteSpace(value)),
                StringComparer.OrdinalIgnoreCase);

            string dishType = request.DishTypes.FirstOrDefault() ?? string.Empty;
            bool isDessert = dishType.Contains("десерт", StringComparison.OrdinalIgnoreCase);
            bool isDrink = dishType.Contains("напит", StringComparison.OrdinalIgnoreCase);

            List<string> pantry = isDessert
                ? new List<string>
                {
                    "сахар — 1 ст. л.",
                    "ванильный экстракт — 1/4 ч. л.",
                    "лимонный сок — 1 ч. л.",
                    "щепотка соли — по вкусу"
                }
                : isDrink
                    ? new List<string>
                    {
                        "вода — 250 мл",
                        "мёд — 1 ч. л.",
                        "лимонный сок — 1 ч. л.",
                        "лёд — 3-4 кубика"
                    }
                    : new List<string>
                    {
                        "оливковое масло — 1 ст. л.",
                        "соль — по вкусу",
                        "перец чёрный — по вкусу",
                        "лук репчатый — 1 шт.",
                        "чеснок — 1 зубчик",
                        "свежая зелень — по вкусу"
                    };

            HashSet<string> existingNames = new(
                result.Select(ExtractIngredientName).Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.ToLowerInvariant()),
                StringComparer.OrdinalIgnoreCase);

            foreach (string addition in pantry)
            {
                if (result.Count >= 6)
                {
                    break;
                }

                string ingredientName = ExtractIngredientName(addition).ToLowerInvariant();
                if (string.IsNullOrWhiteSpace(ingredientName) || existingNames.Contains(ingredientName))
                {
                    continue;
                }

                bool isExcluded = exclusions.Any(excluded =>
                    ingredientName.Contains(excluded, StringComparison.OrdinalIgnoreCase) ||
                    excluded.Contains(ingredientName, StringComparison.OrdinalIgnoreCase));

                if (isExcluded)
                {
                    continue;
                }

                result.Add(addition);
                existingNames.Add(ingredientName);
            }

            return NormalizeIngredientsWithAmounts(result);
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
            return GetStringList(root, allowCommaSplit: true, names);
        }

        private static List<string> GetStringList(JsonElement root, bool allowCommaSplit, params string[] names)
        {
            if (!TryGetProperty(root, out JsonElement property, names))
            {
                return new List<string>();
            }

            return ParseStringListFromJsonValue(property, allowCommaSplit);
        }

        private static List<string> ParseStringListFromJsonValue(JsonElement value, bool allowCommaSplit = true)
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
                return SplitNaturalList(value.GetString(), allowCommaSplit);
            }

            if (value.ValueKind == JsonValueKind.Object &&
                TryGetProperty(value, out JsonElement nested, "items", "list", "values", "ingredients", "steps", "instructions", "products"))
            {
                return ParseStringListFromJsonValue(nested, allowCommaSplit);
            }

            return new List<string>();
        }

        private static List<string> SplitNaturalList(string? raw, bool allowCommaSplit = true)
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

            if (allowCommaSplit && chunks.Count <= 1 && normalized.Contains(',', StringComparison.Ordinal))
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

        private static string Truncate(string? value, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            string trimmed = value.Trim();
            return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
        }
    }
}


