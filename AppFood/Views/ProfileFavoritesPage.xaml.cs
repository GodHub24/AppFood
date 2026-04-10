using AppFood.Models;
using AppFood.Services;

namespace AppFood.Views
{
    public partial class ProfileFavoritesPage : ContentPage
    {
        private readonly ApiService _apiService = new();
        private readonly List<RecipeCard> _cards = new();

        public ProfileFavoritesPage()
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
                await LoadFavoritesAsync();
                await MotionSystem.RevealAsync(this, MotionSystem.Quick);
                UpdateResponsiveLayout();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ProfileFavoritesPage OnAppearing failed: {ex}");
            }
        }

        private async Task LoadFavoritesAsync()
        {
            _cards.Clear();

            if (AppSession.CurrentUserId <= 0)
            {
                EmptyLabel.Text = "Войдите в аккаунт, чтобы открыть избранное.";
                FavoritesCollectionView.ItemsSource = null;
                FavoritesCollectionView.ItemsSource = _cards;
                return;
            }

            ApiResult<List<FavoriteRecipeDto>> result = await _apiService.GetFavoritesAsync(AppSession.CurrentUserId);
            if (!result.Success || result.Data is null)
            {
                EmptyLabel.Text = result.ErrorMessage;
                FavoritesCollectionView.ItemsSource = null;
                FavoritesCollectionView.ItemsSource = _cards;
                return;
            }

            _cards.AddRange(result.Data
                .Select(favorite => RecipeCardMapper.FromFavoriteRecipe(favorite, _apiService.NormalizeImageUrl))
                .OrderByDescending(card => card.CreatedAt));

            EmptyLabel.Text = "Список избранного пуст.";
            FavoritesCollectionView.ItemsSource = null;
            FavoritesCollectionView.ItemsSource = _cards;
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
            FavoritesGridLayout.Span = isNarrow ? 1 : 2;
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
            if (recipe is null || AppSession.CurrentUserId <= 0)
            {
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

            await LoadFavoritesAsync();
        }
    }
}
