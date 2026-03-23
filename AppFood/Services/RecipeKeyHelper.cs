using System.Security.Cryptography;
using System.Text;
using AppFood.Models;

namespace AppFood.Services
{
    public static class RecipeKeyHelper
    {
        public static string Build(RecipeCard recipe)
        {
            string payload = string.Join("|",
                Normalize(recipe.Title),
                Normalize(recipe.AuthorName),
                Normalize(recipe.ImageUrl),
                recipe.Calories,
                recipe.Proteins,
                recipe.Fats,
                recipe.Carbs);

            return Build(payload);
        }

        public static string Build(GeneratedRecipe recipe)
        {
            string payload = string.Join("|",
                Normalize(recipe.Title),
                Normalize(recipe.AuthorName),
                Normalize(recipe.ImageUrl),
                recipe.Calories,
                recipe.Proteins,
                recipe.Fats,
                recipe.Carbs);

            return Build(payload);
        }

        private static string Build(string payload)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(payload);
            byte[] hash = SHA256.HashData(bytes);
            StringBuilder sb = new(hash.Length * 2);
            foreach (byte value in hash)
            {
                sb.Append(value.ToString("x2"));
            }

            return sb.ToString();
        }

        private static string Normalize(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            string[] parts = value
                .Trim()
                .ToLowerInvariant()
                .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            return string.Join(' ', parts);
        }
    }
}
