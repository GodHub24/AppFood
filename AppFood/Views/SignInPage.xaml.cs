using AppFood.Services;

namespace AppFood.Views
{
    public partial class SignInPage : ContentPage
    {
        private readonly ApiService _apiService = new();

        public SignInPage()
        {
            InitializeComponent();
            Opacity = 0;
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
                System.Diagnostics.Debug.WriteLine($"SignInPage animation failed: {ex}");
            }
        }

        private async void OnSignInClicked(object? sender, EventArgs e)
        {
            string login = FullNameEntry.Text?.Trim() ?? string.Empty;
            string password = PasswordEntry.Text ?? string.Empty;

            if (string.IsNullOrWhiteSpace(login) || string.IsNullOrWhiteSpace(password))
            {
                await DisplayAlertAsync("Проверка", "Введите email/никнейм/ФИО и пароль.", "ОК");
                return;
            }

            if (password.Length < 10)
            {
                await DisplayAlertAsync("Проверка", "Пароль должен содержать минимум 10 символов.", "ОК");
                return;
            }

            SignInResult result = await _apiService.SignInAsync(login, password);
            if (!result.Success)
            {
                await DisplayAlertAsync("Ошибка входа", result.Message, "ОК");
                return;
            }

            AppSession.SetCurrentUser(result.UserId, result.Nickname);
            AppSession.SetProfile(result.Profile);

            await DisplayAlertAsync(
                "Вход выполнен",
                $"{result.Message}\n\nНикнейм: {result.Nickname}",
                "ОК");

            App.SetRootPage(new AppShell());
        }

        private async void OnRegisterClicked(object? sender, EventArgs e)
        {
            await Navigation.PushAsync(new NewRegisterPage());
        }
    }
}

