using System.Security.Cryptography;
using System.Text;
using ServerFood.DTOs;

namespace ServerFood.Helpers
{
    public static class RecipeKeyBuilder
    {
        public static string Build(GeneratedRecipeDto recipe)
        {
            string payload = string.Join("|",
                Normalize(recipe.Title),
                Normalize(recipe.AuthorName),
                Normalize(recipe.ImageUrl),
                recipe.Calories,
                recipe.Proteins,
                recipe.Fats,
                recipe.Carbs);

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
