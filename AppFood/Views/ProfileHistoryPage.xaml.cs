using AppFood.Models;
using AppFood.Services;

namespace AppFood.Views
{
    public partial class ProfileHistoryPage : ContentPage
    {
        private readonly ApiService _apiService = new();
        private readonly List<RecipeCard> _cards = new();
        private readonly HashSet<string> _favoriteKeys = new(StringComparer.OrdinalIgnoreCase);

        public ProfileHistoryPage()
        {
            InitializeComponent();
            BindingContext = this;

            OpenRecipeCommand = new Command<RecipeCard>(async recipe => await OpenRecipeAsync(recipe));
            ToggleFavoriteCommand = new Command<RecipeCard>(async recipe => await ToggleFavoriteAsync(recipe));
            Opacity = 0;
        }

        public Command<RecipeCard> OpenRecipeCommand { get; }
        public Command<RecipeCard> ToggleFavoriteCommand { get; }

        protected override async void OnAppearing()
        {
            base.OnAppearing();
            try
            {
                await RefreshAsync();
                await MotionSystem.RevealAsync(this, MotionSystem.Quick);
                UpdateResponsiveLayout();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ProfileHistoryPage OnAppearing failed: {ex}");
            }
        }

        private async Task RefreshAsync()
        {
            await LoadFavoriteKeysAsync();

            _cards.Clear();
            _cards.AddRange(AppSession.GenerationHistory
                .Select(recipe => RecipeCardMapper.FromGeneratedRecipe(recipe, _apiService.NormalizeImageUrl, AppSession.CurrentNickname)));

            RecipeCardMapper.ApplyFavoriteState(_cards, _favoriteKeys);
            HistoryCollectionView.ItemsSource = null;
            HistoryCollectionView.ItemsSource = _cards;
        }

        protected override void OnSizeAllocated(double width, double height)
        {
            base.OnSizeAllocated(width, height);
            UpdateResponsiveLayout();
        }

        private void UpdateResponsiveLayout()
        {
            double width = Width;
            bool isNarrow = width > 0 && width < 430;
            HistoryGridLayout.Span = isNarrow ? 1 : 2;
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
            RecipeCardMapper.ApplyFavoriteState(_cards, _favoriteKeys);
            HistoryCollectionView.ItemsSource = null;
            HistoryCollectionView.ItemsSource = _cards;
        }
    }
}
