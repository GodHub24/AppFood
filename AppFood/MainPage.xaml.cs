using AppFood.Models;
using AppFood.Services;
using AppFood.Views;

namespace AppFood
{
    public partial class MainPage : ContentPage
    {
        private readonly List<OnboardingSlide> _slides = new()
        {
            new OnboardingSlide
            {
                Title = "Умная генерация рецептов",
                Description = "Подбирайте блюда под ваши цели, калории и предпочтения по продуктам.",
                ImageSource = "tab_generate.svg"
            },
            new OnboardingSlide
            {
                Title = "Фильтры под ваш стиль жизни",
                Description = "Учитывайте тренировку, витамины, макро- и микроэлементы в одном экране.",
                ImageSource = "tab_feed.svg"
            },
            new OnboardingSlide
            {
                Title = "Публикуйте блюда в ленту",
                Description = "Делитесь своими рецептами в сообществе и сохраняйте понравившиеся блюда в избранное.",
                ImageSource = "tab_community.svg"
            }
        };

        public MainPage()
        {
            InitializeComponent();
            OnboardingCarousel.ItemsSource = _slides;
            Opacity = 0;
        }

        protected override async void OnAppearing()
        {
            base.OnAppearing();
            await MotionSystem.RevealAsync(this, MotionSystem.Slow);
            await MotionSystem.PulseAsync(StartButton, 1.04, MotionSystem.Quick);
        }

        private void OnPreviousClicked(object? sender, EventArgs e)
        {
            if (OnboardingCarousel.Position > 0)
            {
                OnboardingCarousel.Position--;
            }
        }

        private async void OnNextClicked(object? sender, EventArgs e)
        {
            if (OnboardingCarousel.Position < _slides.Count - 1)
            {
                OnboardingCarousel.Position++;
                return;
            }

            await Navigation.PushAsync(new SignInPage());
        }

        private async void OnStartClicked(object? sender, EventArgs e)
        {
            await Navigation.PushAsync(new SignInPage());
        }
    }
}
