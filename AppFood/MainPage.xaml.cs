using AppFood.Services;
using AppFood.Views;

namespace AppFood
{
    public partial class MainPage : ContentPage
    {
        public MainPage()
        {
            InitializeComponent();
            Opacity = 0;
        }

        protected override async void OnAppearing()
        {
            base.OnAppearing();
            await MotionSystem.RevealAsync(this, MotionSystem.Slow);
            await MotionSystem.PulseAsync(StartButton, 1.04, MotionSystem.Quick);
        }

        private async void OnStartClicked(object? sender, EventArgs e)
        {
            await Navigation.PushAsync(new SignInPage());
        }
    }
}
