using System.Text.RegularExpressions;
using AppFood.Models;
using AppFood.Services;
using Microsoft.Maui.Controls.Shapes;

namespace AppFood.Views
{
    public partial class NewRegisterPage : ContentPage
    {
        private readonly ApiService _apiService = new();

        private readonly List<string> _diseases = new();
        private readonly List<string> _allergens = new();
        private bool _isSubmitting;

        private static readonly Regex NicknameRegex = new("^[\\p{L}\\p{N}_]{3,20}$", RegexOptions.Compiled);
        private static readonly Regex StrongPasswordRegex = new(
            @"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^a-zA-Z\d]).{10,128}$",
            RegexOptions.Compiled);

        public NewRegisterPage()
        {
            InitializeComponent();
            ConfigurePickers();
            Opacity = 0;

            BirthDatePicker.MaximumDate = DateTime.Today;
            BirthDatePicker.Date = DateTime.Today.AddYears(-18);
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
                System.Diagnostics.Debug.WriteLine($"NewRegisterPage animation failed: {ex}");
            }
        }

        private void ConfigurePickers()
        {
            GenderPicker.ItemsSource = new List<string>
            {
                "Мужской",
                "Женский",
                "Не указывать"
            };
            GenderPicker.SelectedIndex = 0;

            GoalPicker.ItemsSource = new List<string>
            {
                "Нет цели",
                "Похудение",
                "Набор массы",
                "Поддержание формы",
                "Здоровое питание"
            };
            GoalPicker.SelectedIndex = 0;

            ActivityPicker.ItemsSource = new List<string>
            {
                "Без спорта",
                "1-2 тренировки в неделю",
                "3-4 тренировки в неделю",
                "5+ тренировок в неделю"
            };
            ActivityPicker.SelectedIndex = 0;
        }

        private void OnAddDiseaseClicked(object? sender, EventArgs e)
        {
            string value = DiseaseEntry.Text?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            if (_diseases.Any(x => x.Equals(value, StringComparison.OrdinalIgnoreCase)))
            {
                DiseaseEntry.Text = string.Empty;
                return;
            }

            _diseases.Add(value);
            DiseaseEntry.Text = string.Empty;
            RenderDiseaseChips();
        }

        private void OnAddAllergenClicked(object? sender, EventArgs e)
        {
            string value = AllergenEntry.Text?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            if (_allergens.Any(x => x.Equals(value, StringComparison.OrdinalIgnoreCase)))
            {
                AllergenEntry.Text = string.Empty;
                return;
            }

            _allergens.Add(value);
            AllergenEntry.Text = string.Empty;
            RenderAllergenChips();
        }

        private void RenderDiseaseChips()
        {
            DiseasesContainer.Children.Clear();

            foreach (string disease in _diseases)
            {
                string currentDisease = disease;

                Button removeButton = new()
                {
                    Text = "Убрать",
                    FontSize = 12,
                    Padding = new Thickness(10, 4),
                    CornerRadius = 10,
                    BackgroundColor = ResourceColor("AccentGreen"),
                    TextColor = ResourceColor("ButtonPrimaryText"),
                    BorderColor = ResourceColor("PrimaryButtonBorder"),
                    BorderWidth = 1
                };

                removeButton.Clicked += (_, _) =>
                {
                    _diseases.Remove(currentDisease);
                    RenderDiseaseChips();
                };

                HorizontalStackLayout row = new()
                {
                    Spacing = 10,
                    Padding = new Thickness(12, 8),
                    BackgroundColor = ResourceColor("SurfaceSecondary"),
                    Children =
                    {
                        new Label
                        {
                            Text = currentDisease,
                            VerticalOptions = LayoutOptions.Center,
                            HorizontalOptions = LayoutOptions.Fill,
                            TextColor = ResourceColor("TextPrimary")
                        },
                        removeButton
                    }
                };

                DiseasesContainer.Children.Add(new Border
                {
                    Padding = 0,
                    Margin = new Thickness(0, 6, 0, 0),
                    Stroke = ResourceColor("StrokeSoft"),
                    StrokeThickness = 1,
                    StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(14) },
                    BackgroundColor = ResourceColor("SurfaceSecondary"),
                    Content = row
                });
            }
        }

        private void RenderAllergenChips()
        {
            AllergensContainer.Children.Clear();

            foreach (string allergen in _allergens)
            {
                string currentAllergen = allergen;

                Button removeButton = new()
                {
                    Text = "Убрать",
                    FontSize = 12,
                    Padding = new Thickness(10, 4),
                    CornerRadius = 10,
                    BackgroundColor = ResourceColor("AccentGreen"),
                    TextColor = ResourceColor("ButtonPrimaryText"),
                    BorderColor = ResourceColor("PrimaryButtonBorder"),
                    BorderWidth = 1
                };

                removeButton.Clicked += (_, _) =>
                {
                    _allergens.Remove(currentAllergen);
                    RenderAllergenChips();
                };

                HorizontalStackLayout row = new()
                {
                    Spacing = 10,
                    Padding = new Thickness(12, 8),
                    BackgroundColor = ResourceColor("SurfaceSecondary"),
                    Children =
                    {
                        new Label
                        {
                            Text = currentAllergen,
                            VerticalOptions = LayoutOptions.Center,
                            HorizontalOptions = LayoutOptions.Fill,
                            TextColor = ResourceColor("TextPrimary")
                        },
                        removeButton
                    }
                };

                AllergensContainer.Children.Add(new Border
                {
                    Padding = 0,
                    Margin = new Thickness(0, 6, 0, 0),
                    Stroke = ResourceColor("StrokeSoft"),
                    StrokeThickness = 1,
                    StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(14) },
                    BackgroundColor = ResourceColor("SurfaceSecondary"),
                    Content = row
                });
            }
        }

        private async void OnContinueClicked(object? sender, EventArgs e)
        {
            if (_isSubmitting)
            {
                return;
            }

            try
            {
                SetRegistrationBusy(true);

                if (string.IsNullOrWhiteSpace(NicknameEntry.Text) ||
                    string.IsNullOrWhiteSpace(FullNameEntry.Text) ||
                    string.IsNullOrWhiteSpace(PhoneEntry.Text) ||
                    string.IsNullOrWhiteSpace(EmailEntry.Text) ||
                    string.IsNullOrWhiteSpace(PasswordEntry.Text) ||
                    string.IsNullOrWhiteSpace(ConfirmPasswordEntry.Text))
                {
                    await DisplayAlertAsync("Проверка", "Заполните никнейм, ФИО, телефон, почту и пароль.", "ОК");
                    return;
                }

                string nickname = NicknameEntry.Text.Trim();
                if (!NicknameRegex.IsMatch(nickname))
                {
                    await DisplayAlertAsync("Проверка", "Никнейм: 3-20 символов, только буквы, цифры и _.", "ОК");
                    return;
                }

                string email = EmailEntry.Text.Trim();
                if (!email.Contains('@'))
                {
                    await DisplayAlertAsync("Проверка", "Введите корректную почту.", "ОК");
                    return;
                }

                if (!int.TryParse(HeightEntry.Text, out int height) || height <= 0)
                {
                    await DisplayAlertAsync("Проверка", "Введите корректный рост.", "ОК");
                    return;
                }

                if (!int.TryParse(WeightEntry.Text, out int weight) || weight <= 0)
                {
                    await DisplayAlertAsync("Проверка", "Введите корректный вес.", "ОК");
                    return;
                }

                string password = PasswordEntry.Text ?? string.Empty;
                string confirmPassword = ConfirmPasswordEntry.Text ?? string.Empty;
                if (!string.Equals(password, confirmPassword, StringComparison.Ordinal))
                {
                    await DisplayAlertAsync("Проверка", "Пароли не совпадают.", "ОК");
                    return;
                }

                if (password.Length < 10)
                {
                    await DisplayAlertAsync("Проверка", "Пароль должен содержать минимум 10 символов.", "ОК");
                    return;
                }

                if (!StrongPasswordRegex.IsMatch(password))
                {
                    await DisplayAlertAsync(
                        "Проверка",
                        "Пароль должен содержать: заглавную и строчную букву, цифру и спецсимвол (например #).",
                        "ОК");
                    return;
                }

                UserRegistrationDto newUser = new()
                {
                    FullName = FullNameEntry.Text.Trim(),
                    Nickname = nickname,
                    Gender = GenderPicker.SelectedItem?.ToString() ?? "Не указывать",
                    BirthDate = BirthDatePicker.Date.GetValueOrDefault(DateTime.Today),
                    Phone = PhoneEntry.Text.Trim(),
                    Email = email,
                    Password = password,
                    ConfirmPassword = confirmPassword,
                    Height = height,
                    Weight = weight,
                    Goal = GoalPicker.SelectedItem?.ToString() ?? "Нет цели",
                    SportActivity = ActivityPicker.SelectedItem?.ToString() ?? "Без спорта",
                    ReceiveAds = ReceiveAdsCheckBox.IsChecked,
                    Diseases = _diseases.ToList(),
                    Allergens = _allergens.ToList()
                };

                RegisterResult result = await _apiService.RegisterUserAsync(newUser);

                if (!result.Success)
                {
                    await DisplayAlertAsync("Ошибка регистрации", result.Message, "ОК");
                    return;
                }

                AppSession.SetCurrentUser(result.UserId, result.Nickname);
                AppSession.SetProfile(new UserProfileState
                {
                    FullName = newUser.FullName,
                    Nickname = result.Nickname,
                    Email = newUser.Email,
                    Phone = newUser.Phone,
                    Gender = newUser.Gender,
                    Height = newUser.Height,
                    Weight = newUser.Weight,
                    Goal = newUser.Goal,
                    SportActivity = newUser.SportActivity,
                    Language = "Русский",
                    Allergens = newUser.Allergens.ToList(),
                    Diseases = newUser.Diseases.ToList()
                });

                await DisplayAlertAsync(
                    "Регистрация завершена",
                    $"{result.Message}\n\nНикнейм: {result.Nickname}",
                    "ОК");

                App.SetRootPage(new AppShell());
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Registration flow failed: {ex}");
                await DisplayAlertAsync(
                    "Ошибка регистрации",
                    "Не удалось завершить регистрацию. Проверьте сеть и повторите попытку.",
                    "ОК");
            }
            finally
            {
                SetRegistrationBusy(false);
            }
        }

        private async void OnGoToSignInClicked(object? sender, EventArgs e)
        {
            await Navigation.PushAsync(new SignInPage());
        }

        private static Color ResourceColor(string key)
        {
            return (Color)Application.Current!.Resources[key];
        }

        private void SetRegistrationBusy(bool isBusy)
        {
            _isSubmitting = isBusy;
            ContinueButton.IsEnabled = !isBusy;
            ContinueButton.Text = isBusy ? "Отправка..." : "Продолжить";
            RegisterBusyIndicator.IsVisible = isBusy;
            RegisterBusyIndicator.IsRunning = isBusy;
        }
    }
}

