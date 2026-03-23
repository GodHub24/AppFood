using System.Linq;
using AppFood.Services;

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
            Page root = AppSession.TryRestorePersistedSession()
                ? new AppShell()
                : new NavigationPage(new MainPage());

            return new Window(root);
        }

        public static void SetRootPage(Page page)
        {
            Window? window = Current?.Windows.FirstOrDefault();
            if (window is not null)
            {
                window.Page = page;
            }
        }
    }
}
