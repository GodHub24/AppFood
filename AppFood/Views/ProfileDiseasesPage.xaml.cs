using AppFood.Services;
using AppFood.ViewModels;
using Microsoft.Maui.Controls.Shapes;

namespace AppFood.Views
{
    public partial class ProfileDiseasesPage : ContentPage
    {
        private readonly ProfileViewModel _viewModel = new();
        private readonly List<string> _diseases = new();

        public ProfileDiseasesPage()
        {
            InitializeComponent();
            Opacity = 0;
            LoadData();
        }

        protected override async void OnAppearing()
        {
            base.OnAppearing();
            try
            {
                LoadData();
                await MotionSystem.RevealAsync(this, MotionSystem.Quick);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ProfileDiseasesPage OnAppearing failed: {ex}");
            }
        }

        private void LoadData()
        {
            _diseases.Clear();
            _diseases.AddRange(AppSession.Profile.Diseases);
            Render();
        }

        private void Render()
        {
            DiseasesContainer.Children.Clear();

            if (_diseases.Count == 0)
            {
                DiseasesContainer.Children.Add(new Label
                {
                    Text = "Список заболеваний пуст.",
                    TextColor = ResourceColor("TextSecondary")
                });
                return;
            }

            foreach (string disease in _diseases)
            {
                string current = disease;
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
                    _viewModel.RemoveValue(_diseases, current);
                    SaveAndRender();
                };

                DiseasesContainer.Children.Add(new Border
                {
                    StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(12) },
                    Padding = new Thickness(10, 8),
                    Stroke = ResourceColor("StrokeSoft"),
                    StrokeThickness = 1,
                    BackgroundColor = ResourceColor("SurfaceSecondary"),
                    Content = new HorizontalStackLayout
                    {
                        Spacing = 10,
                        Children =
                        {
                            new Label
                            {
                                Text = current,
                                HorizontalOptions = LayoutOptions.Fill,
                                VerticalOptions = LayoutOptions.Center,
                                TextColor = ResourceColor("TextPrimary")
                            },
                            removeButton
                        }
                    }
                });
            }
        }

        private void OnAddClicked(object? sender, EventArgs e)
        {
            if (_viewModel.AddUniqueValue(_diseases, DiseaseEntry.Text ?? string.Empty))
            {
                DiseaseEntry.Text = string.Empty;
                SaveAndRender();
            }
        }

        private void SaveAndRender()
        {
            AppSession.SetProfile(new Models.UserProfileState
            {
                FullName = AppSession.Profile.FullName,
                Nickname = AppSession.Profile.Nickname,
                Email = AppSession.Profile.Email,
                Phone = AppSession.Profile.Phone,
                Gender = AppSession.Profile.Gender,
                Height = AppSession.Profile.Height,
                Weight = AppSession.Profile.Weight,
                Goal = AppSession.Profile.Goal,
                SportActivity = AppSession.Profile.SportActivity,
                Language = AppSession.Profile.Language,
                Allergens = AppSession.Profile.Allergens.ToList(),
                Diseases = _diseases.ToList()
            });

            Render();
        }

        private static Color ResourceColor(string key)
        {
            return (Color)Application.Current!.Resources[key];
        }
    }
}
