using System.Windows.Input;

namespace AppFood.Views.Controls
{
    public partial class RecipeCardView : ContentView
    {
        public static readonly BindableProperty OpenCommandProperty =
            BindableProperty.Create(nameof(OpenCommand), typeof(ICommand), typeof(RecipeCardView));

        public static readonly BindableProperty FavoriteCommandProperty =
            BindableProperty.Create(nameof(FavoriteCommand), typeof(ICommand), typeof(RecipeCardView));

        public static readonly BindableProperty ShowFavoriteButtonProperty =
            BindableProperty.Create(nameof(ShowFavoriteButton), typeof(bool), typeof(RecipeCardView), true);

        public static readonly BindableProperty SendCommandProperty =
            BindableProperty.Create(nameof(SendCommand), typeof(ICommand), typeof(RecipeCardView));

        public static readonly BindableProperty ShowSendButtonProperty =
            BindableProperty.Create(nameof(ShowSendButton), typeof(bool), typeof(RecipeCardView), false);

        public static readonly BindableProperty SendButtonTextProperty =
            BindableProperty.Create(nameof(SendButtonText), typeof(string), typeof(RecipeCardView), "➤");

        public static readonly BindableProperty PrimaryCommandProperty =
            BindableProperty.Create(nameof(PrimaryCommand), typeof(ICommand), typeof(RecipeCardView));

        public static readonly BindableProperty ShowPrimaryButtonProperty =
            BindableProperty.Create(nameof(ShowPrimaryButton), typeof(bool), typeof(RecipeCardView), false);

        public static readonly BindableProperty PrimaryButtonTextProperty =
            BindableProperty.Create(nameof(PrimaryButtonText), typeof(string), typeof(RecipeCardView), "Действие");

        public RecipeCardView()
        {
            InitializeComponent();
        }

        public ICommand? OpenCommand
        {
            get => (ICommand?)GetValue(OpenCommandProperty);
            set => SetValue(OpenCommandProperty, value);
        }

        public ICommand? FavoriteCommand
        {
            get => (ICommand?)GetValue(FavoriteCommandProperty);
            set => SetValue(FavoriteCommandProperty, value);
        }

        public bool ShowFavoriteButton
        {
            get => (bool)GetValue(ShowFavoriteButtonProperty);
            set => SetValue(ShowFavoriteButtonProperty, value);
        }

        public ICommand? SendCommand
        {
            get => (ICommand?)GetValue(SendCommandProperty);
            set => SetValue(SendCommandProperty, value);
        }

        public bool ShowSendButton
        {
            get => (bool)GetValue(ShowSendButtonProperty);
            set => SetValue(ShowSendButtonProperty, value);
        }

        public string SendButtonText
        {
            get => (string)GetValue(SendButtonTextProperty);
            set => SetValue(SendButtonTextProperty, value);
        }

        public ICommand? PrimaryCommand
        {
            get => (ICommand?)GetValue(PrimaryCommandProperty);
            set => SetValue(PrimaryCommandProperty, value);
        }

        public bool ShowPrimaryButton
        {
            get => (bool)GetValue(ShowPrimaryButtonProperty);
            set => SetValue(ShowPrimaryButtonProperty, value);
        }

        public string PrimaryButtonText
        {
            get => (string)GetValue(PrimaryButtonTextProperty);
            set => SetValue(PrimaryButtonTextProperty, value);
        }
    }
}
