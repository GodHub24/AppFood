using System.Linq;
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
            return new Window(new NavigationPage(new MainPage()));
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
