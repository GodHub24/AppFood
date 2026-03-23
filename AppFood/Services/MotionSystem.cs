namespace AppFood.Services
{
    public static class MotionSystem
    {
        public const uint Quick = 150;
        public const uint Standard = 210;
        public const uint Slow = 260;

        public static readonly Easing RevealEasing = Easing.CubicOut;
        public static readonly Easing PulseEasing = Easing.SinInOut;

        public static async Task RevealAsync(VisualElement view, uint duration = Standard)
        {
            view.Opacity = 0;
            await view.FadeToAsync(1, duration, RevealEasing);
        }

        public static async Task PulseAsync(VisualElement view, double scale = 1.035, uint duration = Quick)
        {
            await view.ScaleToAsync(scale, duration, PulseEasing);
            await view.ScaleToAsync(1, duration, PulseEasing);
        }
    }
}
