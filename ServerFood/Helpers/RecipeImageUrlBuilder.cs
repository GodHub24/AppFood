using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ServerFood.Helpers
{
    public static class RecipeImageUrlBuilder
    {
        private static readonly Regex LatinTokenRegex = new(@"[a-z][a-z0-9\-]{2,}", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly (string Needle, string Keyword)[] KeywordHints =
        {
            ("куриц", "chicken"),
            ("индейк", "turkey"),
            ("говяд", "beef"),
            ("свин", "pork"),
            ("рыб", "fish"),
            ("лосос", "salmon"),
            ("тунц", "tuna"),
            ("кревет", "shrimp"),
            ("яйц", "egg"),
            ("сыр", "cheese"),
            ("молок", "milk"),
            ("томат", "tomato"),
            ("помидор", "tomato"),
            ("огур", "cucumber"),
            ("картоф", "potato"),
            ("рис", "rice"),
            ("паст", "pasta"),
            ("макарон", "pasta"),
            ("лапш", "noodles"),
            ("гриб", "mushroom"),
            ("шампинь", "mushroom"),
            ("лук", "onion"),
            ("чеснок", "garlic"),
            ("морков", "carrot"),
            ("перец", "pepper"),
            ("броккол", "broccoli"),
            ("авокад", "avocado"),
            ("салат", "salad"),
            ("суп", "soup"),
            ("борщ", "soup"),
            ("стейк", "steak"),
            ("котлет", "cutlet"),
            ("десерт", "dessert"),
            ("торт", "cake"),
            ("пирог", "pie"),
            ("выпечк", "bakery"),
            ("смуси", "smoothie"),
            ("коктейл", "drink"),
            ("напит", "drink")
        };

        public static string BuildUrl(string? dishName, string? ingredients, string? query = null)
        {
            return BuildUrl(dishName, SplitList(ingredients), query);
        }

        public static string BuildUrl(string? dishName, IEnumerable<string>? ingredients, string? query = null)
        {
            string normalizedDish = InputSanitizer.Clean(dishName, 160);
            List<string> normalizedIngredients = InputSanitizer.CleanList(ingredients, maxItems: 20, maxItemLength: 80);
            string normalizedQuery = InputSanitizer.Clean(query, 220);

            string source = string.Join(
                ", ",
                new[] { normalizedDish, normalizedQuery, string.Join(", ", normalizedIngredients) }
                    .Where(value => !string.IsNullOrWhiteSpace(value)));

            if (string.IsNullOrWhiteSpace(source))
            {
                return BuildPicsumFallback("delvian-recipe");
            }

            HashSet<string> keywords = new(StringComparer.OrdinalIgnoreCase)
            {
                "food",
                "recipe"
            };

            string lower = source.ToLowerInvariant();
            foreach ((string needle, string keyword) in KeywordHints)
            {
                if (lower.Contains(needle, StringComparison.Ordinal))
                {
                    keywords.Add(keyword);
                }
            }

            foreach (Match match in LatinTokenRegex.Matches(lower))
            {
                keywords.Add(match.Value.ToLowerInvariant());
                if (keywords.Count >= 9)
                {
                    break;
                }
            }

            List<string> selected = keywords
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Take(8)
                .ToList();

            if (selected.Count == 0)
            {
                return BuildPicsumFallback(source);
            }

            string tagPath = string.Join(",", selected.Select(Uri.EscapeDataString));
            int lockSeed = ComputeStableSeed(source);
            return $"https://loremflickr.com/1024/768/{tagPath}/all?lock={lockSeed}";
        }

        private static int ComputeStableSeed(string source)
        {
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(source));
            int seed = BitConverter.ToInt32(hash, 0);
            return seed == int.MinValue ? int.MaxValue : Math.Abs(seed);
        }

        private static string BuildPicsumFallback(string source)
        {
            string safeSeed = string.IsNullOrWhiteSpace(source)
                ? "delvian-recipe"
                : source.Trim().ToLowerInvariant();

            return $"https://picsum.photos/seed/{Uri.EscapeDataString(safeSeed.Replace(' ', '-'))}/1024/768";
        }

        private static IEnumerable<string> SplitList(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return Array.Empty<string>();
            }

            return raw
                .Split(new[] { ',', ';', '\n', '\r', '|' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(value => value.Trim());
        }
    }
}
