using System.Linq;
using AppFood.Services;
using Microsoft.Maui.ApplicationModel;

namespace AppFood
{
    public partial class App : Application
    {
        public App()
        {
            InitializeComponent();
        }

        protected override Window CreateWindow(IActivationState? activationState)
        {
            Window window = new(new NavigationPage(new MainPage()));
            _ = TryRestoreSessionAndSwitchRootAsync(window);
            return window;
        }

        public static void SetRootPage(Page page)
        {
            Window? window = Current?.Windows.FirstOrDefault();
            if (window is not null)
            {
                window.Page = page;
            }
        }

        private static async Task TryRestoreSessionAndSwitchRootAsync(Window window)
        {
            bool restored = await AppSession.TryRestorePersistedSessionAsync();
            if (!restored)
            {
                return;
            }

            MainThread.BeginInvokeOnMainThread(() => { window.Page = new AppShell(); });
        }
    }
}
