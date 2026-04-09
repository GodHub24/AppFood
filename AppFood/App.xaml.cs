using System.Linq;
using AppFood.Services;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;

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
            if (MainThread.IsMainThread)
            {
                Window? window = Current?.Windows.FirstOrDefault();
                if (window is not null)
                {
                    window.Page = page;
                }

                return;
            }

            MainThread.BeginInvokeOnMainThread(() =>
            {
                Window? window = Current?.Windows.FirstOrDefault();
                if (window is not null)
                {
                    window.Page = page;
                }
            });
        }

        public static Task SetRootPageAsync(Page page)
        {
            return MainThread.InvokeOnMainThreadAsync(() =>
            {
                Window? window = Current?.Windows.FirstOrDefault();
                if (window is null)
                {
                    throw new InvalidOperationException("Active app window is not available.");
                }

                window.Page = page;
            });
        }

        private static async Task TryRestoreSessionAndSwitchRootAsync(Window window)
        {
            try
            {
                bool restored = await AppSession.TryRestorePersistedSessionAsync();
                if (!restored)
                {
                    return;
                }

                MainThread.BeginInvokeOnMainThread(() =>
                {
                    try
                    {
                        window.Page = new AppShell();
                    }
                    catch (Exception shellEx)
                    {
                        System.Diagnostics.Debug.WriteLine($"AppShell init failed, fallback to MainPage: {shellEx}");
                        AppSession.ClearSession();
                        window.Page = new NavigationPage(new MainPage());
                    }
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Session restore failed: {ex}");
                AppSession.ClearSession();
                MainThread.BeginInvokeOnMainThread(() => { window.Page = new NavigationPage(new MainPage()); });
            }
        }
    }
}
