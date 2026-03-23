using AppFood.Models;
using AppFood.Services;

namespace AppFood.ViewModels
{
    public sealed class ProfileViewModel
    {
        public IReadOnlyList<string> GenderOptions { get; } = new[] { "Мужской", "Женский", "Не указывать" };
        public IReadOnlyList<string> GoalOptions { get; } = new[] { "Нет цели", "Похудение", "Набор массы", "Поддержание формы", "Здоровое питание" };
        public IReadOnlyList<string> ActivityOptions { get; } = new[] { "Без спорта", "1-2 тренировки в неделю", "3-4 тренировки в неделю", "5+ тренировок в неделю" };
        public IReadOnlyList<string> LanguageOptions { get; } = new[] { "Русский", "English" };

        public UserProfileState LoadProfile()
        {
            return AppSession.Profile;
        }

        public IReadOnlyList<GeneratedRecipe> GetHistory()
        {
            return AppSession.GenerationHistory;
        }

        public bool AddUniqueValue(List<string> list, string rawValue)
        {
            string value = rawValue.Trim();
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            if (list.Any(x => x.Equals(value, StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            list.Add(value);
            return true;
        }

        public bool RemoveValue(List<string> list, string value)
        {
            return list.Remove(value);
        }

        public void SaveProfile(UserProfileState profile)
        {
            AppSession.SetProfile(profile);
        }

        public static RecipeCard ToRecipeCard(GeneratedRecipe recipe)
        {
            return RecipeCardMapper.FromGeneratedRecipe(recipe);
        }
    }
}
