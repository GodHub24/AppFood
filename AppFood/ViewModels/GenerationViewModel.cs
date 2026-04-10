using AppFood.Factories;
using AppFood.Models;
using AppFood.Services;
using System.Text.RegularExpressions;

namespace AppFood.ViewModels
{
    public sealed class GenerationViewModel
    {
        private static readonly Dictionary<string, string[]> DiseaseRestrictionKeywords = new(StringComparer.OrdinalIgnoreCase)
        {
            ["гастрит"] = new[] { "жарен", "остр", "перец", "чили", "уксус", "копчен", "алкогол", "кофе", "маринад" },
            ["язва"] = new[] { "жарен", "остр", "перец", "чили", "уксус", "копчен", "алкогол", "кофе", "маринад" },
            ["панкреатит"] = new[] { "жирн", "жарен", "копчен", "колбас", "сало", "майонез", "фастфуд", "алкогол" },
            ["холецистит"] = new[] { "жирн", "жарен", "остр", "копчен", "майонез", "сало" },
            ["диабет"] = new[] { "сахар", "слад", "мед", "сироп", "варенье", "шоколад", "торт", "пирож", "конфет" },
            ["целиакия"] = new[] { "глютен", "пшениц", "рожь", "ячмен", "мука", "манк", "макарон" },
            ["подагра"] = new[] { "печен", "почки", "субпродукт", "сардин", "анчоус", "шпрот", "селедк", "красн мясо" },
            ["гипертония"] = new[] { "очень сол", "солен", "копчен", "консервы" },
            ["непереносимость лактозы"] = new[] { "молок", "сливк", "сыр", "творог", "йогурт", "кефир", "сметан", "сливочн" },
            ["лактазная недостаточность"] = new[] { "молок", "сливк", "сыр", "творог", "йогурт", "кефир", "сметан", "сливочн" }
        };

        private readonly ApiService _apiService;
        private readonly IRecipeGenerationRequestFactory _requestFactory;

        private readonly List<string> _vitamins = new();
        private readonly List<string> _fridgeProducts = new();

        public GenerationViewModel(ApiService apiService, IRecipeGenerationRequestFactory requestFactory)
        {
            _apiService = apiService;
            _requestFactory = requestFactory;
        }

        public IReadOnlyList<string> MealTypes { get; } = new[] { "Завтрак", "Обед", "Ужин", "Полдник", "Перекус" };
        public IReadOnlyList<string> WorkoutTypes { get; } = new[] { "Без тренировки", "До тренировки", "Во время тренировки", "После тренировки" };
        public IReadOnlyList<string> FridgeModes { get; } = new[] { "Не применять", "Применить", "Только из холодильника" };

        public IReadOnlyList<string> Vitamins => _vitamins;
        public IReadOnlyList<string> FridgeProducts => _fridgeProducts;

        public void LoadState()
        {
            _fridgeProducts.Clear();
            _fridgeProducts.AddRange(AppSession.FridgeProducts);
        }

        public bool AddVitamin(string value)
        {
            string sanitized = value.Trim();
            if (string.IsNullOrWhiteSpace(sanitized))
            {
                return false;
            }

            if (_vitamins.Any(x => x.Equals(sanitized, StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            _vitamins.Add(sanitized);
            return true;
        }

        public bool RemoveVitamin(string value)
        {
            return _vitamins.Remove(value);
        }

        public bool AddFridgeProduct(string value)
        {
            string sanitized = value.Trim();
            if (string.IsNullOrWhiteSpace(sanitized))
            {
                return false;
            }

            if (_fridgeProducts.Any(x => x.Equals(sanitized, StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            _fridgeProducts.Add(sanitized);
            AppSession.SetFridgeProducts(_fridgeProducts);
            return true;
        }

        public bool RemoveFridgeProduct(string value)
        {
            bool removed = _fridgeProducts.Remove(value);
            if (removed)
            {
                AppSession.SetFridgeProducts(_fridgeProducts);
            }

            return removed;
        }

        public void ClearFridge()
        {
            _fridgeProducts.Clear();
            AppSession.SetFridgeProducts(_fridgeProducts);
        }

        public async Task<FridgeOperationResult> AnalyzeFridgeAsync(string? selectedPhotoPath, string manualProducts)
        {
            ApiResult<FridgeAnalyzeResponse> result = await _apiService.AnalyzeFridgeAsync(selectedPhotoPath, manualProducts);
            if (!result.Success || result.Data is null)
            {
                return FridgeOperationResult.Fail(result.ErrorMessage);
            }

            _fridgeProducts.Clear();
            _fridgeProducts.AddRange(result.Data.Products
                .Select(x => x.Trim())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase));
            AppSession.SetFridgeProducts(_fridgeProducts);

            return FridgeOperationResult.Ok(result.Data.Message);
        }

        public async Task<GenerationOperationResult> GenerateRecipeAsync(GenerationFormInput form)
        {
            return await GenerateRecipeCoreAsync(form, isAdaptiveRequest: false);
        }

        public async Task<GenerationOperationResult> GenerateAdaptiveRecipeAsync(GenerationFormInput form)
        {
            GenerationFormInput adaptedForm = BuildAdaptedForm(form);
            GenerationOperationResult result = await GenerateRecipeCoreAsync(adaptedForm, isAdaptiveRequest: true);

            if (!result.Success && IsHealthRestrictionMessage(result.Message))
            {
                return GenerationOperationResult.Fail(
                    "Не удалось безопасно адаптировать рецепт под ваши ограничения. Попробуйте изменить исходные параметры.");
            }

            return result;
        }

        public static bool IsHealthRestrictionMessage(string? message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return false;
            }

            return message.Contains("аллерген", StringComparison.OrdinalIgnoreCase) ||
                   message.Contains("недоступно из-за болезни", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsAuthRequiredMessage(string? message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return false;
            }

            return message.Contains("Сессия истекла", StringComparison.OrdinalIgnoreCase) ||
                   message.Contains("Требуется вход", StringComparison.OrdinalIgnoreCase) ||
                   message.Contains("войдите в аккаунт", StringComparison.OrdinalIgnoreCase);
        }

        private async Task<GenerationOperationResult> GenerateRecipeCoreAsync(GenerationFormInput form, bool isAdaptiveRequest)
        {
            if (AppSession.CurrentUserId <= 0)
            {
                return GenerationOperationResult.Fail("Сначала войдите по ФИО и паролю или пройдите регистрацию.");
            }

            RecipeGenerationRequest request = _requestFactory.Build(
                AppSession.CurrentUserId,
                form,
                _vitamins,
                _fridgeProducts);

            string? preValidationError = ValidateHealthRestrictionsBeforeGeneration(request);
            if (!string.IsNullOrWhiteSpace(preValidationError))
            {
                return GenerationOperationResult.Fail(preValidationError);
            }

            string imageDishName = BuildImageDishName(request);
            string imageIngredients = BuildImageIngredients(request);
            string imageContext = string.IsNullOrWhiteSpace(imageIngredients)
                ? imageDishName
                : $"{imageDishName}, {imageIngredients}";
            Task<ApiResult<RecipeGenerationResponse>> recipeTask = GenerateRecipeWithRetryAsync(request);
            Task<ApiResult<string>> imageTask = _apiService.GetRecipeImageByGetAsync(imageDishName, imageIngredients);

            ApiResult<RecipeGenerationResponse> result = await recipeTask;

            if (!result.Success || result.Data is null)
            {
                string errorMessage = string.IsNullOrWhiteSpace(result.ErrorMessage)
                    ? "Не удалось получить рецепт от сервера. Проверьте подключение и повторите попытку."
                    : result.ErrorMessage;

                return GenerationOperationResult.Fail(errorMessage);
            }

            ApiResult<string> imageResult;
            try
            {
                // Keep a single completion point for UX: recipe and image are prepared together.
                imageResult = await imageTask.WaitAsync(TimeSpan.FromSeconds(12));
            }
            catch (TimeoutException)
            {
                imageResult = ApiResult<string>.Ok(ApiService.BuildFallbackRecipeImageUrl(imageContext));
            }
            catch (Exception)
            {
                imageResult = ApiResult<string>.Ok(ApiService.BuildFallbackRecipeImageUrl(imageContext));
            }

            string imageByTitle = imageResult.Success && !string.IsNullOrWhiteSpace(imageResult.Data)
                ? _apiService.NormalizeImageUrl(imageResult.Data)
                : string.Empty;

            GeneratedRecipe generated = result.Data.Recipe;
            generated.Title = RecipeCardMapper.Sanitize(generated.Title);
            generated.AuthorName = RecipeCardMapper.Sanitize(generated.AuthorName);
            generated.Description = RecipeCardMapper.Sanitize(generated.Description);
            generated.ImageUrl = !string.IsNullOrWhiteSpace(imageByTitle)
                ? imageByTitle
                : _apiService.NormalizeImageUrl(generated.ImageUrl);
            if (string.IsNullOrWhiteSpace(generated.ImageUrl))
            {
                generated.ImageUrl = ApiService.BuildFallbackRecipeImageUrl(generated.Title);
            }
            generated.Vitamins = RecipeCardMapper.Sanitize(generated.Vitamins);
            generated.MacroElements = RecipeCardMapper.Sanitize(generated.MacroElements);
            generated.MicroElements = RecipeCardMapper.Sanitize(generated.MicroElements);
            generated.MealType = RecipeCardMapper.Sanitize(generated.MealType);
            generated.Workout = RecipeCardMapper.Sanitize(generated.Workout);
            generated.Ingredients = generated.Ingredients
                .Select(RecipeCardMapper.Sanitize)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .ToList();
            generated.Steps = generated.Steps
                .Select(RecipeCardMapper.Sanitize)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .ToList();

            if (string.IsNullOrWhiteSpace(generated.Title))
            {
                generated.Title = BuildFallbackTitle(request);
            }

            generated.Ingredients = EnsureIngredientAmounts(generated.Ingredients);
            generated.Steps = EnsureRecipeSteps(generated);

            string? postValidationError = ValidateHealthRestrictionsAfterGeneration(generated);
            if (!string.IsNullOrWhiteSpace(postValidationError))
            {
                return GenerationOperationResult.Fail(postValidationError);
            }

            AppSession.AddGeneratedRecipe(generated);

            string successMessage = isAdaptiveRequest
                ? "Адаптированный рецепт готов. Ограничения по здоровью учтены."
                : result.Data.Message;

            return GenerationOperationResult.Ok(
                RecipeCardMapper.FromGeneratedRecipe(generated, _apiService.NormalizeImageUrl),
                successMessage);
        }

        public static RecipeCard ToRecipeCard(GeneratedRecipe recipe)
        {
            return RecipeCardMapper.FromGeneratedRecipe(recipe);
        }

        private static string? ValidateHealthRestrictionsBeforeGeneration(RecipeGenerationRequest request)
        {
            List<string> allergies = AppSession.Profile.Allergens
                .Select(RecipeCardMapper.Sanitize)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            List<string> diseases = AppSession.Profile.Diseases
                .Select(RecipeCardMapper.Sanitize)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            List<string> requestedTerms = new();
            requestedTerms.AddRange(SplitTerms(request.DishName));
            requestedTerms.AddRange(SplitTerms(request.IncludeProducts));
            requestedTerms.AddRange(request.FridgeProducts.Select(RecipeCardMapper.Sanitize));

            string? allergyError = FindAllergyError(allergies, requestedTerms);
            if (!string.IsNullOrWhiteSpace(allergyError))
            {
                return allergyError;
            }

            string? diseaseError = FindDiseaseError(diseases, requestedTerms);
            if (!string.IsNullOrWhiteSpace(diseaseError))
            {
                return diseaseError;
            }

            return null;
        }

        private static string? ValidateHealthRestrictionsAfterGeneration(GeneratedRecipe recipe)
        {
            List<string> allergies = AppSession.Profile.Allergens
                .Select(RecipeCardMapper.Sanitize)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            List<string> diseases = AppSession.Profile.Diseases
                .Select(RecipeCardMapper.Sanitize)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            List<string> generatedTerms = new();
            generatedTerms.AddRange(SplitTerms(recipe.Title));
            generatedTerms.AddRange(recipe.Ingredients.Select(RecipeCardMapper.Sanitize));

            string? allergyError = FindAllergyError(allergies, generatedTerms);
            if (!string.IsNullOrWhiteSpace(allergyError))
            {
                return allergyError;
            }

            string? diseaseError = FindDiseaseError(diseases, generatedTerms);
            if (!string.IsNullOrWhiteSpace(diseaseError))
            {
                return diseaseError;
            }

            return null;
        }

        private static string? FindAllergyError(IEnumerable<string> allergies, IEnumerable<string> sourceTerms)
        {
            foreach (string allergy in allergies)
            {
                foreach (string term in sourceTerms)
                {
                    if (IsRelatedTerm(term, allergy))
                    {
                        return $"Ошибка: ингредиент «{term}» нельзя использовать (аллерген: {allergy}).";
                    }
                }
            }

            return null;
        }

        private static string? FindDiseaseError(IEnumerable<string> diseases, IEnumerable<string> sourceTerms)
        {
            foreach (string disease in diseases)
            {
                string? key = ResolveDiseaseKey(disease);
                if (string.IsNullOrWhiteSpace(key))
                {
                    continue;
                }

                string[] restricted = DiseaseRestrictionKeywords[key];
                foreach (string term in sourceTerms)
                {
                    if (restricted.Any(marker => IsRelatedTerm(term, marker)))
                    {
                        return $"Это блюдо вам недоступно из-за болезни «{disease}».";
                    }
                }
            }

            return null;
        }

        private static string? ResolveDiseaseKey(string disease)
        {
            string normalized = disease.Trim().ToLowerInvariant();

            foreach ((string key, string[] markers) in DiseaseRestrictionKeywords)
            {
                if (normalized.Contains(key, StringComparison.Ordinal) ||
                    markers.Any(marker => normalized.Contains(marker, StringComparison.Ordinal)))
                {
                    return key;
                }
            }

            return null;
        }

        private static bool IsRelatedTerm(string source, string marker)
        {
            if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(marker))
            {
                return false;
            }

            string src = source.Trim().ToLowerInvariant();
            string mrk = marker.Trim().ToLowerInvariant();
            return src.Contains(mrk, StringComparison.Ordinal) || mrk.Contains(src, StringComparison.Ordinal);
        }

        private GenerationFormInput BuildAdaptedForm(GenerationFormInput form)
        {
            List<string> allergies = AppSession.Profile.Allergens
                .Select(RecipeCardMapper.Sanitize)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            List<string> diseases = AppSession.Profile.Diseases
                .Select(RecipeCardMapper.Sanitize)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            List<string> restrictionMarkers = BuildRestrictionMarkers(allergies, diseases);
            List<string> includeTerms = SplitTerms(form.IncludeProducts)
                .Where(term => !restrictionMarkers.Any(marker => IsRelatedTerm(term, marker)))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            List<string> excludeTerms = SplitTerms(form.ExcludeProducts);
            excludeTerms.AddRange(restrictionMarkers);
            excludeTerms = excludeTerms
                .Select(RecipeCardMapper.Sanitize)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            string safeDishName = string.IsNullOrWhiteSpace(form.DishName)
                ? "Адаптированный домашний рецепт"
                : RecipeCardMapper.Sanitize(form.DishName);

            if (restrictionMarkers.Any(marker => IsRelatedTerm(safeDishName, marker)))
            {
                safeDishName = "Адаптированный домашний рецепт";
            }

            bool hasRestrictedFridgeProduct = _fridgeProducts.Any(product =>
                restrictionMarkers.Any(marker => IsRelatedTerm(product, marker)));
            string adaptiveFridgeMode = hasRestrictedFridgeProduct ? "Не применять" : form.FridgeMode;

            return new GenerationFormInput
            {
                DishName = safeDishName,
                MealType = form.MealType,
                DishTypes = form.DishTypes
                    .Select(RecipeCardMapper.Sanitize)
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList(),
                IncludeProducts = string.Join(", ", includeTerms),
                ExcludeProducts = string.Join(", ", excludeTerms),
                CostBudget = form.CostBudget,
                Calories = form.Calories,
                Portions = form.Portions,
                Proteins = form.Proteins,
                Fats = form.Fats,
                Carbs = form.Carbs,
                Fiber = form.Fiber,
                CookingTimeMinutes = form.CookingTimeMinutes,
                WorkoutStage = form.WorkoutStage,
                Vitamins = form.Vitamins,
                MacroMarker = form.MacroMarker,
                MicroMarker = form.MicroMarker,
                PromptInstruction = BuildAdaptivePromptInstruction(
                    form.PromptInstruction,
                    allergies,
                    diseases,
                    excludeTerms),
                SatietyIndex = form.SatietyIndex,
                FridgeMode = adaptiveFridgeMode
            };
        }

        private static string BuildAdaptivePromptInstruction(
            string? basePromptInstruction,
            IReadOnlyCollection<string> allergies,
            IReadOnlyCollection<string> diseases,
            IReadOnlyCollection<string> restrictedTerms)
        {
            List<string> parts = new();

            string baseInstruction = RecipeCardMapper.Sanitize(basePromptInstruction ?? string.Empty);
            if (!string.IsNullOrWhiteSpace(baseInstruction))
            {
                parts.Add(baseInstruction);
            }

            parts.Add("Адаптируй рецепт строго под ограничения здоровья пользователя.");

            if (allergies.Count > 0)
            {
                parts.Add($"Аллергены пользователя: {string.Join(", ", allergies)}.");
            }

            if (diseases.Count > 0)
            {
                parts.Add($"Заболевания пользователя: {string.Join(", ", diseases)}.");
            }

            if (restrictedTerms.Count > 0)
            {
                parts.Add($"Строго исключи: {string.Join(", ", restrictedTerms)}.");
            }

            parts.Add("Подбери безопасные замены и явно перечисли их в ингредиентах и шагах.");
            return string.Join(" ", parts.Where(part => !string.IsNullOrWhiteSpace(part)));
        }

        private static List<string> BuildRestrictionMarkers(
            IReadOnlyCollection<string> allergies,
            IReadOnlyCollection<string> diseases)
        {
            HashSet<string> markers = new(StringComparer.OrdinalIgnoreCase);

            foreach (string allergy in allergies)
            {
                string sanitized = RecipeCardMapper.Sanitize(allergy);
                if (!string.IsNullOrWhiteSpace(sanitized))
                {
                    markers.Add(sanitized);
                }
            }

            foreach (string disease in diseases)
            {
                string sanitizedDisease = RecipeCardMapper.Sanitize(disease);
                if (!string.IsNullOrWhiteSpace(sanitizedDisease))
                {
                    markers.Add(sanitizedDisease);
                }

                string? key = ResolveDiseaseKey(disease);
                if (string.IsNullOrWhiteSpace(key))
                {
                    continue;
                }

                markers.Add(key);
                foreach (string term in DiseaseRestrictionKeywords[key])
                {
                    markers.Add(term);
                }
            }

            return markers
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .ToList();
        }

        private async Task<ApiResult<RecipeGenerationResponse>> GenerateRecipeWithRetryAsync(RecipeGenerationRequest request)
        {
            const int maxAttempts = 3;
            ApiResult<RecipeGenerationResponse> lastResult = ApiResult<RecipeGenerationResponse>.Fail("Не удалось получить рецепт от сервера.");

            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                lastResult = await _apiService.GenerateRecipeAsync(request);
                if (lastResult.Success)
                {
                    return lastResult;
                }

                if (!IsTransientGenerationTransportFailure(lastResult.ErrorMessage) || attempt == maxAttempts)
                {
                    return lastResult;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(650 * attempt));
            }

            return lastResult;
        }

        private static bool IsTransientGenerationTransportFailure(string? message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return false;
            }

            return message.Contains("Не удалось подключиться к серверу", StringComparison.OrdinalIgnoreCase) ||
                   message.Contains("Сервер недоступен", StringComparison.OrdinalIgnoreCase) ||
                   message.Contains("Сервер временно недоступен", StringComparison.OrdinalIgnoreCase) ||
                   message.Contains("Генерация заняла больше времени", StringComparison.OrdinalIgnoreCase) ||
                   message.Contains("502", StringComparison.OrdinalIgnoreCase);
        }

        private static string BuildImageDishName(RecipeGenerationRequest request)
        {
            if (!string.IsNullOrWhiteSpace(request.DishName))
            {
                return request.DishName;
            }

            if (request.DishTypes.Count > 0 && !string.IsNullOrWhiteSpace(request.DishTypes[0]))
            {
                return request.DishTypes[0];
            }

            if (!string.IsNullOrWhiteSpace(request.IncludeProducts))
            {
                string firstProduct = SplitTerms(request.IncludeProducts).FirstOrDefault() ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(firstProduct))
                {
                    return firstProduct;
                }
            }

            if (!string.IsNullOrWhiteSpace(request.MealType) &&
                !string.Equals(request.MealType, "Любой", StringComparison.OrdinalIgnoreCase))
            {
                return request.MealType;
            }

            return "Авторский рецепт";
        }

        private static string BuildImageIngredients(RecipeGenerationRequest request)
        {
            List<string> terms = new();
            terms.AddRange(SplitTerms(request.IncludeProducts));
            terms.AddRange(request.FridgeProducts
                .Select(RecipeCardMapper.Sanitize)
                .Where(value => !string.IsNullOrWhiteSpace(value)));

            return string.Join(", ", terms
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(8));
        }

        private static string BuildFallbackTitle(RecipeGenerationRequest request)
        {
            if (!string.IsNullOrWhiteSpace(request.DishName))
            {
                return request.DishName;
            }

            if (request.DishTypes.Count > 0 && !string.IsNullOrWhiteSpace(request.DishTypes[0]))
            {
                return $"{request.DishTypes[0]} от Delvian";
            }

            if (!string.IsNullOrWhiteSpace(request.MealType) &&
                !string.Equals(request.MealType, "Любой", StringComparison.OrdinalIgnoreCase))
            {
                return $"{request.MealType} от Delvian";
            }

            return "Авторский рецепт от Delvian";
        }

        private static List<string> EnsureIngredientAmounts(List<string> ingredients)
        {
            if (ingredients.Count == 0)
            {
                return ingredients;
            }

            return ingredients
                .Select(NormalizeIngredientAmount)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static string NormalizeIngredientAmount(string ingredient)
        {
            string value = RecipeCardMapper.Sanitize(ingredient);
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            if (Regex.IsMatch(value, @"\d+\s?(г|гр|кг|мл|л|шт\.?|ч\.л\.?|ст\.л\.?)", RegexOptions.IgnoreCase))
            {
                return value;
            }

            if (value.Contains("по вкусу", StringComparison.OrdinalIgnoreCase))
            {
                return value.Contains('—') ? value : $"{value} — по вкусу";
            }

            string lower = value.ToLowerInvariant();
            if (lower.Contains("вода", StringComparison.Ordinal) ||
                lower.Contains("молок", StringComparison.Ordinal) ||
                lower.Contains("бульон", StringComparison.Ordinal) ||
                lower.Contains("сок", StringComparison.Ordinal))
            {
                return $"{value} — 200 мл";
            }

            if (lower.Contains("яйц", StringComparison.Ordinal) ||
                lower.Contains("помидор", StringComparison.Ordinal) ||
                lower.Contains("лук", StringComparison.Ordinal) ||
                lower.Contains("огур", StringComparison.Ordinal) ||
                lower.Contains("картоф", StringComparison.Ordinal))
            {
                return $"{value} — 1 шт.";
            }

            return $"{value} — 100 г";
        }

        private static List<string> EnsureRecipeSteps(GeneratedRecipe recipe)
        {
            List<string> result = NormalizeRecipeSteps(recipe.Steps);
            if (result.Count == 0)
            {
                List<string> stepsFromDescription = RecipeCardMapper.Sanitize(recipe.Description)
                    .Split(new[] { '\n', ';', '.', '!' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(value => Regex.Replace(value, @"^\s*(\d+[).:-]\s*|[-•*]\s*)", string.Empty))
                    .Select(RecipeCardMapper.Sanitize)
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .Take(8)
                    .ToList();

                result = NormalizeRecipeSteps(stepsFromDescription);
            }

            List<string> fallback = BuildDetailedClientFallbackSteps(recipe);
            HashSet<string> keys = result
                .Select(BuildStepKey)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .ToHashSet(StringComparer.Ordinal);

            foreach (string step in fallback)
            {
                string key = BuildStepKey(step);
                if (string.IsNullOrWhiteSpace(key) || !keys.Add(key))
                {
                    continue;
                }

                result.Add(step);
                if (result.Count >= 8)
                {
                    break;
                }
            }

            return result
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Take(10)
                .ToList();
        }

        private static List<string> NormalizeRecipeSteps(IEnumerable<string> steps)
        {
            List<string> result = new();
            HashSet<string> keys = new(StringComparer.Ordinal);

            foreach (string raw in steps)
            {
                foreach (string chunk in SplitCompositeStep(raw))
                {
                    string step = RecipeCardMapper.Sanitize(chunk);
                    if (string.IsNullOrWhiteSpace(step))
                    {
                        continue;
                    }

                    step = Regex.Replace(step, @"^\s*(шаг\s*\d+[:.)-]*|\d+[).:-]\s*|[-•*]\s*)", string.Empty, RegexOptions.IgnoreCase).Trim();
                    if (string.IsNullOrWhiteSpace(step))
                    {
                        continue;
                    }

                    string key = BuildStepKey(step);
                    if (string.IsNullOrWhiteSpace(key) || !keys.Add(key))
                    {
                        continue;
                    }

                    result.Add(step);
                }
            }

            return result;
        }

        private static IEnumerable<string> SplitCompositeStep(string raw)
        {
            string value = RecipeCardMapper.Sanitize(raw);
            if (string.IsNullOrWhiteSpace(value))
            {
                return Array.Empty<string>();
            }

            List<string> result = new();
            foreach (string chunk in value.Split(new[] { '\n', ';', '|' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string[] parts = Regex.Split(chunk, @"(?=\b(?:шаг\s*)?\d+\s*[).:-]\s*)", RegexOptions.IgnoreCase);
                foreach (string part in parts)
                {
                    string candidate = RecipeCardMapper.Sanitize(part);
                    if (!string.IsNullOrWhiteSpace(candidate))
                    {
                        result.Add(candidate);
                    }
                }
            }

            return result;
        }

        private static string BuildStepKey(string step)
        {
            string key = step.ToLowerInvariant();
            key = Regex.Replace(key, @"[^а-яa-z0-9\s]", " ");
            key = Regex.Replace(key, @"\b(шаг|подготовьте|ингредиенты|добавьте|затем|подавайте|блюдо)\b", " ", RegexOptions.IgnoreCase);
            key = Regex.Replace(key, @"\s+", " ").Trim();
            return key.Length < 10 ? step.ToLowerInvariant().Trim() : key;
        }

        private static List<string> BuildDetailedClientFallbackSteps(GeneratedRecipe recipe)
        {
            string title = RecipeCardMapper.Sanitize(recipe.Title);
            if (string.IsNullOrWhiteSpace(title))
            {
                title = "авторский рецепт";
            }

            List<string> ingredientNames = recipe.Ingredients
                .Select(RecipeCardMapper.Sanitize)
                .Select(value =>
                {
                    int separator = value.IndexOf('—');
                    return separator > 0 ? value[..separator].Trim() : value;
                })
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(6)
                .ToList();

            string ingredientLine = ingredientNames.Count == 0
                ? "основные ингредиенты"
                : string.Join(", ", ingredientNames);

            string context = $"{title} {recipe.MealType} {recipe.Description}".ToLowerInvariant();
            bool isSoup = context.Contains("суп", StringComparison.Ordinal);
            bool isSalad = context.Contains("салат", StringComparison.Ordinal);
            bool isDessert = context.Contains("десерт", StringComparison.Ordinal) || context.Contains("торт", StringComparison.Ordinal) || context.Contains("пирог", StringComparison.Ordinal);
            bool isDrink = context.Contains("напит", StringComparison.Ordinal) || context.Contains("смуси", StringComparison.Ordinal) || context.Contains("коктейл", StringComparison.Ordinal);

            List<string> steps = new()
            {
                $"Подготовьте ингредиенты для блюда «{title}»: {ingredientLine}.",
            };

            if (isDrink)
            {
                steps.Add("Сложите ингредиенты в блендер, добавьте жидкую основу и взбейте до однородной консистенции.");
                steps.Add("Отрегулируйте вкус и текстуру, при необходимости добавьте лед и еще раз кратко взбейте.");
                steps.Add("Подавайте сразу после приготовления, чтобы сохранить свежий вкус.");
            }
            else if (isSalad)
            {
                steps.Add("Нарежьте ингредиенты и соедините в глубокой миске, сохраняя одинаковый размер кусочков.");
                steps.Add("Добавьте заправку, аккуратно перемешайте и дайте салату настояться 5 минут.");
                steps.Add("Проверьте баланс вкуса и подавайте свежим.");
            }
            else if (isSoup)
            {
                steps.Add("Прогрейте кастрюлю, слегка обжарьте ароматическую основу и добавьте основные ингредиенты.");
                steps.Add("Влейте воду или бульон, доведите до кипения и варите до мягкости ингредиентов.");
                steps.Add("Приправьте по вкусу, дайте супу настояться 2-3 минуты и подавайте горячим.");
            }
            else if (isDessert)
            {
                steps.Add("Смешайте сухие и жидкие компоненты отдельно, затем объедините до гладкой массы.");
                steps.Add("Готовьте согласно типу блюда: в духовке или на сковороде до полной готовности.");
                steps.Add("Остудите блюдо, добавьте финальный декор и подавайте.");
            }
            else
            {
                steps.Add("Разогрейте сковороду или сотейник, начните готовку с ингредиентов, которым нужно больше времени.");
                steps.Add("Добавляйте остальные продукты по очереди, контролируя текстуру и степень готовности.");
                steps.Add("Финально отрегулируйте соль и специи, затем подавайте блюдо теплым.");
            }

            return NormalizeRecipeSteps(steps);
        }

        private static List<string> SplitTerms(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return new List<string>();
            }

            return raw
                .Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(RecipeCardMapper.Sanitize)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToList();
        }
    }

    public sealed class GenerationOperationResult
    {
        private GenerationOperationResult(bool success, string message, RecipeCard? recipe)
        {
            Success = success;
            Message = message;
            Recipe = recipe;
        }

        public bool Success { get; }
        public string Message { get; }
        public RecipeCard? Recipe { get; }

        public static GenerationOperationResult Ok(RecipeCard recipe, string message) => new(true, message, recipe);
        public static GenerationOperationResult Fail(string message) => new(false, message, null);
    }

    public sealed class FridgeOperationResult
    {
        private FridgeOperationResult(bool success, string message)
        {
            Success = success;
            Message = message;
        }

        public bool Success { get; }
        public string Message { get; }

        public static FridgeOperationResult Ok(string message) => new(true, message);
        public static FridgeOperationResult Fail(string message) => new(false, message);
    }
}
