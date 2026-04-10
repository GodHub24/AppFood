using AppFood.Models;
using AppFood.Services;
using AppFood.ViewModels;
using System.Globalization;

namespace AppFood.Views
{
    public partial class CatalogPage : ContentPage
    {
        private readonly ApiService _apiService = new();
        private readonly FridgeViewModel _viewModel;

        private bool _hasLoaded;
        private bool _isLoading;
        private bool _isAddIngredientExpanded;
        private bool _isSubmittingNewIngredient;

        private string _selectedUnit = "шт.";
        private double _newIngredientQuantity = 1;
        private string _selectedFridgeMode = "Не применять";

        private string _lastLoadError = string.Empty;
        private int _filteredCount;

        public CatalogPage()
        {
            InitializeComponent();
            Opacity = 0;

            _viewModel = new FridgeViewModel(_apiService);
            _selectedFridgeMode = AppSession.FridgeUsageMode;
            UpdateAddFormUi();
            UpdateFridgeModeUi();
            UpdateProductsCount();
            UpdateStateViews();
        }

        protected override async void OnAppearing()
        {
            base.OnAppearing();
            try
            {
                if (!_hasLoaded)
                {
                    await LoadProductsAsync(showInitialSkeleton: true);
                }
            }
            catch (Exception ex)
            {
                _lastLoadError = "Не удалось загрузить холодильник. Проверьте интернет.";
                System.Diagnostics.Debug.WriteLine($"CatalogPage load failed: {ex}");
                UpdateStateViews();
            }

            try
            {
                await MotionSystem.RevealAsync(this, MotionSystem.Standard);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"CatalogPage animation failed: {ex}");
            }
        }

        private async Task LoadProductsAsync(bool showInitialSkeleton = false, bool isRefresh = false)
        {
            if (_isLoading)
            {
                return;
            }

            _isLoading = showInitialSkeleton || isRefresh;
            _lastLoadError = string.Empty;
            UpdateStateViews();

            FridgeLoadResult result = await _viewModel.FetchProductsAsync();
            _hasLoaded = true;

            if (!result.Success)
            {
                _lastLoadError = string.IsNullOrWhiteSpace(result.ErrorMessage)
                    ? "Не удалось загрузить продукты."
                    : result.ErrorMessage;
            }

            ApplySearch();

            _isLoading = false;
            ProductsRefreshView.IsRefreshing = false;
            UpdateStateViews();
        }

        private void ApplySearch()
        {
            IReadOnlyList<Product> filtered = _viewModel.FilterProducts(SearchEntry.Text ?? string.Empty);
            _filteredCount = filtered.Count;

            ProductsCollectionView.ItemsSource = null;
            ProductsCollectionView.ItemsSource = filtered;

            UpdateProductsCount();
            UpdateStateViews();
        }

        private void UpdateProductsCount()
        {
            int total = _viewModel.Products.Count;

            if (!string.IsNullOrWhiteSpace(SearchEntry.Text) && total > 0)
            {
                ProductsCountLabel.Text = $"{_filteredCount} из {total}";
                return;
            }

            ProductsCountLabel.Text = FormatProductsCount(_filteredCount);
        }

        private void UpdateStateViews()
        {
            bool hasData = _filteredCount > 0;
            bool hasAnyProducts = _viewModel.Products.Count > 0;
            bool hasError = !_isLoading && !string.IsNullOrWhiteSpace(_lastLoadError) && !hasAnyProducts;
            bool showEmpty = !_isLoading && !hasData && !hasError;

            LoadingStateView.IsVisible = _isLoading;
            ErrorStateView.IsVisible = hasError;
            ProductsRefreshView.IsVisible = !_isLoading && !hasError;
            EmptyStateView.IsVisible = showEmpty;

            if (hasError)
            {
                ErrorDescriptionLabel.Text = _lastLoadError;
            }

            if (showEmpty)
            {
                if (hasAnyProducts)
                {
                    EmptyTitleLabel.Text = "Ничего не найдено";
                    EmptyDescriptionLabel.Text = "Попробуйте изменить запрос или сбросить поиск.";
                }
                else
                {
                    EmptyTitleLabel.Text = "Холодильник пока пуст";
                    EmptyDescriptionLabel.Text = "Добавьте продукты вручную или используйте анализ по фото";
                }
            }
        }

        private async void OnAnalyzeByPhotoClicked(object? sender, EventArgs e)
        {
            string? capturedPhotoPath = null;
            try
            {
                if (!MediaPicker.Default.IsCaptureSupported)
                {
                    await DisplayAlertAsync("Камера недоступна", "На этом устройстве нельзя сделать фото из приложения.", "ОК");
                    return;
                }

                FileResult? pick = await MediaPicker.Default.CapturePhotoAsync(new MediaPickerOptions
                {
                    Title = "Сфотографируйте холодильник"
                });

                if (pick is null)
                {
                    return;
                }

                capturedPhotoPath = Path.Combine(FileSystem.CacheDirectory, $"fridge-{Guid.NewGuid():N}.jpg");
                await using (Stream source = await pick.OpenReadAsync())
                await using (FileStream destination = File.Create(capturedPhotoPath))
                {
                    await source.CopyToAsync(destination);
                }

                ApiResult<FridgeAnalyzeResponse> analysis = await _apiService.AnalyzeFridgeAsync(capturedPhotoPath, string.Empty);
                if (!analysis.Success || analysis.Data is null)
                {
                    await DisplayAlertAsync("Ошибка", analysis.ErrorMessage, "ОК");
                    return;
                }

                List<string> products = analysis.Data.Products
                    .Select(x => x.Trim())
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                if (products.Count == 0)
                {
                    await DisplayAlertAsync("Анализ завершен", "На фото не удалось распознать продукты.", "ОК");
                    return;
                }

                int added = 0;
                foreach (string product in products)
                {
                    FridgeMutationResult addResult = await _viewModel.AddProductAsync(product, 1, "шт.");
                    if (addResult.Success)
                    {
                        added++;
                    }
                }

                ApplySearch();
                await DisplayAlertAsync("Готово", $"Добавлено продуктов: {added}", "ОК");
            }
            catch (FeatureNotSupportedException)
            {
                await DisplayAlertAsync("Камера недоступна", "Функция камеры не поддерживается на этом устройстве.", "ОК");
            }
            catch (PermissionException)
            {
                await DisplayAlertAsync("Нет доступа к камере", "Разрешите доступ к камере в настройках приложения.", "ОК");
            }
            catch (TaskCanceledException)
            {
                // User cancelled camera capture.
            }
            catch (Exception)
            {
                await DisplayAlertAsync("Ошибка", "Не удалось обработать фото. Попробуйте другое изображение.", "ОК");
            }
            finally
            {
                try
                {
                    if (!string.IsNullOrWhiteSpace(capturedPhotoPath) && File.Exists(capturedPhotoPath))
                    {
                        File.Delete(capturedPhotoPath);
                    }
                }
                catch
                {
                    // Ignore temp file cleanup errors.
                }
            }
        }

        private async void OnManualAddClicked(object? sender, EventArgs e)
        {
            await SetAddIngredientExpandedAsync(!_isAddIngredientExpanded, focusName: true);
        }

        private void OnFridgeModeClicked(object? sender, EventArgs e)
        {
            if (sender is not Button button || button.CommandParameter is not string mode)
            {
                return;
            }

            _selectedFridgeMode = mode;
            AppSession.SetFridgeUsageMode(mode);
            UpdateFridgeModeUi();
        }

        private async void OnAddProductButtonClicked(object? sender, EventArgs e)
        {
            await SetAddIngredientExpandedAsync(true, focusName: true);
        }

        private async Task SetAddIngredientExpandedAsync(bool expanded, bool focusName = false)
        {
            if (_isAddIngredientExpanded == expanded && AddIngredientCard.IsVisible == expanded)
            {
                if (expanded && focusName)
                {
                    AddNameEntry.Focus();
                }

                return;
            }

            _isAddIngredientExpanded = expanded;
            UnitDropdownPanel.IsVisible = false;

            if (expanded)
            {
                AddIngredientCard.Opacity = 0;
                AddIngredientCard.Scale = 0.98;
                AddIngredientCard.IsVisible = true;

                await Task.WhenAll(
                    AddIngredientCard.FadeToAsync(1, MotionSystem.Quick, Easing.CubicOut),
                    AddIngredientCard.ScaleToAsync(1, MotionSystem.Quick, Easing.CubicOut));

                if (focusName)
                {
                    AddNameEntry.Focus();
                }
            }
            else
            {
                await Task.WhenAll(
                    AddIngredientCard.FadeToAsync(0, MotionSystem.Quick, Easing.CubicIn),
                    AddIngredientCard.ScaleToAsync(0.98, MotionSystem.Quick, Easing.CubicIn));

                AddIngredientCard.IsVisible = false;
                AddIngredientCard.Opacity = 1;
                AddIngredientCard.Scale = 1;
            }
        }

        private void OnSearchTextChanged(object? sender, TextChangedEventArgs e)
        {
            ApplySearch();
        }

        private void OnAddNameTextChanged(object? sender, TextChangedEventArgs e)
        {
            AddIngredientErrorLabel.IsVisible = false;
            UpdateAddFormUi();
        }

        private void OnAddQuantityMinusClicked(object? sender, EventArgs e)
        {
            _newIngredientQuantity = NormalizeQuantity(_newIngredientQuantity - 1);
            UpdateAddFormUi();
        }

        private void OnAddQuantityPlusClicked(object? sender, EventArgs e)
        {
            _newIngredientQuantity = NormalizeQuantity(_newIngredientQuantity + 1);
            UpdateAddFormUi();
        }

        private void OnAddQuantityEntryCompleted(object? sender, EventArgs e)
        {
            ApplyAddQuantityFromEntry();
        }

        private void OnAddQuantityEntryUnfocused(object? sender, FocusEventArgs e)
        {
            ApplyAddQuantityFromEntry();
        }

        private void OnToggleUnitDropdownClicked(object? sender, EventArgs e)
        {
            UnitDropdownPanel.IsVisible = !UnitDropdownPanel.IsVisible;
        }

        private void OnUnitOptionClicked(object? sender, EventArgs e)
        {
            if (sender is not Button button || button.CommandParameter is not string unit)
            {
                return;
            }

            _selectedUnit = unit;
            UnitDropdownPanel.IsVisible = false;
            UpdateAddFormUi();
        }

        private async void OnCancelAddIngredientClicked(object? sender, EventArgs e)
        {
            ResetAddIngredientForm();
            await SetAddIngredientExpandedAsync(false);
        }

        private async void OnConfirmAddIngredientClicked(object? sender, EventArgs e)
        {
            if (_isSubmittingNewIngredient)
            {
                return;
            }

            ApplyAddQuantityFromEntry();

            string name = AddNameEntry.Text?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(name))
            {
                ShowAddIngredientError("Введите название продукта.");
                return;
            }

            _isSubmittingNewIngredient = true;
            UpdateAddFormUi();

            FridgeMutationResult result;
            try
            {
                result = await _viewModel.AddProductAsync(name, _newIngredientQuantity, _selectedUnit);
            }
            finally
            {
                _isSubmittingNewIngredient = false;
                UpdateAddFormUi();
            }

            if (!result.Success)
            {
                ShowAddIngredientError(result.Message);
                return;
            }

            ResetAddIngredientForm();
            await SetAddIngredientExpandedAsync(false);
            ApplySearch();
        }

        private async void OnIncreaseQuantityClicked(object? sender, EventArgs e)
        {
            if (sender is not Button button || button.CommandParameter is not string productId)
            {
                return;
            }

            button.IsEnabled = false;
            try
            {
                FridgeMutationResult result = await _viewModel.UpdateQuantityAsync(productId, 1);
                if (!result.Success)
                {
                    await DisplayAlertAsync("Ошибка", result.Message, "ОК");
                }

                ApplySearch();
            }
            finally
            {
                button.IsEnabled = true;
            }
        }

        private async void OnDecreaseQuantityClicked(object? sender, EventArgs e)
        {
            if (sender is not Button button || button.CommandParameter is not string productId)
            {
                return;
            }

            button.IsEnabled = false;
            try
            {
                Product? product = _viewModel.Products.FirstOrDefault(item => item.Id == productId);
                if (product is null)
                {
                    return;
                }

                if (product.Quantity <= 1)
                {
                    FridgeMutationResult deleteResult = await _viewModel.DeleteProductAsync(productId);
                    if (!deleteResult.Success)
                    {
                        await DisplayAlertAsync("Ошибка", deleteResult.Message, "ОК");
                    }

                    ApplySearch();
                    return;
                }

                FridgeMutationResult updateResult = await _viewModel.UpdateQuantityAsync(productId, -1);
                if (!updateResult.Success)
                {
                    await DisplayAlertAsync("Ошибка", updateResult.Message, "ОК");
                }

                ApplySearch();
            }
            finally
            {
                button.IsEnabled = true;
            }
        }

        private async void OnDeleteProductClicked(object? sender, EventArgs e)
        {
            if (sender is not Button button || button.CommandParameter is not string productId)
            {
                return;
            }

            button.IsEnabled = false;
            try
            {
                FridgeMutationResult result = await _viewModel.DeleteProductAsync(productId);
                if (!result.Success)
                {
                    await DisplayAlertAsync("Ошибка", result.Message, "ОК");
                }

                ApplySearch();
            }
            finally
            {
                button.IsEnabled = true;
            }
        }

        private async void OnProductQuantityCompleted(object? sender, EventArgs e)
        {
            if (sender is not Entry entry)
            {
                return;
            }

            await ApplyProductQuantityFromEntryAsync(entry, showValidationAlert: true);
        }

        private async void OnProductQuantityUnfocused(object? sender, FocusEventArgs e)
        {
            if (sender is not Entry entry)
            {
                return;
            }

            await ApplyProductQuantityFromEntryAsync(entry, showValidationAlert: false);
        }

        private async void OnRetryLoadClicked(object? sender, EventArgs e)
        {
            await LoadProductsAsync(showInitialSkeleton: true);
        }

        private async void OnPullToRefresh(object? sender, EventArgs e)
        {
            await LoadProductsAsync(isRefresh: true);
        }

        private void UpdateAddFormUi()
        {
            string quantityText = FormatQuantity(_newIngredientQuantity);
            if (!string.Equals(AddQuantityEntry.Text, quantityText, StringComparison.Ordinal))
            {
                AddQuantityEntry.Text = quantityText;
            }

            UnitDropdownButton.Text = _selectedUnit + " ▾";

            bool isNameValid = !string.IsNullOrWhiteSpace(AddNameEntry.Text);
            ConfirmAddIngredientButton.IsEnabled = isNameValid && !_isSubmittingNewIngredient;
            ConfirmAddIngredientButton.Text = _isSubmittingNewIngredient ? "Добавление..." : "Добавить";
        }

        private void ShowAddIngredientError(string message)
        {
            AddIngredientErrorLabel.Text = message;
            AddIngredientErrorLabel.IsVisible = true;
        }

        private void ResetAddIngredientForm()
        {
            AddNameEntry.Text = string.Empty;
            _newIngredientQuantity = 1;
            _selectedUnit = "шт.";
            AddIngredientErrorLabel.IsVisible = false;
            UnitDropdownPanel.IsVisible = false;
            UpdateAddFormUi();
        }

        private void ApplyAddQuantityFromEntry()
        {
            if (!TryParseQuantity(AddQuantityEntry.Text, out double parsed))
            {
                parsed = _newIngredientQuantity;
            }

            _newIngredientQuantity = NormalizeQuantity(parsed);
            UpdateAddFormUi();
        }

        private async Task ApplyProductQuantityFromEntryAsync(Entry entry, bool showValidationAlert)
        {
            string productId = entry.ClassId?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(productId))
            {
                return;
            }

            Product? product = _viewModel.Products.FirstOrDefault(item => item.Id == productId);
            if (product is null)
            {
                return;
            }

            if (!TryParseQuantity(entry.Text, out double parsed))
            {
                entry.Text = FormatQuantity(product.Quantity);
                if (showValidationAlert)
                {
                    await DisplayAlertAsync("Проверка", "Введите корректное число количества.", "ОК");
                }

                return;
            }

            double targetQuantity = NormalizeQuantity(parsed);
            if (Math.Abs(targetQuantity - product.Quantity) < 0.001)
            {
                entry.Text = FormatQuantity(product.Quantity);
                return;
            }

            FridgeMutationResult result = await _viewModel.SetQuantityAsync(productId, targetQuantity);
            if (!result.Success)
            {
                entry.Text = FormatQuantity(product.Quantity);
                if (showValidationAlert)
                {
                    await DisplayAlertAsync("Ошибка", result.Message, "ОК");
                }

                return;
            }

            ApplySearch();
        }

        private static bool TryParseQuantity(string? raw, out double quantity)
        {
            quantity = 0;
            if (string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }

            string normalized = raw.Trim().Replace(',', '.');
            return double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out quantity)
                   && quantity > 0;
        }

        private static double NormalizeQuantity(double quantity)
        {
            return Math.Max(0.1, Math.Round(quantity, 2, MidpointRounding.AwayFromZero));
        }

        private static string FormatQuantity(double quantity)
        {
            double normalized = NormalizeQuantity(quantity);
            return normalized % 1 == 0
                ? ((int)normalized).ToString(CultureInfo.InvariantCulture)
                : normalized.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private void UpdateFridgeModeUi()
        {
            ApplyModeButtonStyle(ModeNoApplyButton, _selectedFridgeMode == "Не применять");
            ApplyModeButtonStyle(ModeApplyButton, _selectedFridgeMode == "Применить");
            ApplyModeButtonStyle(ModeMixedButton, _selectedFridgeMode == "Смешанно");
        }

        private static void ApplyModeButtonStyle(Button button, bool isActive)
        {
            button.BackgroundColor = isActive ? Color.FromArgb("#DDEBCF") : Colors.White;
            button.TextColor = isActive ? Color.FromArgb("#4F7B46") : Color.FromArgb("#66706A");
            button.BorderColor = isActive ? Color.FromArgb("#C7DAB8") : Color.FromArgb("#E2E4DD");
        }

        private static string FormatProductsCount(int count)
        {
            int abs = Math.Abs(count);
            int remainder100 = abs % 100;
            int remainder10 = abs % 10;

            string suffix = remainder100 is >= 11 and <= 14
                ? "продуктов"
                : remainder10 switch
                {
                    1 => "продукт",
                    2 or 3 or 4 => "продукта",
                    _ => "продуктов"
                };

            return $"{count} {suffix}";
        }
    }
}
