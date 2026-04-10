using AppFood.Models;
using AppFood.Services;
using Microsoft.Maui.Controls.Shapes;
using System.Text.RegularExpressions;

namespace AppFood.Views
{
    public partial class RecipeDetailsPage : ContentPage
    {
        private readonly ApiService _apiService = new();
        private readonly RecipeCard _recipe;
        private readonly List<RecipeCharacteristicItem> _characteristics = new();

        private bool _isDescriptionExpanded;
        private bool _isFavorite;
        private bool _favoriteRequestInProgress;

        public RecipeDetailsPage(RecipeCard recipe)
        {
            InitializeComponent();
            Opacity = 0;

            _recipe = recipe;
            _isFavorite = recipe.IsFavorite;

            BindRecipe();
        }

        protected override async void OnAppearing()
        {
            base.OnAppearing();
            await SyncFavoriteStateAsync();
            await MotionSystem.RevealAsync(this, MotionSystem.Quick);
        }

        private void BindRecipe()
        {
            string title = RecipeCardMapper.Sanitize(_recipe.Title);
            string author = RecipeCardMapper.Sanitize(_recipe.AuthorName);
            string description = RecipeCardMapper.Sanitize(_recipe.Description);

            TitleLabel.Text = string.IsNullOrWhiteSpace(title) ? "Без названия" : title;
            AuthorLabel.Text = string.IsNullOrWhiteSpace(author) ? "Неизвестный автор" : author;
            AuthorAvatarLabel.Text = string.IsNullOrWhiteSpace(author)
                ? "А"
                : author[..1].ToUpperInvariant();

            ApplyDescription(description);
            ApplyImage(_apiService.NormalizeImageUrl(_recipe.ImageUrl));
            ApplyFavoriteState();
            BuildCharacteristics();
            RenderIngredients();
            RenderSteps();
        }

        private async Task SyncFavoriteStateAsync()
        {
            if (AppSession.CurrentUserId <= 0)
            {
                _isFavorite = false;
                _recipe.IsFavorite = false;
                ApplyFavoriteState();
                return;
            }

            ApiResult<List<FavoriteRecipeDto>> result = await _apiService.GetFavoritesAsync(AppSession.CurrentUserId);
            if (!result.Success || result.Data is null)
            {
                return;
            }

            string key = EnsureRecipeKey();
            bool isFavorite = result.Data
                .Any(item => !string.IsNullOrWhiteSpace(item.RecipeKey) &&
                             item.RecipeKey.Equals(key, StringComparison.OrdinalIgnoreCase));

            _isFavorite = isFavorite;
            _recipe.IsFavorite = isFavorite;
            ApplyFavoriteState();
        }

        private string EnsureRecipeKey()
        {
            if (string.IsNullOrWhiteSpace(_recipe.RecipeKey))
            {
                _recipe.RecipeKey = RecipeKeyHelper.Build(_recipe);
            }

            return _recipe.RecipeKey;
        }

        private void ApplyDescription(string description)
        {
            if (string.IsNullOrWhiteSpace(description))
            {
                ShortDescriptionLabel.IsVisible = false;
                FullDescriptionLabel.IsVisible = false;
                ToggleDescriptionButton.IsVisible = false;
                return;
            }

            ShortDescriptionLabel.IsVisible = false;
            FullDescriptionLabel.Text = description;
            FullDescriptionLabel.IsVisible = true;

            bool canCollapse = description.Length > 220 || description.Contains('\n');
            ToggleDescriptionButton.IsVisible = canCollapse;
            _isDescriptionExpanded = false;
            UpdateDescriptionState();
        }

        private void ApplyImage(string imageUrl)
        {
            if (!string.IsNullOrWhiteSpace(imageUrl) && Uri.TryCreate(imageUrl, UriKind.Absolute, out Uri? imageUri))
            {
                if (IsSafeImageUri(imageUri))
                {
                    RecipeImage.Source = ImageSource.FromUri(imageUri);
                    ImageFallback.IsVisible = false;
                    return;
                }
            }

            RecipeImage.Source = null;
            ImageFallback.IsVisible = true;
        }

        private static bool IsSafeImageUri(Uri uri)
        {
            if (uri.Scheme == Uri.UriSchemeHttps)
            {
                return true;
            }

            if (uri.Scheme != Uri.UriSchemeHttp)
            {
                return false;
            }

            string host = uri.Host.ToLowerInvariant();
            return host is "localhost" or "127.0.0.1" or "::1" or "10.0.2.2";
        }

        private void BuildCharacteristics()
        {
            _characteristics.Clear();

            if (_recipe.Calories > 0)
            {
                _characteristics.Add(new RecipeCharacteristicItem("🔥", $"{_recipe.Calories} ккал", "Калорийность"));
            }

            if (_recipe.Proteins > 0)
            {
                _characteristics.Add(new RecipeCharacteristicItem("🥚", $"{_recipe.Proteins} г", "Белки"));
            }

            if (_recipe.Fats > 0)
            {
                _characteristics.Add(new RecipeCharacteristicItem("🧈", $"{_recipe.Fats} г", "Жиры"));
            }

            if (_recipe.Carbs > 0)
            {
                _characteristics.Add(new RecipeCharacteristicItem("🍞", $"{_recipe.Carbs} г", "Углеводы"));
            }

            if (_recipe.Fiber > 0)
            {
                _characteristics.Add(new RecipeCharacteristicItem("🌿", $"{_recipe.Fiber} г", "Клетчатка"));
            }

            if (_recipe.CookingTimeMinutes > 0)
            {
                _characteristics.Add(new RecipeCharacteristicItem("⏱", $"{_recipe.CookingTimeMinutes} мин", "Время приготовления"));
            }

            if (_recipe.Portions > 0)
            {
                _characteristics.Add(new RecipeCharacteristicItem("🍽", _recipe.Portions.ToString(), "Количество порций"));
            }

            if (_recipe.SatietyIndex > 0)
            {
                _characteristics.Add(new RecipeCharacteristicItem("📈", _recipe.SatietyIndex.ToString(), "Индекс насыщения"));
            }

            string mealType = RecipeCardMapper.Sanitize(_recipe.MealType);
            if (ShouldDisplayMealType(mealType))
            {
                _characteristics.Add(new RecipeCharacteristicItem("🥗", mealType, "Тип приёма пищи"));
            }

            string workout = RecipeCardMapper.Sanitize(_recipe.Workout);
            if (ShouldDisplayWorkout(workout))
            {
                _characteristics.Add(new RecipeCharacteristicItem("🏃", workout, "Тренировка"));
            }

            if (_recipe.Price > 0)
            {
                _characteristics.Add(new RecipeCharacteristicItem("💳", $"{_recipe.Price:0.##} ₽", "Стоимость"));
            }

            string vitamins = RecipeCardMapper.Sanitize(_recipe.Vitamins);
            if (!string.IsNullOrWhiteSpace(vitamins))
            {
                _characteristics.Add(new RecipeCharacteristicItem("💊", vitamins, "Витамины"));
            }

            string macro = RecipeCardMapper.Sanitize(_recipe.MacroElements);
            if (!string.IsNullOrWhiteSpace(macro))
            {
                _characteristics.Add(new RecipeCharacteristicItem("🧱", macro, "Макроэлементы"));
            }

            string micro = RecipeCardMapper.Sanitize(_recipe.MicroElements);
            if (!string.IsNullOrWhiteSpace(micro))
            {
                _characteristics.Add(new RecipeCharacteristicItem("🧪", micro, "Микроэлементы"));
            }

            if (_recipe.Rating > 0)
            {
                _characteristics.Add(new RecipeCharacteristicItem("⭐", _recipe.Rating.ToString("0.0"), "Рейтинг"));
            }

            CharacteristicsSection.IsVisible = _characteristics.Count > 0;
            RenderCharacteristics();
        }

        private static bool ShouldDisplayMealType(string mealType)
        {
            if (string.IsNullOrWhiteSpace(mealType))
            {
                return false;
            }

            string normalized = mealType.Trim().ToLowerInvariant();
            return normalized is not "любой" and not "любая";
        }

        private static bool ShouldDisplayWorkout(string workout)
        {
            if (string.IsNullOrWhiteSpace(workout))
            {
                return false;
            }

            string normalized = workout.Trim().ToLowerInvariant();
            return normalized is not "любая"
                and not "любой"
                and not "без тренировки"
                and not "нет"
                and not "none"
                and not "без спорта";
        }

        private void RenderCharacteristics()
        {
            CharacteristicsContainer.Children.Clear();

            foreach (RecipeCharacteristicItem item in _characteristics)
            {
                Grid row = new()
                {
                    ColumnDefinitions = new ColumnDefinitionCollection
                    {
                        new ColumnDefinition(GridLength.Auto),
                        new ColumnDefinition(GridLength.Star)
                    },
                    ColumnSpacing = 10
                };

                row.Add(new Label
                {
                    Text = item.Icon,
                    FontSize = 19,
                    VerticalTextAlignment = TextAlignment.Start
                }, 0, 0);

                row.Add(new VerticalStackLayout
                {
                    Spacing = 2,
                    Children =
                    {
                        new Label
                        {
                            Text = item.Label,
                            FontSize = 13,
                            TextColor = Color.FromArgb("#6E756F")
                        },
                        new Label
                        {
                            Text = item.Value,
                            FontSize = 15,
                            FontAttributes = FontAttributes.Bold,
                            LineBreakMode = LineBreakMode.WordWrap,
                            TextColor = Color.FromArgb("#2F3733")
                        }
                    }
                }, 1, 0);

                CharacteristicsContainer.Children.Add(new Border
                {
                    Padding = new Thickness(12, 10),
                    BackgroundColor = Colors.White,
                    Stroke = Color.FromArgb("#E3E7DD"),
                    StrokeThickness = 1,
                    StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(14) },
                    Content = row
                });
            }
        }

        private void RenderIngredients()
        {
            IngredientsContainer.Children.Clear();

            List<string> ingredients = _recipe.Ingredients
                .Select(RecipeCardMapper.Sanitize)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .ToList();

            IngredientsSection.IsVisible = ingredients.Count > 0;
            if (ingredients.Count == 0)
            {
                return;
            }

            foreach (string ingredient in ingredients)
            {
                (string title, string amount) = SplitIngredient(ingredient);

                Grid row = new()
                {
                    ColumnDefinitions = new ColumnDefinitionCollection
                    {
                        new ColumnDefinition(GridLength.Auto),
                        new ColumnDefinition(GridLength.Star),
                        new ColumnDefinition(GridLength.Auto)
                    },
                    ColumnSpacing = 8
                };

                row.Add(new BoxView
                {
                    WidthRequest = 8,
                    HeightRequest = 8,
                    CornerRadius = 4,
                    Color = Color.FromArgb("#59A64F"),
                    VerticalOptions = LayoutOptions.Center
                }, 0, 0);

                row.Add(new Label
                {
                    Text = title,
                    FontSize = 14,
                    LineBreakMode = LineBreakMode.WordWrap,
                    TextColor = Color.FromArgb("#3E4641")
                }, 1, 0);

                row.Add(new Label
                {
                    Text = string.IsNullOrWhiteSpace(amount) ? "—" : amount,
                    FontSize = 14,
                    HorizontalTextAlignment = TextAlignment.End,
                    TextColor = Color.FromArgb("#55605A")
                }, 2, 0);

                Grid dottedLine = new()
                {
                    ColumnDefinitions = new ColumnDefinitionCollection
                    {
                        new ColumnDefinition(GridLength.Auto),
                        new ColumnDefinition(GridLength.Star),
                        new ColumnDefinition(GridLength.Auto)
                    },
                    Margin = new Thickness(16, -6, 0, 0)
                };

                dottedLine.Add(new Label { Text = string.Empty }, 0, 0);
                dottedLine.Add(new BoxView
                {
                    HeightRequest = 1,
                    Color = Color.FromArgb("#DDE2D7"),
                    VerticalOptions = LayoutOptions.Center
                }, 1, 0);
                dottedLine.Add(new Label { Text = string.Empty }, 2, 0);

                IngredientsContainer.Children.Add(row);
                IngredientsContainer.Children.Add(dottedLine);
            }

            if (IngredientsContainer.Children.Count > 0)
            {
                IngredientsContainer.Children.RemoveAt(IngredientsContainer.Children.Count - 1);
            }
        }

        private void RenderSteps()
        {
            StepsContainer.Children.Clear();

            List<string> steps = _recipe.Steps
                .Select(RecipeCardMapper.Sanitize)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .ToList();

            RecipeSection.IsVisible = steps.Count > 0;
            if (steps.Count == 0)
            {
                return;
            }

            for (int index = 0; index < steps.Count; index++)
            {
                Grid row = new()
                {
                    ColumnDefinitions = new ColumnDefinitionCollection
                    {
                        new ColumnDefinition(GridLength.Auto),
                        new ColumnDefinition(GridLength.Star)
                    },
                    ColumnSpacing = 12
                };

                row.Add(new Label
                {
                    Text = (index + 1).ToString() + ".",
                    FontSize = 28,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = Color.FromArgb("#F7941D"),
                    VerticalTextAlignment = TextAlignment.Start
                }, 0, 0);

                row.Add(new VerticalStackLayout
                {
                    Spacing = 2,
                    Children =
                    {
                        new Label
                        {
                            Text = $"Шаг {index + 1}",
                            FontSize = 13,
                            FontAttributes = FontAttributes.Bold,
                            TextColor = Color.FromArgb("#6E756F")
                        },
                        new Label
                        {
                            Text = steps[index],
                            FontSize = 14,
                            LineHeight = 1.34,
                            LineBreakMode = LineBreakMode.WordWrap,
                            TextColor = Color.FromArgb("#3D4541")
                        }
                    }
                }, 1, 0);

                StepsContainer.Children.Add(row);
            }
        }

        private void UpdateDescriptionState()
        {
            if (!ToggleDescriptionButton.IsVisible)
            {
                FullDescriptionLabel.MaxLines = -1;
                return;
            }

            FullDescriptionLabel.MaxLines = _isDescriptionExpanded ? -1 : 4;
            ToggleDescriptionButton.Text = _isDescriptionExpanded ? "Свернуть" : "Больше";
        }

        private void ApplyFavoriteState()
        {
            FavoriteButton.Text = _isFavorite ? "♥" : "♡";
            FavoriteButton.TextColor = _isFavorite ? Color.FromArgb("#D95044") : Color.FromArgb("#B5BDB4");
        }

        private static (string title, string amount) SplitIngredient(string value)
        {
            string[] separators = { " — ", " - ", " – ", ": ", " = " };
            foreach (string separator in separators)
            {
                int index = value.IndexOf(separator, StringComparison.Ordinal);
                if (index > 0)
                {
                    string title = value[..index].Trim();
                    string amount = value[(index + separator.Length)..].Trim();
                    return (title, amount);
                }
            }

            Match amountAtEnd = Regex.Match(
                value,
                @"^(?<title>.+?)\s+(?<amount>\d+[.,]?\d*\s?(г|гр|кг|мл|л|шт\.?|ч\.л\.?|ст\.л\.?|зубчик(а|ов)?|пучок|щепотка|стакан(а|ов)?|ломтик(а|ов)?|по вкусу))$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

            if (amountAtEnd.Success)
            {
                string parsedTitle = amountAtEnd.Groups["title"].Value.Trim();
                string parsedAmount = amountAtEnd.Groups["amount"].Value.Trim();
                return (parsedTitle, parsedAmount);
            }

            return (value.Trim(), string.Empty);
        }

        private void OnToggleDescriptionClicked(object? sender, EventArgs e)
        {
            _isDescriptionExpanded = !_isDescriptionExpanded;
            UpdateDescriptionState();
        }

        private async void OnFavoriteClicked(object? sender, EventArgs e)
        {
            if (_favoriteRequestInProgress)
            {
                return;
            }

            if (AppSession.CurrentUserId <= 0)
            {
                await DisplayAlertAsync("Нужен вход", "Чтобы добавлять в избранное, сначала войдите в аккаунт.", "ОК");
                return;
            }

            _favoriteRequestInProgress = true;
            try
            {
                ToggleFavoriteRequest request = new()
                {
                    UserId = AppSession.CurrentUserId,
                    Recipe = RecipeCardMapper.ToGeneratedRecipe(_recipe)
                };

                ApiResult<ToggleFavoriteResponse> result = await _apiService.ToggleFavoriteAsync(request);
                if (!result.Success || result.Data is null)
                {
                    await DisplayAlertAsync("Ошибка", result.ErrorMessage, "ОК");
                    return;
                }

                if (result.Data.IsFavorite)
                {
                    string key = result.Data.Favorite?.RecipeKey ?? EnsureRecipeKey();
                    if (!string.IsNullOrWhiteSpace(key))
                    {
                        _recipe.RecipeKey = key;
                    }
                }

                _isFavorite = result.Data.IsFavorite;
                _recipe.IsFavorite = _isFavorite;
                ApplyFavoriteState();
            }
            finally
            {
                _favoriteRequestInProgress = false;
            }
        }

        private sealed class RecipeCharacteristicItem
        {
            public RecipeCharacteristicItem(string icon, string value, string label)
            {
                Icon = icon;
                Value = value;
                Label = label;
            }

            public string Icon { get; }
            public string Value { get; }
            public string Label { get; }
        }
    }
}
