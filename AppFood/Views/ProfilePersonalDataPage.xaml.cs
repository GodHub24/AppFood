using AppFood.Models;
using AppFood.Services;
using AppFood.ViewModels;

namespace AppFood.Views
{
    public partial class ProfilePersonalDataPage : ContentPage
    {
        private readonly ProfileViewModel _viewModel = new();

        public ProfilePersonalDataPage()
        {
            InitializeComponent();
            Opacity = 0;
            ConfigurePickers();
            LoadProfile();
        }

        protected override async void OnAppearing()
        {
            base.OnAppearing();
            try
            {
                LoadProfile();
                await MotionSystem.RevealAsync(this, MotionSystem.Quick);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ProfilePersonalDataPage OnAppearing failed: {ex}");
            }
        }

        private void ConfigurePickers()
        {
            GenderPicker.ItemsSource = _viewModel.GenderOptions.ToList();
            GoalPicker.ItemsSource = _viewModel.GoalOptions.ToList();
            ActivityPicker.ItemsSource = _viewModel.ActivityOptions.ToList();
            LanguagePicker.ItemsSource = _viewModel.LanguageOptions.ToList();
        }

        private void LoadProfile()
        {
            UserProfileState profile = AppSession.Profile;

            FullNameEntry.Text = profile.FullName;
            EmailEntry.Text = profile.Email;
            PhoneEntry.Text = profile.Phone;
            HeightEntry.Text = profile.Height > 0 ? profile.Height.ToString() : string.Empty;
            WeightEntry.Text = profile.Weight > 0 ? profile.Weight.ToString() : string.Empty;

            SetPickerSelection(GenderPicker, profile.Gender, "Не указывать");
            SetPickerSelection(GoalPicker, profile.Goal, "Нет цели");
            SetPickerSelection(ActivityPicker, profile.SportActivity, "Без спорта");
            SetPickerSelection(LanguagePicker, profile.Language, "Русский");
        }

        private static void SetPickerSelection(Picker picker, string? value, string fallback)
        {
            string selected = string.IsNullOrWhiteSpace(value) ? fallback : value;
            int index = picker.ItemsSource is List<string> items
                ? items.FindIndex(x => x.Equals(selected, StringComparison.OrdinalIgnoreCase))
                : -1;

            picker.SelectedIndex = index >= 0 ? index : 0;
        }

        private async void OnSaveClicked(object? sender, EventArgs e)
        {
            if (!int.TryParse(HeightEntry.Text, out int height))
            {
                height = 0;
            }

            if (!int.TryParse(WeightEntry.Text, out int weight))
            {
                weight = 0;
            }

            UserProfileState current = AppSession.Profile;
            UserProfileState updated = new()
            {
                FullName = FullNameEntry.Text?.Trim() ?? string.Empty,
                Nickname = string.IsNullOrWhiteSpace(current.Nickname) ? AppSession.CurrentNickname : current.Nickname,
                Email = EmailEntry.Text?.Trim() ?? string.Empty,
                Phone = PhoneEntry.Text?.Trim() ?? string.Empty,
                Gender = GenderPicker.SelectedItem?.ToString() ?? "Не указывать",
                Height = height,
                Weight = weight,
                Goal = GoalPicker.SelectedItem?.ToString() ?? "Нет цели",
                SportActivity = ActivityPicker.SelectedItem?.ToString() ?? "Без спорта",
                Language = LanguagePicker.SelectedItem?.ToString() ?? "Русский",
                Allergens = current.Allergens.ToList(),
                Diseases = current.Diseases.ToList()
            };

            _viewModel.SaveProfile(updated);
            await DisplayAlertAsync("Сохранено", "Личные данные обновлены.", "ОК");
        }
    }
}
