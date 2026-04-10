using AppFood.Models;
using AppFood.Services;
using Microsoft.Maui.ApplicationModel.DataTransfer;

namespace AppFood.Views
{
    public partial class CommunityPage : ContentPage
    {
        private const string PlaceholderAppLink = "https://appfood.example/download";

        private readonly ApiService _apiService = new();
        private readonly List<RecipeCard> _myCards = new();
        private readonly List<RecipeCard> _publishedCards = new();

        private RecipeCard? _selectedRecipeToSend;
        private CommunityTab _activeTab = CommunityTab.Share;

        public CommunityPage()
        {
            InitializeComponent();
            BindingContext = this;

            OpenRecipeCommand = new Command<RecipeCard>(async recipe => await OpenRecipeAsync(recipe));
            OpenShareDialogCommand = new Command<RecipeCard>(OpenShareDialog);
            DeletePostCommand = new Command<RecipeCard>(async recipe => await DeletePostAsync(recipe));

            Opacity = 0;
            ApplyTabUi();
        }

        public Command<RecipeCard> OpenRecipeCommand { get; }
        public Command<RecipeCard> OpenShareDialogCommand { get; }
        public Command<RecipeCard> DeletePostCommand { get; }

        protected override async void OnAppearing()
        {
            base.OnAppearing();
            try
            {
                await RefreshAllAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"CommunityPage refresh failed: {ex}");
                SentEmptyLabel.Text = "Не удалось загрузить сообщество. Проверьте интернет.";
            }

            try
            {
                await MotionSystem.RevealAsync(this, MotionSystem.Standard);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"CommunityPage animation failed: {ex}");
            }

            try
            {
                UpdateResponsiveLayout();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"CommunityPage responsive layout failed: {ex}");
            }
        }

        private async Task RefreshAllAsync()
        {
            string nickname = RecipeCardMapper.Sanitize(AppSession.CurrentNickname);
            CurrentUserLabel.Text = AppSession.CurrentUserId > 0
                ? $"@{(string.IsNullOrWhiteSpace(nickname) ? $"user{AppSession.CurrentUserId}" : nickname)}"
                : "Войдите, чтобы публиковать рецепты";

            LoadMyRecipes();
            await LoadPublishedPostsAsync();
        }

        private void LoadMyRecipes()
        {
            _myCards.Clear();
            _myCards.AddRange(AppSession.GenerationHistory
                .Select(recipe => RecipeCardMapper.FromGeneratedRecipe(recipe, _apiService.NormalizeImageUrl, AppSession.CurrentNickname))
                .OrderByDescending(card => card.CreatedAt));

            RebindCollection(MyRecipesCollectionView, _myCards);
        }

        private async Task LoadPublishedPostsAsync()
        {
            _publishedCards.Clear();

            if (AppSession.CurrentUserId <= 0)
            {
                SentEmptyLabel.Text = "Войдите, чтобы видеть отправленные посты.";
                RebindCollection(SentPostsCollectionView, _publishedCards);
                return;
            }

            ApiResult<List<CommunityRecipePost>> result = await _apiService.GetCommunityPostsAsync(new RecipeFeedFilter());
            if (!result.Success || result.Data is null)
            {
                SentEmptyLabel.Text = result.ErrorMessage;
                RebindCollection(SentPostsCollectionView, _publishedCards);
                return;
            }

            _publishedCards.AddRange(result.Data
                .Where(post => post.UserId == AppSession.CurrentUserId)
                .Select(post => RecipeCardMapper.FromCommunityPost(post, _apiService.NormalizeImageUrl))
                .OrderByDescending(card => card.CreatedAt));

            SentEmptyLabel.Text = "У вас пока нет опубликованных постов.";
            RebindCollection(SentPostsCollectionView, _publishedCards);
        }

        private void OpenShareDialog(RecipeCard? recipe)
        {
            if (recipe is null)
            {
                return;
            }

            _selectedRecipeToSend = recipe;
            ShareRecipeTitleLabel.Text = RecipeCardMapper.Sanitize(recipe.Title);
            ShareRecipeAuthorLabel.Text = string.IsNullOrWhiteSpace(recipe.AuthorName)
                ? "Автор не указан"
                : $"Автор: {RecipeCardMapper.Sanitize(recipe.AuthorName)}";
            ShareRecipeOverlay.IsVisible = true;
        }

        private async void OnPublishFromOverlayClicked(object? sender, EventArgs e)
        {
            if (_selectedRecipeToSend is null)
            {
                return;
            }

            await PublishRecipeAsync(_selectedRecipeToSend);
        }

        private async Task PublishRecipeAsync(RecipeCard recipe)
        {
            if (AppSession.CurrentUserId <= 0)
            {
                await DisplayAlertAsync("Нужен вход", "Перед публикацией войдите в аккаунт.", "ОК");
                return;
            }

            PublishRecipePostRequest request = new()
            {
                UserId = AppSession.CurrentUserId,
                PostText = $"Поделился рецептом «{RecipeCardMapper.Sanitize(recipe.Title)}».",
                Recipe = RecipeCardMapper.ToGeneratedRecipe(recipe)
            };

            ApiResult<CommunityRecipePost> result = await _apiService.PublishPostAsync(request);
            if (!result.Success)
            {
                await DisplayAlertAsync("Ошибка публикации", result.ErrorMessage, "ОК");
                return;
            }

            CloseShareOverlay();
            PublishSuccessMessageLabel.Text = $"Рецепт «{RecipeCardMapper.Sanitize(recipe.Title)}» успешно опубликован.";
            PublishSuccessOverlay.IsVisible = true;
            await LoadPublishedPostsAsync();
        }

        private async void OnShareToFriendsClicked(object? sender, EventArgs e)
        {
            if (_selectedRecipeToSend is null)
            {
                return;
            }

            await ShareRecipeToFriendsStubAsync(_selectedRecipeToSend);
        }

        private async Task ShareRecipeToFriendsStubAsync(RecipeCard recipe)
        {
            string payload = BuildSharePayload(recipe);

            try
            {
                await Share.Default.RequestAsync(new ShareTextRequest
                {
                    Title = $"Рецепт: {recipe.Title}",
                    Text = payload
                });
            }
            catch
            {
                await DisplayAlertAsync("Заглушка отправки", payload, "ОК");
            }
        }

        private static string BuildSharePayload(RecipeCard recipe)
        {
            string ingredients = recipe.Ingredients.Count == 0
                ? "Ингредиенты не указаны."
                : string.Join(", ", recipe.Ingredients.Select(RecipeCardMapper.Sanitize));

            string steps = recipe.Steps.Count == 0
                ? "Шаги не указаны."
                : string.Join(" ", recipe.Steps.Select((step, index) => $"{index + 1}. {RecipeCardMapper.Sanitize(step)}"));

            return $"Приложение AppFood (заглушка ссылки): {PlaceholderAppLink}\n\n" +
                   $"Рецепт: {RecipeCardMapper.Sanitize(recipe.Title)}\n" +
                   $"Автор: {RecipeCardMapper.Sanitize(recipe.AuthorName)}\n" +
                   $"Описание: {RecipeCardMapper.Sanitize(recipe.Description)}\n" +
                   $"Ингредиенты: {ingredients}\n" +
                   $"Шаги: {steps}";
        }

        private async Task DeletePostAsync(RecipeCard? recipe)
        {
            if (recipe is null || recipe.CommunityPostId <= 0)
            {
                return;
            }

            if (AppSession.CurrentUserId <= 0)
            {
                await DisplayAlertAsync("Нужен вход", "Войдите в аккаунт, чтобы удалить пост.", "ОК");
                return;
            }

            bool confirm = await DisplayAlertAsync(
                "Удалить пост",
                $"Удалить «{recipe.Title}» из отправленных?",
                "Удалить",
                "Отмена");

            if (!confirm)
            {
                return;
            }

            ApiResult<bool> result = await _apiService.DeleteCommunityPostAsync(recipe.CommunityPostId, AppSession.CurrentUserId);
            if (!result.Success)
            {
                await DisplayAlertAsync("Ошибка", result.ErrorMessage, "ОК");
                return;
            }

            _publishedCards.Remove(recipe);
            RebindCollection(SentPostsCollectionView, _publishedCards);
            if (_publishedCards.Count == 0)
            {
                SentEmptyLabel.Text = "У вас пока нет опубликованных постов.";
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

        private void OnCloseShareOverlayClicked(object? sender, EventArgs e)
        {
            CloseShareOverlay();
        }

        private void OnGoToSentClicked(object? sender, EventArgs e)
        {
            PublishSuccessOverlay.IsVisible = false;
            _activeTab = CommunityTab.Sent;
            ApplyTabUi();
        }

        private void OnClosePublishSuccessClicked(object? sender, EventArgs e)
        {
            PublishSuccessOverlay.IsVisible = false;
        }

        private void OnShareTabClicked(object? sender, EventArgs e)
        {
            _activeTab = CommunityTab.Share;
            ApplyTabUi();
        }

        private void OnSentTabClicked(object? sender, EventArgs e)
        {
            _activeTab = CommunityTab.Sent;
            ApplyTabUi();
        }

        private void ApplyTabUi()
        {
            bool isShare = _activeTab == CommunityTab.Share;

            ShareSection.IsVisible = isShare;
            SentSection.IsVisible = !isShare;

            ApplyTabButtonStyle(ShareTabButton, isShare);
            ApplyTabButtonStyle(SentTabButton, !isShare);
        }

        private static void ApplyTabButtonStyle(Button button, bool isActive)
        {
            button.BackgroundColor = isActive ? Color.FromArgb("#DDEBCF") : Colors.White;
            button.TextColor = isActive ? Color.FromArgb("#4F7B46") : Color.FromArgb("#66706A");
            button.BorderColor = isActive ? Color.FromArgb("#C7DAB8") : Color.FromArgb("#E2E4DD");
        }

        private async void OnRefreshClicked(object? sender, EventArgs e)
        {
            await RefreshAllAsync();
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
                System.Diagnostics.Debug.WriteLine($"CommunityPage OnSizeAllocated failed: {ex}");
            }
        }

        private void UpdateResponsiveLayout()
        {
            double width = Width;
            bool isNarrow = width > 0 && width < 430;
            int span = isNarrow ? 1 : 2;

            MyRecipesGridLayout.Span = span;
            SentPostsGridLayout.Span = span;
        }

        private static void RebindCollection(CollectionView collectionView, IReadOnlyCollection<RecipeCard> source)
        {
            collectionView.ItemsSource = null;
            collectionView.ItemsSource = source;
        }

        private void CloseShareOverlay()
        {
            ShareRecipeOverlay.IsVisible = false;
            _selectedRecipeToSend = null;
            ShareRecipeTitleLabel.Text = string.Empty;
            ShareRecipeAuthorLabel.Text = string.Empty;
        }

        private enum CommunityTab
        {
            Share,
            Sent
        }
    }
}
