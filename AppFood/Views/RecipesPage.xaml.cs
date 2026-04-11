using AppFood.Models;
using AppFood.Services;
using AppFood.ViewModels;

namespace AppFood.Views
{
    public partial class RecipesPage : ContentPage
    {
        private const string AnyWorkoutValue = "Любая";

        private readonly ApiService _apiService = new();
        private readonly RecipesViewModel _viewModel;
        private readonly List<RecipeCard> _allRecipes = new();
        private readonly HashSet<string> _favoriteKeys = new(StringComparer.OrdinalIgnoreCase);

        private readonly string[] _mealTypes = { "Завтрак", "Обед", "Ужин", "Полдник", "Перекус" };
        private readonly string[] _dishTypes =
        {
            "Первые блюда",
            "Вторые блюда",
            "Салаты",
            "Закуски",
            "Выпечка",
            "Напиток",
            "Десерты",
            "Гарнир"
        };

        private readonly (string Label, string DishType)[] _quickDishTypeFilters =
        {
            ("🍲", "Первые блюда"),
            ("🍛", "Вторые блюда"),
            ("🥤", "Напиток"),
            ("🍰", "Десерты")
        };

        private readonly string[] _workoutTypes =
        {
            AnyWorkoutValue,
            "Без тренировки",
            "До тренировки",
            "Во время тренировки",
            "После тренировки"
        };

        private string _selectedMealType = string.Empty;
        private string _selectedDishType = string.Empty;

        private RecipeSortMode _sortMode = RecipeSortMode.Popular;
        private string _includeIngredientFilter = string.Empty;
        private string _excludeIngredientFilter = string.Empty;
        private string _vitaminsFilter = string.Empty;
        private string _macroElementsFilter = string.Empty;
        private string _microElementsFilter = string.Empty;
        private string _workoutFilter = AnyWorkoutValue;
        private int _minPortionsFilter = 1;
        private string _lastLoadError = string.Empty;
        private bool _isUiReady;

        public RecipesPage()
        {
            InitializeComponent();
            BindingContext = this;

            _viewModel = new RecipesViewModel(_apiService);
            OpenRecipeCommand = new Command<RecipeCard>(async recipe => await OpenRecipeAsync(recipe));
            ToggleFavoriteCommand = new Command<RecipeCard>(async recipe => await ToggleFavoriteAsync(recipe));

            Opacity = 0;
            InitializeWorkoutPicker();
            SetFilterTab(isBasicTab: true);
            RenderMealTypeFilterChips();
            RenderDishTypeFilterChips();
            RenderQuickDishTypeChips();
            UpdateFilterCostLabel();
            UpdateFilterTimeLabel();
            UpdateFilterServingsLabel();
            UpdateExtraFilterLabels();
            _isUiReady = true;
        }

        public Command<RecipeCard> OpenRecipeCommand { get; }
        public Command<RecipeCard> ToggleFavoriteCommand { get; }

        protected override async void OnAppearing()
        {
            base.OnAppearing();
            try
            {
                await RefreshDataAsync(showOverlay: true);
            }
            catch (Exception ex)
            {
                _lastLoadError = "Не удалось загрузить ленту. Проверьте интернет и повторите попытку.";
                System.Diagnostics.Debug.WriteLine($"RecipesPage load failed: {ex}");
                ApplySearchAndSort();
            }

            try
            {
                await MotionSystem.RevealAsync(this, MotionSystem.Standard);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"RecipesPage animation failed: {ex}");
            }

            try
            {
                UpdateResponsiveLayout();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"RecipesPage responsive layout failed: {ex}");
            }
        }

        private void InitializeWorkoutPicker()
        {
            FilterWorkoutPicker.ItemsSource = _workoutTypes.ToList();
            SetWorkoutPickerValue(_workoutFilter);
        }

        private void SetWorkoutPickerValue(string workout)
        {
            int index = Array.FindIndex(_workoutTypes,
                item => item.Equals(workout, StringComparison.OrdinalIgnoreCase));

            FilterWorkoutPicker.SelectedIndex = index >= 0 ? index : 0;
            _workoutFilter = FilterWorkoutPicker.SelectedItem?.ToString() ?? AnyWorkoutValue;
        }

        private async Task RefreshDataAsync(bool showOverlay)
        {
            FeedLoadingOverlay.IsVisible = showOverlay;
            try
            {
                await LoadFavoriteKeysAsync();
                await LoadRecipesAsync();
            }
            finally
            {
                FeedLoadingOverlay.IsVisible = false;
                RecipesRefreshView.IsRefreshing = false;
            }
        }

        private async Task LoadFavoriteKeysAsync()
        {
            _favoriteKeys.Clear();
            if (AppSession.CurrentUserId <= 0)
            {
                return;
            }

            ApiResult<List<FavoriteRecipeDto>> favoritesResult = await _apiService.GetFavoritesAsync(AppSession.CurrentUserId);
            if (!favoritesResult.Success || favoritesResult.Data is null)
            {
                return;
            }

            foreach (FavoriteRecipeDto favorite in favoritesResult.Data)
            {
                if (!string.IsNullOrWhiteSpace(favorite.RecipeKey))
                {
                    _favoriteKeys.Add(favorite.RecipeKey);
                }
            }
        }

        private async Task LoadRecipesAsync()
        {
            RecipesLoadResult result = await _viewModel.LoadRecipesAsync(_viewModel.GetDefaultFilter());
            _allRecipes.Clear();

            if (!result.Success)
            {
                _lastLoadError = result.ErrorMessage;
                ApplySearchAndSort();
                return;
            }

            _lastLoadError = string.Empty;
            _allRecipes.AddRange(result.Recipes);
            RecipeCardMapper.ApplyFavoriteState(_allRecipes, _favoriteKeys);
            ApplySearchAndSort();
        }

        private void ApplySearchAndSort()
        {
            if (!_isUiReady ||
                SearchEntry is null ||
                FilterCostSlider is null ||
                FilterTimeSlider is null ||
                FilterProteinSlider is null ||
                FilterFatsSlider is null ||
                FilterCarbsSlider is null ||
                FilterFiberSlider is null ||
                FilterSatietySlider is null ||
                RecipesCollectionView is null ||
                FeedEmptyLabel is null)
            {
                return;
            }

            string query = SearchEntry.Text?.Trim() ?? string.Empty;
            int maxCost = (int)Math.Round(FilterCostSlider.Value);
            int maxCookingTime = (int)Math.Round(FilterTimeSlider.Value);

            int minProteins = (int)Math.Round(FilterProteinSlider.Value);
            int maxFats = (int)Math.Round(FilterFatsSlider.Value);
            int maxCarbs = (int)Math.Round(FilterCarbsSlider.Value);
            int minFiber = (int)Math.Round(FilterFiberSlider.Value);
            int minSatiety = (int)Math.Round(FilterSatietySlider.Value);

            IReadOnlyList<string> includeTerms = SplitFilterTerms(_includeIngredientFilter);
            IReadOnlyList<string> excludeTerms = SplitFilterTerms(_excludeIngredientFilter);
            IReadOnlyList<string> vitaminsTerms = SplitFilterTerms(_vitaminsFilter);
            IReadOnlyList<string> macroTerms = SplitFilterTerms(_macroElementsFilter);
            IReadOnlyList<string> microTerms = SplitFilterTerms(_microElementsFilter);

            IEnumerable<RecipeCard> queryResult = _allRecipes;

            if (!string.IsNullOrWhiteSpace(query))
            {
                queryResult = queryResult.Where(recipe =>
                    recipe.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    recipe.AuthorName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    recipe.Ingredients.Any(item => item.Contains(query, StringComparison.OrdinalIgnoreCase)));
            }

            if (!string.IsNullOrWhiteSpace(_selectedMealType))
            {
                queryResult = queryResult.Where(recipe =>
                    recipe.MealType.Contains(_selectedMealType, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(_selectedDishType))
            {
                queryResult = queryResult.Where(recipe =>
                    IsMatchingDishType(recipe, _selectedDishType));
            }

            queryResult = queryResult.Where(recipe =>
                recipe.Price <= 0 ||
                recipe.Price <= maxCost);

            queryResult = queryResult.Where(recipe =>
                recipe.CookingTimeMinutes <= 0 ||
                recipe.CookingTimeMinutes <= maxCookingTime);

            queryResult = queryResult.Where(recipe =>
                recipe.Portions <= 0 ||
                recipe.Portions >= _minPortionsFilter);

            queryResult = queryResult.Where(recipe =>
                recipe.Proteins <= 0 ||
                recipe.Proteins >= minProteins);

            queryResult = queryResult.Where(recipe =>
                recipe.Fats <= 0 ||
                recipe.Fats <= maxFats);

            queryResult = queryResult.Where(recipe =>
                recipe.Carbs <= 0 ||
                recipe.Carbs <= maxCarbs);

            queryResult = queryResult.Where(recipe =>
                recipe.Fiber <= 0 ||
                recipe.Fiber >= minFiber);

            queryResult = queryResult.Where(recipe =>
                recipe.SatietyIndex <= 0 ||
                recipe.SatietyIndex >= minSatiety);

            if (!IsAnyWorkout(_workoutFilter))
            {
                queryResult = queryResult.Where(recipe => IsWorkoutMatch(recipe.Workout, _workoutFilter));
            }

            if (includeTerms.Count > 0)
            {
                queryResult = queryResult.Where(recipe =>
                    includeTerms.All(term => RecipeContainsIngredientTerm(recipe, term)));
            }

            if (excludeTerms.Count > 0)
            {
                queryResult = queryResult.Where(recipe =>
                    excludeTerms.All(term => !RecipeContainsIngredientTerm(recipe, term)));
            }

            if (macroTerms.Count > 0)
            {
                queryResult = queryResult.Where(recipe =>
                    macroTerms.All(term => ContainsText(recipe.MacroElements, term)));
            }

            if (vitaminsTerms.Count > 0)
            {
                queryResult = queryResult.Where(recipe =>
                    vitaminsTerms.All(term => ContainsText(recipe.Vitamins, term)));
            }

            if (microTerms.Count > 0)
            {
                queryResult = queryResult.Where(recipe =>
                    microTerms.All(term => ContainsText(recipe.MicroElements, term)));
            }

            queryResult = _sortMode switch
            {
                RecipeSortMode.Newest => queryResult.OrderByDescending(recipe => recipe.CreatedAt),
                RecipeSortMode.FastCooking => queryResult.OrderBy(recipe => recipe.CookingTimeMinutes),
                RecipeSortMode.LowCalories => queryResult.OrderBy(recipe => recipe.Calories),
                RecipeSortMode.HighProtein => queryResult.OrderByDescending(recipe => recipe.Proteins),
                _ => queryResult
                    .OrderByDescending(recipe => recipe.Views)
                    .ThenByDescending(recipe => recipe.CreatedAt)
            };

            List<RecipeCard> display = queryResult.ToList();
            RecipesCollectionView.ItemsSource = null;
            RecipesCollectionView.ItemsSource = display;
            UpdateResponsiveLayout(display.Count);

            if (display.Count == 0)
            {
                FeedEmptyLabel.Text = string.IsNullOrWhiteSpace(SearchEntry.Text)
                    ? "Сгенерируйте рецепт во вкладке «Генерация» или проверьте подключение к серверу."
                    : "Ничего не найдено по выбранным фильтрам.";

                if (!string.IsNullOrWhiteSpace(_lastLoadError) && string.IsNullOrWhiteSpace(SearchEntry.Text))
                {
                    FeedEmptyLabel.Text = _lastLoadError;
                }
            }
            else
            {
                FeedEmptyLabel.Text = "Ничего не найдено по выбранным фильтрам.";
            }
        }

        private async Task OpenRecipeAsync(RecipeCard? recipe)
        {
            if (recipe is null)
            {
                return;
            }

            await Navigation.PushAsync(new RecipeDetailsPage(recipe));
        }

        private async Task ToggleFavoriteAsync(RecipeCard? recipe)
        {
            if (recipe is null)
            {
                return;
            }

            if (AppSession.CurrentUserId <= 0)
            {
                await DisplayAlertAsync("Нужен вход", "Чтобы добавлять в избранное, сначала войдите в аккаунт.", "ОК");
                return;
            }

            ToggleFavoriteRequest request = new()
            {
                UserId = AppSession.CurrentUserId,
                Recipe = RecipeCardMapper.ToGeneratedRecipe(recipe)
            };

            ApiResult<ToggleFavoriteResponse> result = await _apiService.ToggleFavoriteAsync(request);
            if (!result.Success || result.Data is null)
            {
                await DisplayAlertAsync("Ошибка", result.ErrorMessage, "ОК");
                return;
            }

            if (result.Data.IsFavorite)
            {
                string key = result.Data.Favorite?.RecipeKey ?? recipe.RecipeKey;
                if (!string.IsNullOrWhiteSpace(key))
                {
                    _favoriteKeys.Add(key);
                    recipe.RecipeKey = key;
                }
            }
            else if (!string.IsNullOrWhiteSpace(recipe.RecipeKey))
            {
                _favoriteKeys.Remove(recipe.RecipeKey);
            }

            recipe.IsFavorite = result.Data.IsFavorite;
            ApplySearchAndSort();
        }

        private void OnSearchTextChanged(object? sender, TextChangedEventArgs e)
        {
            if (!_isUiReady)
            {
                return;
            }

            ApplySearchAndSort();
        }

        private void OnSortClicked(object? sender, EventArgs e)
        {
            IncludeIngredientFilterEntry.Text = _includeIngredientFilter;
            ExcludeIngredientFilterEntry.Text = _excludeIngredientFilter;
            FilterVitaminsEntry.Text = _vitaminsFilter;
            FilterMacroElementsEntry.Text = _macroElementsFilter;
            FilterMicroElementsEntry.Text = _microElementsFilter;
            SetWorkoutPickerValue(_workoutFilter);
            FiltersOverlay.IsVisible = true;
        }

        private void OnCloseFiltersClicked(object? sender, EventArgs e)
        {
            FiltersOverlay.IsVisible = false;
        }

        private void OnApplyFiltersClicked(object? sender, EventArgs e)
        {
            _includeIngredientFilter = (IncludeIngredientFilterEntry.Text ?? string.Empty).Trim();
            _excludeIngredientFilter = (ExcludeIngredientFilterEntry.Text ?? string.Empty).Trim();
            _vitaminsFilter = (FilterVitaminsEntry.Text ?? string.Empty).Trim();
            _macroElementsFilter = (FilterMacroElementsEntry.Text ?? string.Empty).Trim();
            _microElementsFilter = (FilterMicroElementsEntry.Text ?? string.Empty).Trim();
            _workoutFilter = FilterWorkoutPicker.SelectedItem?.ToString() ?? AnyWorkoutValue;

            FiltersOverlay.IsVisible = false;
            ApplySearchAndSort();
        }

        private void OnResetFiltersClicked(object? sender, EventArgs e)
        {
            _selectedMealType = string.Empty;
            _selectedDishType = string.Empty;

            _includeIngredientFilter = string.Empty;
            _excludeIngredientFilter = string.Empty;
            _vitaminsFilter = string.Empty;
            _macroElementsFilter = string.Empty;
            _microElementsFilter = string.Empty;
            _workoutFilter = AnyWorkoutValue;
            _minPortionsFilter = 1;

            IncludeIngredientFilterEntry.Text = string.Empty;
            ExcludeIngredientFilterEntry.Text = string.Empty;
            FilterVitaminsEntry.Text = string.Empty;
            FilterMacroElementsEntry.Text = string.Empty;
            FilterMicroElementsEntry.Text = string.Empty;

            FilterCostSlider.Value = FilterCostSlider.Maximum;
            FilterTimeSlider.Value = FilterTimeSlider.Maximum;

            FilterProteinSlider.Value = FilterProteinSlider.Minimum;
            FilterFatsSlider.Value = FilterFatsSlider.Maximum;
            FilterCarbsSlider.Value = FilterCarbsSlider.Maximum;
            FilterFiberSlider.Value = FilterFiberSlider.Minimum;
            FilterSatietySlider.Value = FilterSatietySlider.Minimum;
            SetWorkoutPickerValue(AnyWorkoutValue);

            SetFilterTab(isBasicTab: true);
            RenderMealTypeFilterChips();
            RenderDishTypeFilterChips();
            RenderQuickDishTypeChips();
            UpdateFilterCostLabel();
            UpdateFilterTimeLabel();
            UpdateFilterServingsLabel();
            UpdateExtraFilterLabels();
            ApplySearchAndSort();
        }

        private void OnFilterBasicTabClicked(object? sender, EventArgs e)
        {
            SetFilterTab(isBasicTab: true);
        }

        private void OnFilterExtraTabClicked(object? sender, EventArgs e)
        {
            SetFilterTab(isBasicTab: false);
        }

        private void SetFilterTab(bool isBasicTab)
        {
            BasicFiltersSection.IsVisible = isBasicTab;
            ExtraFiltersSection.IsVisible = !isBasicTab;

            ApplyTabButtonStyle(FilterBasicTabButton, isBasicTab);
            ApplyTabButtonStyle(FilterExtraTabButton, !isBasicTab);
        }

        private static void ApplyTabButtonStyle(Button button, bool isActive)
        {
            button.BackgroundColor = isActive ? Color.FromArgb("#78A95A") : Colors.White;
            button.BorderColor = isActive ? Color.FromArgb("#6C9D50") : Color.FromArgb("#E7E7E2");
            button.TextColor = isActive ? Colors.White : Color.FromArgb("#585858");
        }

        private void OnFilterCostSliderChanged(object? sender, ValueChangedEventArgs e)
        {
            if (!_isUiReady)
            {
                return;
            }

            UpdateFilterCostLabel();
            ApplySearchAndSort();
        }

        private void OnFilterTimeSliderChanged(object? sender, ValueChangedEventArgs e)
        {
            if (!_isUiReady)
            {
                return;
            }

            UpdateFilterTimeLabel();
            ApplySearchAndSort();
        }

        private void OnExtraSliderChanged(object? sender, ValueChangedEventArgs e)
        {
            if (!_isUiReady)
            {
                return;
            }

            UpdateExtraFilterLabels();
            ApplySearchAndSort();
        }

        private void OnFilterWorkoutPickerChanged(object? sender, EventArgs e)
        {
            if (!_isUiReady)
            {
                return;
            }

            _workoutFilter = FilterWorkoutPicker.SelectedItem?.ToString() ?? AnyWorkoutValue;
            ApplySearchAndSort();
        }

        private void OnExtraTextFilterChanged(object? sender, TextChangedEventArgs e)
        {
            if (!_isUiReady)
            {
                return;
            }

            _vitaminsFilter = (FilterVitaminsEntry.Text ?? string.Empty).Trim();
            _macroElementsFilter = (FilterMacroElementsEntry.Text ?? string.Empty).Trim();
            _microElementsFilter = (FilterMicroElementsEntry.Text ?? string.Empty).Trim();
            ApplySearchAndSort();
        }

        private void UpdateFilterCostLabel()
        {
            if (FilterCostSlider is null || FilterCostLabel is null || FilterCostValueLabel is null)
            {
                return;
            }

            int cost = (int)Math.Round(FilterCostSlider.Value);
            int minCost = Math.Max(1, (int)Math.Round(FilterCostSlider.Minimum));
            FilterCostLabel.Text = "Стоимость";
            FilterCostValueLabel.Text = cost <= minCost ? $"от {minCost} ₽" : $"до {cost} ₽";
        }

        private void UpdateFilterTimeLabel()
        {
            if (FilterTimeSlider is null || FilterTimeLabel is null || FilterTimeValueLabel is null)
            {
                return;
            }

            int time = (int)Math.Round(FilterTimeSlider.Value);
            int minTime = Math.Max(1, (int)Math.Round(FilterTimeSlider.Minimum));
            FilterTimeLabel.Text = "Время приготовления";
            FilterTimeValueLabel.Text = time <= minTime ? $"от {minTime} мин" : $"до {time} мин";
        }

        private void UpdateExtraFilterLabels()
        {
            if (FilterProteinSlider is null ||
                FilterFatsSlider is null ||
                FilterCarbsSlider is null ||
                FilterFiberSlider is null ||
                FilterSatietySlider is null ||
                FilterProteinLabel is null ||
                FilterFatsLabel is null ||
                FilterCarbsLabel is null ||
                FilterFiberLabel is null ||
                FilterSatietyLabel is null ||
                FilterSatietyValueLabel is null)
            {
                return;
            }

            int minProteins = (int)Math.Round(FilterProteinSlider.Value);
            int maxFats = (int)Math.Round(FilterFatsSlider.Value);
            int maxCarbs = (int)Math.Round(FilterCarbsSlider.Value);
            int minFiber = (int)Math.Round(FilterFiberSlider.Value);
            int minSatiety = (int)Math.Round(FilterSatietySlider.Value);

            FilterProteinLabel.Text = $"Белки: от {minProteins} г";
            FilterFatsLabel.Text = $"Жиры: до {maxFats} г";
            FilterCarbsLabel.Text = $"Углеводы: до {maxCarbs} г";
            FilterFiberLabel.Text = $"Клетчатка: от {minFiber} г";
            FilterSatietyLabel.Text = $"Индекс насыщения: от {minSatiety}";
            FilterSatietyValueLabel.Text = $"от {minSatiety}";
        }

        private void OnFilterServingsMinusClicked(object? sender, EventArgs e)
        {
            _minPortionsFilter = Math.Max(1, _minPortionsFilter - 1);
            UpdateFilterServingsLabel();
            ApplySearchAndSort();
        }

        private void OnFilterServingsPlusClicked(object? sender, EventArgs e)
        {
            _minPortionsFilter = Math.Min(20, _minPortionsFilter + 1);
            UpdateFilterServingsLabel();
            ApplySearchAndSort();
        }

        private void UpdateFilterServingsLabel()
        {
            FilterServingsValueLabel.Text = _minPortionsFilter.ToString();
            FilterServingsLabel.Text = $"Количество порций: {_minPortionsFilter}";
        }

        private void RenderMealTypeFilterChips()
        {
            MealTypeFiltersContainer.Children.Clear();
            foreach (string value in _mealTypes)
            {
                bool isSelected = value.Equals(_selectedMealType, StringComparison.OrdinalIgnoreCase);
                Button chip = BuildFilterChip(value, isSelected, OnMealTypeFilterClicked);
                MealTypeFiltersContainer.Children.Add(chip);
            }
        }

        private void RenderDishTypeFilterChips()
        {
            DishTypeFiltersContainer.Children.Clear();
            foreach (string value in _dishTypes)
            {
                bool isSelected = value.Equals(_selectedDishType, StringComparison.OrdinalIgnoreCase);
                Button chip = BuildFilterChip(value, isSelected, OnDishTypeFilterClicked);
                DishTypeFiltersContainer.Children.Add(chip);
            }
        }

        private void RenderQuickDishTypeChips()
        {
            QuickDishTypeGrid.Children.Clear();
            for (int index = 0; index < _quickDishTypeFilters.Length; index++)
            {
                (string label, string dishType) = _quickDishTypeFilters[index];
                bool isSelected = dishType.Equals(_selectedDishType, StringComparison.OrdinalIgnoreCase);
                Button chip = BuildQuickDishTypeChip(label, dishType, isSelected);
                Grid.SetRow(chip, 0);
                Grid.SetColumn(chip, index);
                QuickDishTypeGrid.Children.Add(chip);
            }
        }

        private static Button BuildFilterChip(string value, bool isSelected, EventHandler onClicked)
        {
            Color bg = isSelected ? Color.FromArgb("#DDEBCF") : Colors.White;
            Color text = isSelected ? Color.FromArgb("#4F7B46") : Color.FromArgb("#5F5F5A");
            Color stroke = isSelected ? Color.FromArgb("#BFD7AB") : Color.FromArgb("#E7E7E2");

            Button chip = new()
            {
                Text = value,
                FontSize = 13,
                Margin = new Thickness(0, 0, 8, 8),
                HeightRequest = 36,
                CornerRadius = 18,
                BackgroundColor = bg,
                BorderColor = stroke,
                BorderWidth = 1,
                TextColor = text,
                Padding = new Thickness(12, 0)
            };

            chip.CommandParameter = value;
            chip.Clicked += onClicked;
            return chip;
        }

        private Button BuildQuickDishTypeChip(string label, string dishType, bool isSelected)
        {
            Button chip = new()
            {
                Text = label,
                FontSize = 32,
                WidthRequest = 78,
                HeightRequest = 78,
                CornerRadius = 39,
                Padding = 0,
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center,
                BackgroundColor = isSelected ? Color.FromArgb("#E5F2D7") : Color.FromArgb("#FFFFFF"),
                BorderColor = isSelected ? Color.FromArgb("#8AB569") : Color.FromArgb("#D5DBD0"),
                BorderWidth = 2.2,
                TextColor = isSelected ? Color.FromArgb("#4F7B46") : Color.FromArgb("#4B5450")
            };

            chip.Shadow = new Shadow
            {
                Brush = Color.FromArgb("#18000000"),
                Offset = new Point(0, 2),
                Radius = 6,
                Opacity = 1
            };

            chip.CommandParameter = dishType;
            chip.Clicked += OnQuickDishTypeClicked;
            return chip;
        }

        private void OnQuickDishTypeClicked(object? sender, EventArgs e)
        {
            if (sender is not Button button)
            {
                return;
            }

            if (button.CommandParameter is not string dishType)
            {
                return;
            }

            _selectedDishType = _selectedDishType.Equals(dishType, StringComparison.OrdinalIgnoreCase)
                ? string.Empty
                : dishType;

            RenderDishTypeFilterChips();
            RenderQuickDishTypeChips();
            ApplySearchAndSort();
        }

        private void OnMealTypeFilterClicked(object? sender, EventArgs e)
        {
            if (sender is not Button button || button.CommandParameter is not string value)
            {
                return;
            }

            _selectedMealType = _selectedMealType.Equals(value, StringComparison.OrdinalIgnoreCase)
                ? string.Empty
                : value;

            RenderMealTypeFilterChips();
            ApplySearchAndSort();
        }

        private void OnDishTypeFilterClicked(object? sender, EventArgs e)
        {
            if (sender is not Button button || button.CommandParameter is not string value)
            {
                return;
            }

            _selectedDishType = _selectedDishType.Equals(value, StringComparison.OrdinalIgnoreCase)
                ? string.Empty
                : value;

            RenderDishTypeFilterChips();
            RenderQuickDishTypeChips();
            ApplySearchAndSort();
        }

        private async void OnRefreshRequested(object? sender, EventArgs e)
        {
            await RefreshDataAsync(showOverlay: false);
        }

        protected override void OnSizeAllocated(double width, double height)
        {
            base.OnSizeAllocated(width, height);
            try
            {
                UpdateResponsiveLayout();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"RecipesPage OnSizeAllocated failed: {ex}");
            }
        }

        private void UpdateResponsiveLayout(int? itemCount = null)
        {
            double width = Width;
            bool isNarrow = width > 0 && width < 430;
            int count = itemCount ?? (_allRecipes.Count > 0 ? _allRecipes.Count : 0);

            RecipesGridLayout.Span = (isNarrow || count == 0) ? 1 : 2;
            PopularTitleLabel.FontSize = isNarrow ? 22 : 32;
            PopularTitleLabel.MaxLines = isNarrow ? 2 : 1;
        }

        private static bool IsMatchingDishType(RecipeCard recipe, string dishType)
        {
            if (string.IsNullOrWhiteSpace(dishType))
            {
                return true;
            }

            if (ContainsText(recipe.MacroElements, dishType) || ContainsText(recipe.MicroElements, dishType))
            {
                return true;
            }

            string text = $"{recipe.Title} {recipe.Description} {recipe.MealType} {recipe.MacroElements} {recipe.MicroElements} {string.Join(' ', recipe.Ingredients)}"
                .ToLowerInvariant();

            return dishType switch
            {
                "Первые блюда" => ContainsAny(text, "суп", "борщ", "щи", "уха", "бульон", "рамен"),
                "Вторые блюда" => ContainsAny(text, "котлет", "паста", "куриц", "мяс", "рыб", "рагу", "плов", "стейк"),
                "Салаты" => ContainsAny(text, "салат", "цезарь", "оливье", "винегрет", "табуле"),
                "Закуски" => ContainsAny(text, "закуск", "брускет", "канапе", "намазк", "снэк", "бутерброд"),
                "Выпечка" => ContainsAny(text, "выпеч", "пирог", "булоч", "кекс", "печенье", "хлеб", "лаваш"),
                "Напиток" => ContainsAny(text, "напит", "смузи", "коктейл", "чай", "коф", "лимонад", "морс", "компот", "сок"),
                "Десерты" => ContainsAny(text, "десерт", "мусс", "чизкейк", "торт", "пудинг", "запеканк", "морожен"),
                "Гарнир" => ContainsAny(text, "гарнир", "рис", "греч", "картоф", "булгур", "кус-кус", "пюре"),
                _ => true
            };
        }

        private static bool ContainsAny(string source, params string[] needles)
        {
            return needles.Any(needle => source.Contains(needle, StringComparison.OrdinalIgnoreCase));
        }

        private static bool RecipeContainsIngredientTerm(RecipeCard recipe, string term)
        {
            return ContainsText(recipe.Title, term) ||
                   ContainsText(recipe.Description, term) ||
                   recipe.Ingredients.Any(item => ContainsText(item, term));
        }

        private static bool ContainsText(string source, string term)
        {
            return !string.IsNullOrWhiteSpace(source) &&
                   source.Contains(term, StringComparison.OrdinalIgnoreCase);
        }

        private static IReadOnlyList<string> SplitFilterTerms(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return Array.Empty<string>();
            }

            return raw
                .Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(term => !string.IsNullOrWhiteSpace(term))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static bool IsAnyWorkout(string value)
        {
            return string.IsNullOrWhiteSpace(value) ||
                   value.Equals("Любой", StringComparison.OrdinalIgnoreCase) ||
                   value.Equals("Любая", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsWorkoutMatch(string recipeWorkout, string expectedWorkout)
        {
            if (IsAnyWorkout(expectedWorkout))
            {
                return true;
            }

            string expected = expectedWorkout.Trim();
            string actual = recipeWorkout?.Trim() ?? string.Empty;

            if (expected.Equals("Без тренировки", StringComparison.OrdinalIgnoreCase))
            {
                return string.IsNullOrWhiteSpace(actual) ||
                       actual.Equals("Без тренировки", StringComparison.OrdinalIgnoreCase) ||
                       actual.Equals("Нет", StringComparison.OrdinalIgnoreCase);
            }

            return actual.Contains(expected, StringComparison.OrdinalIgnoreCase);
        }

        private enum RecipeSortMode
        {
            Popular,
            Newest,
            FastCooking,
            LowCalories,
            HighProtein
        }
    }
}
