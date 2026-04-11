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

            GenerationFormInput effectiveForm = form;
            RecipeGenerationRequest request = _requestFactory.Build(
                AppSession.CurrentUserId,
                effectiveForm,
                _vitamins,
                _fridgeProducts);

            string? preValidationError = ValidateHealthRestrictionsBeforeGeneration(request);
            if (!string.IsNullOrWhiteSpace(preValidationError))
            {
                return GenerationOperationResult.Fail(preValidationError);
            }

            if (!isAdaptiveRequest && ShouldAutoAdaptByHealthRules(request))
            {
                effectiveForm = BuildAdaptedForm(form);
                request = _requestFactory.Build(
                    AppSession.CurrentUserId,
                    effectiveForm,
                    _vitamins,
                    _fridgeProducts);
            }

            Task<ApiResult<RecipeGenerationResponse>> recipeTask = GenerateRecipeWithRetryAsync(request);

            ApiResult<RecipeGenerationResponse> result = await recipeTask;

            if (!result.Success || result.Data is null)
            {
                string errorMessage = string.IsNullOrWhiteSpace(result.ErrorMessage)
                    ? "Не удалось получить рецепт от сервера. Проверьте подключение и повторите попытку."
                    : result.ErrorMessage;

                return GenerationOperationResult.Fail(errorMessage);
            }

            GeneratedRecipe generated = result.Data.Recipe;
            generated.Title = RecipeCardMapper.Sanitize(generated.Title);
            generated.AuthorName = RecipeCardMapper.Sanitize(generated.AuthorName);
            generated.Description = SanitizeGeneratedDescription(generated.Description, generated.Title, generated.Ingredients);
            string imageByRecipe = _apiService.NormalizeImageUrl(generated.ImageUrl);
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
            if (generated.Steps.Count < 4)
            {
                return GenerationOperationResult.Fail("AI вернул неполный рецепт. Нажмите «Сгенерировать» еще раз.");
            }

            string? postValidationError = ValidateHealthRestrictionsAfterGeneration(generated);
            if (!string.IsNullOrWhiteSpace(postValidationError))
            {
                if (!isAdaptiveRequest)
                {
                    GenerationFormInput adaptedForm = BuildAdaptedForm(form);
                    return await GenerateRecipeCoreAsync(adaptedForm, isAdaptiveRequest: true);
                }

                return GenerationOperationResult.Fail(postValidationError);
            }

            string imageByGeneratedRecipe = string.Empty;
            if (string.IsNullOrWhiteSpace(imageByRecipe))
            {
                string imageDishName = generated.Title;
                string imageIngredients = BuildImageIngredientsFromGeneratedRecipe(generated);
                string imageContext = string.IsNullOrWhiteSpace(imageIngredients)
                    ? imageDishName
                    : $"{imageDishName}, {imageIngredients}";

                try
                {
                    ApiResult<string> imageResult = await _apiService
                        .GetRecipeImageByGetAsync(imageDishName, imageIngredients)
                        .WaitAsync(TimeSpan.FromSeconds(12));
                    if (imageResult.Success && !string.IsNullOrWhiteSpace(imageResult.Data))
                    {
                        imageByGeneratedRecipe = _apiService.NormalizeImageUrl(imageResult.Data);
                    }

                    if (string.IsNullOrWhiteSpace(imageByGeneratedRecipe))
                    {
                        imageByGeneratedRecipe = ApiService.BuildFallbackRecipeImageUrl(imageContext);
                    }
                }
                catch
                {
                    imageByGeneratedRecipe = ApiService.BuildFallbackRecipeImageUrl(imageContext);
                }
            }

            generated.ImageUrl = !string.IsNullOrWhiteSpace(imageByRecipe)
                ? imageByRecipe
                : imageByGeneratedRecipe;
            if (string.IsNullOrWhiteSpace(generated.ImageUrl))
            {
                generated.ImageUrl = ApiService.BuildFallbackRecipeImageUrl(generated.Title);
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

            if (requestedTerms.Count == 0)
            {
                return null;
            }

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

        private static bool ShouldAutoAdaptByHealthRules(RecipeGenerationRequest request)
        {
            bool hasAllergies = AppSession.Profile.Allergens.Any(value =>
                !string.IsNullOrWhiteSpace(RecipeCardMapper.Sanitize(value)));
            bool hasDiseases = AppSession.Profile.Diseases.Any(value =>
                !string.IsNullOrWhiteSpace(RecipeCardMapper.Sanitize(value)));

            if (!hasAllergies && !hasDiseases)
            {
                return false;
            }

            bool hasDishName = !string.IsNullOrWhiteSpace(RecipeCardMapper.Sanitize(request.DishName));
            return !hasDishName;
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
                ? string.Empty
                : RecipeCardMapper.Sanitize(form.DishName);

            if (restrictionMarkers.Any(marker => IsRelatedTerm(safeDishName, marker)))
            {
                safeDishName = string.Empty;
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
                   message.Contains("Сервер вернул нестандартный ответ", StringComparison.OrdinalIgnoreCase) ||
                   message.Contains("Генерация заняла больше времени", StringComparison.OrdinalIgnoreCase) ||
                   message.Contains("AI service is temporarily unavailable", StringComparison.OrdinalIgnoreCase) ||
                   message.Contains("AI service returned an error during recipe generation", StringComparison.OrdinalIgnoreCase) ||
                   message.Contains("AI-сервис временно недоступен", StringComparison.OrdinalIgnoreCase) ||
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

            return "Блюдо из доступных ингредиентов";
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

        private static string BuildImageIngredientsFromGeneratedRecipe(GeneratedRecipe recipe)
        {
            if (recipe.Ingredients.Count == 0)
            {
                return string.Empty;
            }

            return string.Join(", ", recipe.Ingredients
                .Select(value => RecipeCardMapper.Sanitize(value))
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value =>
                {
                    int delimiterIndex = value.IndexOf("—", StringComparison.Ordinal);
                    if (delimiterIndex > 0)
                    {
                        return value[..delimiterIndex].Trim();
                    }

                    return value;
                })
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(6));
        }

        private static string BuildFallbackTitle(RecipeGenerationRequest request)
        {
            string requested = RecipeCardMapper.Sanitize(request.DishName);
            if (!string.IsNullOrWhiteSpace(requested) && !IsGenericTitle(requested))
            {
                return requested;
            }

            string dishType = request.DishTypes.Count > 0
                ? RecipeCardMapper.Sanitize(request.DishTypes[0])
                : string.Empty;
            string mealType = RecipeCardMapper.Sanitize(request.MealType);
            if (string.Equals(mealType, "Любой", StringComparison.OrdinalIgnoreCase))
            {
                mealType = string.Empty;
            }

            List<string> includeTerms = SplitTerms(request.IncludeProducts);
            includeTerms.AddRange(request.FridgeProducts
                .Select(RecipeCardMapper.Sanitize)
                .Where(value => !string.IsNullOrWhiteSpace(value)));
            includeTerms = includeTerms
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            string classicTitle = TryBuildClassicTitle(dishType, includeTerms);
            if (!string.IsNullOrWhiteSpace(classicTitle))
            {
                return classicTitle;
            }

            string ingredient1 = includeTerms.Count > 0 ? includeTerms[0] : string.Empty;
            string ingredient2 = includeTerms.Count > 1 ? includeTerms[1] : string.Empty;

            if (!string.IsNullOrWhiteSpace(dishType) || !string.IsNullOrWhiteSpace(mealType))
            {
                return BuildRestaurantStyleTitle(dishType, mealType, ingredient1, ingredient2);
            }

            if (!string.IsNullOrWhiteSpace(ingredient1) && !string.IsNullOrWhiteSpace(ingredient2))
            {
                return $"Рагу из {ingredient1} и {ingredient2}";
            }

            if (!string.IsNullOrWhiteSpace(ingredient1))
            {
                return $"Запечённое {ingredient1} с травами";
            }

            return "Овощное рагу с травами";
        }

        private static string BuildRestaurantStyleTitle(string dishType, string mealType, string ingredient1, string ingredient2)
        {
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

            if (dishType.Contains("Первые", StringComparison.OrdinalIgnoreCase))
            {
                return !string.IsNullOrWhiteSpace(pair)
                    ? $"Нежный суп с {pair}"
                    : !string.IsNullOrWhiteSpace(single)
                        ? $"Нежный суп с {single}"
                        : "Овощной крем-суп";
            }

            if (dishType.Contains("Вторые", StringComparison.OrdinalIgnoreCase))
            {
                return !string.IsNullOrWhiteSpace(pair)
                    ? $"Рагу из {pair}"
                    : !string.IsNullOrWhiteSpace(single)
                        ? $"Запечённое {single} с травами"
                        : "Сытное рагу с овощами";
            }

            if (dishType.Contains("Салат", StringComparison.OrdinalIgnoreCase))
            {
                return !string.IsNullOrWhiteSpace(pair)
                    ? $"Свежий салат с {pair}"
                    : !string.IsNullOrWhiteSpace(single)
                        ? $"Свежий салат с {single}"
                        : "Свежий сезонный салат";
            }

            if (dishType.Contains("Закуск", StringComparison.OrdinalIgnoreCase))
            {
                return !string.IsNullOrWhiteSpace(pair)
                    ? $"Тёплая закуска с {pair}"
                    : !string.IsNullOrWhiteSpace(single)
                        ? $"Тёплая закуска с {single}"
                        : "Тёплая закуска с травами";
            }

            if (dishType.Contains("Напит", StringComparison.OrdinalIgnoreCase))
            {
                return !string.IsNullOrWhiteSpace(pair)
                    ? $"Освежающий напиток с {pair}"
                    : !string.IsNullOrWhiteSpace(single)
                        ? $"Освежающий напиток с {single}"
                        : "Освежающий фруктовый напиток";
            }

            if (dishType.Contains("Десерт", StringComparison.OrdinalIgnoreCase))
            {
                return !string.IsNullOrWhiteSpace(pair)
                    ? $"Нежный десерт с {pair}"
                    : !string.IsNullOrWhiteSpace(single)
                        ? $"Нежный десерт с {single}"
                        : "Нежный сливочный десерт";
            }

            if (!string.IsNullOrWhiteSpace(mealType))
            {
                string loweredMeal = mealType.ToLowerInvariant();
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

        private static string TryBuildClassicTitle(string dishType, IReadOnlyList<string> terms)
        {
            if (terms.Count == 0)
            {
                return string.Empty;
            }

            bool hasEgg = ContainsAnyTerm(terms, "яйц");
            bool hasMilk = ContainsAnyTerm(terms, "молок", "кефир", "сливк");
            bool hasFlour = ContainsAnyTerm(terms, "мука");
            bool hasCurd = ContainsAnyTerm(terms, "творог");
            bool hasBanana = ContainsAnyTerm(terms, "банан");
            bool hasApple = ContainsAnyTerm(terms, "яблок");
            bool hasChicken = ContainsAnyTerm(terms, "куриц", "филе");
            bool hasRice = ContainsAnyTerm(terms, "рис");
            bool hasPotato = ContainsAnyTerm(terms, "картоф");
            bool hasMeat = ContainsAnyTerm(terms, "говяд", "свинин", "фарш", "мяс");
            bool hasCucumber = ContainsAnyTerm(terms, "огур");
            bool hasTomato = ContainsAnyTerm(terms, "томат", "помидор");
            bool hasMushroom = ContainsAnyTerm(terms, "гриб", "шампиньон");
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

        private static bool ContainsAnyTerm(IEnumerable<string> terms, params string[] markers)
        {
            foreach (string term in terms)
            {
                string value = RecipeCardMapper.Sanitize(term).ToLowerInvariant();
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

        private static bool IsGenericTitle(string title)
        {
            string normalized = RecipeCardMapper.Sanitize(title).ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(normalized))
            {
                return true;
            }

            return normalized.Contains("рецепт", StringComparison.Ordinal) ||
                   normalized.Contains("блюдо шефа", StringComparison.Ordinal) ||
                   normalized.Contains("авторское блюдо", StringComparison.Ordinal) ||
                   normalized.Contains("домашнее блюдо", StringComparison.Ordinal) ||
                   normalized.Contains("сезонное блюдо", StringComparison.Ordinal) ||
                   normalized.Contains("сбалансированный", StringComparison.Ordinal) ||
                   normalized.Contains("delvian", StringComparison.Ordinal) ||
                   normalized.Equals("ai", StringComparison.Ordinal);
        }

        private static string SanitizeGeneratedDescription(string? rawDescription, string? title, IReadOnlyList<string> ingredients)
        {
            string description = RecipeCardMapper.Sanitize(rawDescription ?? string.Empty);
            if (string.IsNullOrWhiteSpace(description))
            {
                return BuildFallbackDescription(title, ingredients);
            }

            string lowered = description.ToLowerInvariant();
            string[] promptMarkers =
            {
                "generate a recipe strictly matching the user constraints",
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
                "required fields"
            };

            if (promptMarkers.Any(marker => lowered.Contains(marker, StringComparison.Ordinal)))
            {
                return BuildFallbackDescription(title, ingredients);
            }

            return description;
        }

        private static string BuildFallbackDescription(string? title, IReadOnlyList<string> ingredients)
        {
            string safeTitle = RecipeCardMapper.Sanitize(title ?? string.Empty);
            if (string.IsNullOrWhiteSpace(safeTitle))
            {
                safeTitle = "Овощное рагу";
            }

            List<string> names = ingredients
                .Select(value => RecipeCardMapper.Sanitize(value))
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value =>
                {
                    int delimiterIndex = value.IndexOf("—", StringComparison.Ordinal);
                    if (delimiterIndex > 0)
                    {
                        return value[..delimiterIndex].Trim();
                    }

                    return value;
                })
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(2)
                .ToList();

            if (names.Count >= 2)
            {
                return $"«{safeTitle}» — яркое блюдо с {names[0]} и {names[1]} с понятным пошаговым приготовлением.";
            }

            if (names.Count == 1)
            {
                return $"«{safeTitle}» — ароматное блюдо с акцентом на {names[0]} и удобной подачей.";
            }

            return $"«{safeTitle}» — домашнее блюдо с выразительным вкусом и аккуратной подачей.";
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

                    step = Regex.Replace(step, @"^\s*(шаг\s*\d+[:.)]*|\d+[).:]\s*|[-•*]\s*)", string.Empty, RegexOptions.IgnoreCase).Trim();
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
                string[] parts = Regex.Split(
                    chunk,
                    @"\s+(?=(?:шаг\s*)?\d+[).:]\s+)",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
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
