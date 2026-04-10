using AppFood.Services;

namespace AppFood.Views
{
    public partial class ProfilePage : ContentPage
    {
        public ProfilePage()
        {
            InitializeComponent();
            Opacity = 0;
        }

        protected override async void OnAppearing()
        {
            base.OnAppearing();
            try
            {
                string nickname = RecipeCardMapper.Sanitize(AppSession.CurrentNickname);
                NicknameLabel.Text = $"@{(string.IsNullOrWhiteSpace(nickname) ? $"user{Math.Max(1, AppSession.CurrentUserId)}" : nickname)}";
                await MotionSystem.RevealAsync(this, MotionSystem.Standard);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ProfilePage OnAppearing failed: {ex}");
            }
        }

        private async void OnPersonalClicked(object? sender, EventArgs e)
        {
            await Navigation.PushAsync(new ProfilePersonalDataPage());
        }

        private async void OnAllergensClicked(object? sender, EventArgs e)
        {
            await Navigation.PushAsync(new ProfileAllergensPage());
        }

        private async void OnDiseasesClicked(object? sender, EventArgs e)
        {
            await Navigation.PushAsync(new ProfileDiseasesPage());
        }

        private async void OnHistoryClicked(object? sender, EventArgs e)
        {
            await Navigation.PushAsync(new ProfileHistoryPage());
        }

        private async void OnFavoritesClicked(object? sender, EventArgs e)
        {
            await Navigation.PushAsync(new ProfileFavoritesPage());
        }
    }
}
