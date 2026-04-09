using AppFood.Factories;
using AppFood.Services;
using AppFood.ViewModels;
using Microsoft.Maui.Controls.Shapes;

namespace AppFood.Views
{
    public partial class GenerationPage : ContentPage
    {
        private readonly GenerationViewModel _viewModel =
            new(new ApiService(), new RecipeGenerationRequestFactory());

        private readonly string[] _mealTypes = { "Завтрак", "Обед", "Ужин", "Полдник", "Перекус" };
        private readonly string[] _dishTypes =
        {
            "Первые блюда", "Вторые блюда", "Салаты", "Закуски", "Выпечка", "Напиток", "Десерты", "Гарнир"
        };

        private readonly HashSet<string> _selectedMealTypes = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _selectedDishTypes = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _includedIngredients = new();
        private readonly List<string> _excludedIngredients = new();

        private int _servings = 2;
        private bool _loadingAnimationActive;

        public GenerationPage()
        {
            InitializeComponent();
            Opacity = 0;

            WorkoutPicker.ItemsSource = _viewModel.WorkoutTypes.ToList();
            WorkoutPicker.SelectedIndex = 0;
            _viewModel.LoadState();

            RenderMealTypeChips();
            RenderDishTypeChips();
            RenderIncludedIngredients();
            RenderExcludedIngredients();

            UpdateCostLabel();
            UpdateTimeLabels();
            UpdateMacroLabels();
            UpdateSatietyLabel();
            UpdateServings();

            SetActiveTab(isBasicTab: true);
        }

        protected override async void OnAppearing()
        {
            base.OnAppearing();
            try
            {
                await MotionSystem.RevealAsync(this, MotionSystem.Standard);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"GenerationPage animation failed: {ex}");
            }
        }

        private void SetActiveTab(bool isBasicTab)
        {
            BasicSection.IsVisible = isBasicTab;
            MacroSection.IsVisible = !isBasicTab;

            if (isBasicTab)
            {
                BasicTabButton.BackgroundColor = Color.FromArgb("#78A95A");
                BasicTabButton.TextColor = Colors.White;
                BasicTabButton.BorderColor = Color.FromArgb("#6C9D50");

                MacroTabButton.BackgroundColor = Colors.White;
                MacroTabButton.TextColor = Color.FromArgb("#585858");
                MacroTabButton.BorderColor = Color.FromArgb("#E7E7E2");
            }
            else
            {
                MacroTabButton.BackgroundColor = Color.FromArgb("#78A95A");
                MacroTabButton.TextColor = Colors.White;
                MacroTabButton.BorderColor = Color.FromArgb("#6C9D50");

                BasicTabButton.BackgroundColor = Colors.White;
                BasicTabButton.TextColor = Color.FromArgb("#585858");
                BasicTabButton.BorderColor = Color.FromArgb("#E7E7E2");
            }
        }

        private void RenderMealTypeChips()
        {
            MealTypeChipsContainer.Children.Clear();
            foreach (string value in _mealTypes)
            {
                bool isSelected = _selectedMealTypes.Contains(value);
                Button chip = BuildChip(value, isSelected, OnMealTypeChipClicked);
                MealTypeChipsContainer.Children.Add(chip);
            }
        }

        private void RenderDishTypeChips()
        {
            DishTypeChipsContainer.Children.Clear();
            foreach (string value in _dishTypes)
            {
                bool isSelected = _selectedDishTypes.Contains(value);
                Button chip = BuildChip(value, isSelected, OnDishTypeChipClicked);
                DishTypeChipsContainer.Children.Add(chip);
            }
        }

        private static Button BuildChip(string value, bool isSelected, EventHandler onClicked)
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

        private void RenderIncludedIngredients()
        {
            RenderIngredientChips(IncludedIngredientsContainer, _includedIngredients, removeHandler: OnRemoveIncludeIngredientClicked);
        }

        private void RenderExcludedIngredients()
        {
            RenderIngredientChips(ExcludedIngredientsContainer, _excludedIngredients, removeHandler: OnRemoveExcludeIngredientClicked);
        }

        private static void RenderIngredientChips(FlexLayout container, List<string> values, EventHandler removeHandler)
        {
            container.Children.Clear();
            if (values.Count == 0)
            {
                container.Children.Add(new Label
                {
                    Text = "Список пока пуст",
                    TextColor = Color.FromArgb("#838782"),
                    FontSize = 13,
                    Margin = new Thickness(0, 2, 0, 8)
                });
                return;
            }

            foreach (string value in values)
            {
                Border chip = new()
                {
                    Padding = new Thickness(12, 6),
                    Margin = new Thickness(0, 0, 8, 8),
                    Stroke = Color.FromArgb("#DCE2D5"),
                    StrokeThickness = 1,
                    StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(14) },
                    BackgroundColor = Colors.White
                };

                Button removeButton = new()
                {
                    Text = "×",
                    WidthRequest = 22,
                    HeightRequest = 22,
                    Padding = 0,
                    FontSize = 14,
                    CornerRadius = 11,
                    BackgroundColor = Color.FromArgb("#F3F4F0"),
                    BorderColor = Color.FromArgb("#E3E5DF"),
                    BorderWidth = 1,
                    TextColor = Color.FromArgb("#7A807B")
                };
                removeButton.CommandParameter = value;
                removeButton.Clicked += removeHandler;

                chip.Content = new HorizontalStackLayout
                {
                    Spacing = 8,
                    Children =
                    {
                        new Label
                        {
                            Text = value,
                            FontSize = 13,
                            TextColor = Color.FromArgb("#4A504B"),
                            VerticalOptions = LayoutOptions.Center
                        },
                        removeButton
                    }
                };

                container.Children.Add(chip);
            }
        }

        private async void OnBackClicked(object? sender, EventArgs e)
        {
            if (Navigation.NavigationStack.Count > 1)
            {
                await Navigation.PopAsync();
                return;
            }

            await Shell.Current.GoToAsync("//RecipesPage");
        }

        private void OnBasicTabClicked(object? sender, EventArgs e)
        {
            SetActiveTab(isBasicTab: true);
        }

        private void OnMacroTabClicked(object? sender, EventArgs e)
        {
            SetActiveTab(isBasicTab: false);
        }

        private void OnMealTypeChipClicked(object? sender, EventArgs e)
        {
            if (sender is not Button button || button.CommandParameter is not string value)
            {
                return;
            }

            if (_selectedMealTypes.Contains(value))
            {
                _selectedMealTypes.Remove(value);
            }
            else
            {
                _selectedMealTypes.Add(value);
            }

            RenderMealTypeChips();
        }

        private void OnDishTypeChipClicked(object? sender, EventArgs e)
        {
            if (sender is not Button button || button.CommandParameter is not string value)
            {
                return;
            }

            if (_selectedDishTypes.Contains(value))
            {
                _selectedDishTypes.Remove(value);
            }
            else
            {
                _selectedDishTypes.Add(value);
            }

            RenderDishTypeChips();
        }

        private void OnCostSliderChanged(object? sender, ValueChangedEventArgs e)
        {
            UpdateCostLabel();
        }

        private void OnBasicTimeSliderChanged(object? sender, ValueChangedEventArgs e)
        {
            UpdateTimeLabels();
        }

        private void OnAddIngredientClicked(object? sender, EventArgs e)
        {
            string value = (AddIngredientEntry.Text ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            if (_includedIngredients.Any(item => item.Equals(value, StringComparison.OrdinalIgnoreCase)))
            {
                AddIngredientEntry.Text = string.Empty;
                return;
            }

            _includedIngredients.Add(value);
            AddIngredientEntry.Text = string.Empty;
            RenderIncludedIngredients();
        }

        private void OnExcludeIngredientClicked(object? sender, EventArgs e)
        {
            string value = (ExcludeIngredientEntry.Text ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            if (_excludedIngredients.Any(item => item.Equals(value, StringComparison.OrdinalIgnoreCase)))
            {
                ExcludeIngredientEntry.Text = string.Empty;
                return;
            }

            _excludedIngredients.Add(value);
            ExcludeIngredientEntry.Text = string.Empty;
            RenderExcludedIngredients();
        }

        private void OnRemoveIncludeIngredientClicked(object? sender, EventArgs e)
        {
            if (sender is not Button button || button.CommandParameter is not string value)
            {
                return;
            }

            _includedIngredients.RemoveAll(item => item.Equals(value, StringComparison.OrdinalIgnoreCase));
            RenderIncludedIngredients();
        }

        private void OnRemoveExcludeIngredientClicked(object? sender, EventArgs e)
        {
            if (sender is not Button button || button.CommandParameter is not string value)
            {
                return;
            }

            _excludedIngredients.RemoveAll(item => item.Equals(value, StringComparison.OrdinalIgnoreCase));
            RenderExcludedIngredients();
        }

        private void OnServingsMinusClicked(object? sender, EventArgs e)
        {
            _servings = Math.Max(1, _servings - 1);
            UpdateServings();
        }

        private void OnServingsPlusClicked(object? sender, EventArgs e)
        {
            _servings = Math.Min(20, _servings + 1);
            UpdateServings();
        }

        private void OnMacroSliderChanged(object? sender, ValueChangedEventArgs e)
        {
            UpdateMacroLabels();
        }

        private void OnSatietySliderChanged(object? sender, ValueChangedEventArgs e)
        {
            SatietyEntry.Text = ((int)SatietySlider.Value).ToString();
            UpdateSatietyLabel();
        }

        private void OnSatietyEntryCompleted(object? sender, EventArgs e)
        {
            if (!int.TryParse(SatietyEntry.Text, out int value))
            {
                value = 72;
            }

            value = Math.Clamp(value, (int)SatietySlider.Minimum, (int)SatietySlider.Maximum);
            SatietySlider.Value = value;
            SatietyEntry.Text = value.ToString();
            UpdateSatietyLabel();
        }

        private void UpdateCostLabel()
        {
            int cost = (int)Math.Round(CostSlider.Value);
            int minCost = Math.Max(1, (int)Math.Round(CostSlider.Minimum));
            CostLabel.Text = "Стоимость";
            CostValueLabel.Text = cost <= minCost ? $"от {minCost} ₽" : $"{cost} ₽";
        }

        private void UpdateTimeLabels()
        {
            int time = (int)Math.Round(BasicTimeSlider.Value);
            int minTime = Math.Max(1, (int)Math.Round(BasicTimeSlider.Minimum));
            BasicTimeLabel.Text = "Время приготовления";
            BasicTimeValueLabel.Text = time <= minTime ? $"от {minTime} мин" : $"{time} мин";
        }

        private void UpdateMacroLabels()
        {
            ProteinsLabel.Text = $"Белки: {FormatSliderValue(ProteinsSlider.Value, ProteinsSlider.Minimum)} г";
            FatsLabel.Text = $"Жиры: {FormatSliderValue(FatsSlider.Value, FatsSlider.Minimum)} г";
            CarbsLabel.Text = $"Углеводы: {FormatSliderValue(CarbsSlider.Value, CarbsSlider.Minimum)} г";
            FiberLabel.Text = $"Клетчатка: {FormatSliderValue(FiberSlider.Value, FiberSlider.Minimum)} г";
        }

        private void UpdateSatietyLabel()
        {
            SatietyLabel.Text = $"Индекс насыщения: {(int)SatietySlider.Value}";
        }

        private void UpdateServings()
        {
            ServingsValueLabel.Text = _servings.ToString();
            ServingsLabel.Text = $"Количество порций: {_servings}";
        }

        private async void OnGenerateClicked(object? sender, EventArgs e)
        {
            _viewModel.LoadState();
            GenerationFormInput form = BuildFormInput();
            GenerationOperationResult result = await RunGenerationWithLoadingAsync(
                () => _viewModel.GenerateRecipeAsync(form));

            if (!result.Success || result.Recipe is null)
            {
                if (GenerationViewModel.IsAuthRequiredMessage(result.Message))
                {
                    bool shouldSignIn = await DisplayAlertAsync(
                        "Требуется вход",
                        "Сессия истекла. Войдите в аккаунт снова, чтобы продолжить генерацию.",
                        "Войти",
                        "Отмена");

                    if (shouldSignIn)
                    {
                        App.SetRootPage(new NavigationPage(new SignInPage()));
                    }

                    return;
                }

                if (GenerationViewModel.IsHealthRestrictionMessage(result.Message))
                {
                    bool shouldAdapt = await DisplayAlertAsync(
                        "Ограничение по здоровью",
                        $"{result.Message}\n\nНе желаете адаптировать рецепт под ваши ограничения?",
                        "Да",
                        "Нет");

                    if (!shouldAdapt)
                    {
                        return;
                    }

                    GenerationOperationResult adaptedResult = await RunGenerationWithLoadingAsync(
                        () => _viewModel.GenerateAdaptiveRecipeAsync(form));

                    if (!adaptedResult.Success || adaptedResult.Recipe is null)
                    {
                        await DisplayAlertAsync("Ошибка генерации", adaptedResult.Message, "ОК");
                        return;
                    }

                    await Navigation.PushAsync(new RecipeDetailsPage(adaptedResult.Recipe));
                    return;
                }

                await DisplayAlertAsync("Ошибка генерации", result.Message, "ОК");
                return;
            }

            await Navigation.PushAsync(new RecipeDetailsPage(result.Recipe));
        }

        private async Task<GenerationOperationResult> RunGenerationWithLoadingAsync(
            Func<Task<GenerationOperationResult>> generationAction)
        {
            await ShowLoadingAsync();
            try
            {
                return await generationAction();
            }
            finally
            {
                await HideLoadingAsync();
            }
        }

        private GenerationFormInput BuildFormInput()
        {
            int proteins = (int)Math.Round(ProteinsSlider.Value);
            int fats = (int)Math.Round(FatsSlider.Value);
            int carbs = (int)Math.Round(CarbsSlider.Value);
            int calories = Math.Clamp(proteins * 4 + fats * 9 + carbs * 4, 100, 2000);
            int cost = (int)Math.Round(CostSlider.Value);

            string mealType = _selectedMealTypes.Count == 0
                ? "Любой"
                : string.Join(", ", _selectedMealTypes.OrderBy(x => x));
            string include = string.Join(", ", _includedIngredients);
            string exclude = string.Join(", ", _excludedIngredients);

            string dishTypesMarker = _selectedDishTypes.Count == 0
                ? string.Empty
                : string.Join(", ", _selectedDishTypes);

            string macroMarkerInput = (MacroElementsEntry.Text ?? string.Empty).Trim();
            string promptInstruction =
                "Объясняй каждый шаг подробно: что делаем, зачем это нужно, как понять готовность, типичные ошибки и советы по подаче.";
            string macroMarker = string.Join(", ", new[] { macroMarkerInput, dishTypesMarker, $"Бюджет {cost} ₽" }
                .Where(part => !string.IsNullOrWhiteSpace(part)));
            string microMarker = (MicroElementsEntry.Text ?? string.Empty).Trim();
            string vitamins = (VitaminsEntry.Text ?? string.Empty).Trim();

            return new GenerationFormInput
            {
                DishName = string.IsNullOrWhiteSpace(DishNameEntry.Text)
                    ? "Домашний рецепт"
                    : DishNameEntry.Text.Trim(),
                MealType = mealType,
                DishTypes = _selectedDishTypes.ToList(),
                IncludeProducts = include,
                ExcludeProducts = exclude,
                CostBudget = cost,
                Calories = calories,
                Portions = _servings,
                Proteins = proteins,
                Fats = fats,
                Carbs = carbs,
                Fiber = (int)Math.Round(FiberSlider.Value),
                CookingTimeMinutes = (int)Math.Round(BasicTimeSlider.Value),
                WorkoutStage = WorkoutPicker.SelectedItem?.ToString() ?? "Без тренировки",
                Vitamins = vitamins,
                MacroMarker = macroMarker,
                MicroMarker = microMarker,
                PromptInstruction = promptInstruction,
                SatietyIndex = (int)Math.Round(SatietySlider.Value),
                FridgeMode = AppSession.FridgeUsageMode
            };
        }

        private static string FormatSliderValue(double value, double minimum)
        {
            int roundedValue = Math.Max(1, (int)Math.Round(value));
            int roundedMin = Math.Max(1, (int)Math.Round(minimum));
            return roundedValue <= roundedMin ? $"от {roundedMin}" : roundedValue.ToString();
        }

        private async Task ShowLoadingAsync()
        {
            LoadingOverlay.Opacity = 0;
            LoadingOverlay.IsVisible = true;
            await LoadingOverlay.FadeToAsync(1, MotionSystem.Standard, Easing.CubicInOut);
            StartLoadingPulse();
        }

        private async Task HideLoadingAsync()
        {
            _loadingAnimationActive = false;
            await LoadingOverlay.FadeToAsync(0, MotionSystem.Quick + 20, Easing.CubicOut);
            LoadingOverlay.IsVisible = false;
            LoadingFrame.Scale = 1;
        }

        private void StartLoadingPulse()
        {
            if (_loadingAnimationActive)
            {
                return;
            }

            _loadingAnimationActive = true;
            _ = Task.Run(async () =>
            {
                while (_loadingAnimationActive)
                {
                    await MainThread.InvokeOnMainThreadAsync(async () =>
                    {
                        await LoadingFrame.ScaleToAsync(1.035, 480, Easing.SinInOut);
                        await LoadingFrame.ScaleToAsync(1.0, 480, Easing.SinInOut);
                    });
                }
            });
        }
    }
}
