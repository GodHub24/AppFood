using System.Text.Json;
using AppFood.Models;
using Microsoft.Maui.Storage;

namespace AppFood.Services
{
    public static class AppSession
    {
        private const string PersistedStateKey = "appfood.session.v1";
        private const string DefaultFridgeMode = "Не применять";

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = true
        };

        private static readonly List<GeneratedRecipe> GenerationHistoryBuffer = new();
        private static readonly List<string> FridgeProductsBuffer = new();
        private static UserProfileState _profile = new();
        private static string _fridgeUsageMode = DefaultFridgeMode;

        public static int CurrentUserId { get; private set; }
        public static string CurrentNickname { get; private set; } = string.Empty;
        public static UserProfileState Profile => _profile;
        public static bool IsAuthenticated => CurrentUserId > 0;
        public static string FridgeUsageMode => _fridgeUsageMode;

        public static IReadOnlyList<GeneratedRecipe> GenerationHistory => GenerationHistoryBuffer;
        public static IReadOnlyList<string> FridgeProducts => FridgeProductsBuffer;

        public static event Action? GenerationHistoryChanged;
        public static event Action? FridgeProductsChanged;
        public static event Action? ProfileChanged;

        public static bool TryRestorePersistedSession()
        {
            try
            {
                if (!HasPersistedTokens())
                {
                    Preferences.Default.Remove(PersistedStateKey);
                    ResetState();
                    return false;
                }

                string json = Preferences.Default.Get(PersistedStateKey, string.Empty);
                if (string.IsNullOrWhiteSpace(json))
                {
                    return false;
                }

                PersistedSessionState? state = JsonSerializer.Deserialize<PersistedSessionState>(json, JsonOptions);
                if (state is null || state.UserId <= 0)
                {
                    return false;
                }

                CurrentUserId = state.UserId;
                CurrentNickname = state.Nickname ?? string.Empty;
                _profile = state.Profile ?? new UserProfileState();
                if (string.IsNullOrWhiteSpace(_profile.Nickname))
                {
                    _profile.Nickname = CurrentNickname;
                }

                GenerationHistoryBuffer.Clear();
                if (state.GenerationHistory is not null)
                {
                    GenerationHistoryBuffer.AddRange(state.GenerationHistory);
                }

                FridgeProductsBuffer.Clear();
                if (state.FridgeProducts is not null)
                {
                    FridgeProductsBuffer.AddRange(state.FridgeProducts
                        .Where(x => !string.IsNullOrWhiteSpace(x))
                        .Select(x => x.Trim())
                        .Distinct(StringComparer.OrdinalIgnoreCase));
                }

                _fridgeUsageMode = string.IsNullOrWhiteSpace(state.FridgeUsageMode)
                    ? DefaultFridgeMode
                    : state.FridgeUsageMode;

                ProfileChanged?.Invoke();
                GenerationHistoryChanged?.Invoke();
                FridgeProductsChanged?.Invoke();
                return true;
            }
            catch
            {
                Preferences.Default.Remove(PersistedStateKey);
                ResetState();
                return false;
            }
        }

        public static async Task<bool> TryRestorePersistedSessionAsync()
        {
            try
            {
                if (!await HasPersistedTokensAsync())
                {
                    Preferences.Default.Remove(PersistedStateKey);
                    ResetState();
                    return false;
                }

                string json = Preferences.Default.Get(PersistedStateKey, string.Empty);
                if (string.IsNullOrWhiteSpace(json))
                {
                    return false;
                }

                PersistedSessionState? state = JsonSerializer.Deserialize<PersistedSessionState>(json, JsonOptions);
                if (state is null || state.UserId <= 0)
                {
                    return false;
                }

                CurrentUserId = state.UserId;
                CurrentNickname = state.Nickname ?? string.Empty;
                _profile = state.Profile ?? new UserProfileState();
                if (string.IsNullOrWhiteSpace(_profile.Nickname))
                {
                    _profile.Nickname = CurrentNickname;
                }

                GenerationHistoryBuffer.Clear();
                if (state.GenerationHistory is not null)
                {
                    GenerationHistoryBuffer.AddRange(state.GenerationHistory);
                }

                FridgeProductsBuffer.Clear();
                if (state.FridgeProducts is not null)
                {
                    FridgeProductsBuffer.AddRange(state.FridgeProducts
                        .Where(x => !string.IsNullOrWhiteSpace(x))
                        .Select(x => x.Trim())
                        .Distinct(StringComparer.OrdinalIgnoreCase));
                }

                _fridgeUsageMode = string.IsNullOrWhiteSpace(state.FridgeUsageMode)
                    ? DefaultFridgeMode
                    : state.FridgeUsageMode;

                ProfileChanged?.Invoke();
                GenerationHistoryChanged?.Invoke();
                FridgeProductsChanged?.Invoke();
                return true;
            }
            catch
            {
                Preferences.Default.Remove(PersistedStateKey);
                ResetState();
                return false;
            }
        }

        public static void SetCurrentUser(int userId, string nickname)
        {
            CurrentUserId = userId;
            CurrentNickname = nickname;
            _profile.Nickname = nickname;
            PersistState();
            ProfileChanged?.Invoke();
        }

        public static void SetProfile(UserProfileState profile)
        {
            _profile = new UserProfileState
            {
                FullName = profile.FullName,
                Nickname = string.IsNullOrWhiteSpace(profile.Nickname) ? CurrentNickname : profile.Nickname,
                Email = profile.Email,
                Phone = profile.Phone,
                Gender = profile.Gender,
                Height = profile.Height,
                Weight = profile.Weight,
                Goal = profile.Goal,
                SportActivity = profile.SportActivity,
                Language = profile.Language,
                Allergens = profile.Allergens
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList(),
                Diseases = profile.Diseases
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList()
            };

            if (!string.IsNullOrWhiteSpace(_profile.Nickname))
            {
                CurrentNickname = _profile.Nickname;
            }

            PersistState();
            ProfileChanged?.Invoke();
        }

        public static void AddGeneratedRecipe(GeneratedRecipe recipe)
        {
            GenerationHistoryBuffer.Insert(0, recipe);
            PersistState();
            GenerationHistoryChanged?.Invoke();
        }

        public static void SetFridgeProducts(IEnumerable<string> products)
        {
            FridgeProductsBuffer.Clear();

            foreach (string product in products
                         .Select(x => x.Trim())
                         .Where(x => !string.IsNullOrWhiteSpace(x))
                         .Distinct(StringComparer.OrdinalIgnoreCase))
            {
                FridgeProductsBuffer.Add(product);
            }

            PersistState();
            FridgeProductsChanged?.Invoke();
        }

        public static void AddFridgeProduct(string product)
        {
            string value = product.Trim();
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            if (FridgeProductsBuffer.Any(x => x.Equals(value, StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }

            FridgeProductsBuffer.Add(value);
            PersistState();
            FridgeProductsChanged?.Invoke();
        }

        public static void SetFridgeUsageMode(string mode)
        {
            _fridgeUsageMode = string.IsNullOrWhiteSpace(mode) ? DefaultFridgeMode : mode.Trim();
            PersistState();
            FridgeProductsChanged?.Invoke();
        }

        public static void RemoveFridgeProduct(string product)
        {
            FridgeProductsBuffer.RemoveAll(x => x.Equals(product, StringComparison.OrdinalIgnoreCase));
            PersistState();
            FridgeProductsChanged?.Invoke();
        }

        public static void ClearSession()
        {
            Preferences.Default.Remove(PersistedStateKey);
            _ = AuthTokenStore.ClearAsync();
            ResetState();
            ProfileChanged?.Invoke();
            GenerationHistoryChanged?.Invoke();
            FridgeProductsChanged?.Invoke();
        }

        private static void PersistState()
        {
            PersistedSessionState state = new()
            {
                UserId = CurrentUserId,
                Nickname = CurrentNickname,
                Profile = _profile,
                GenerationHistory = GenerationHistoryBuffer.ToList(),
                FridgeProducts = FridgeProductsBuffer.ToList(),
                FridgeUsageMode = _fridgeUsageMode
            };

            string json = JsonSerializer.Serialize(state, JsonOptions);
            Preferences.Default.Set(PersistedStateKey, json);
        }

        private static void ResetState()
        {
            CurrentUserId = 0;
            CurrentNickname = string.Empty;
            _profile = new UserProfileState();
            GenerationHistoryBuffer.Clear();
            FridgeProductsBuffer.Clear();
            _fridgeUsageMode = DefaultFridgeMode;
        }

        private static bool HasPersistedTokens()
        {
            try
            {
                string accessToken = AuthTokenStore.GetAccessTokenAsync().GetAwaiter().GetResult();
                string refreshToken = AuthTokenStore.GetRefreshTokenAsync().GetAwaiter().GetResult();
                DateTime? refreshExpiresAtUtc = AuthTokenStore.GetRefreshTokenExpiresAtUtcAsync().GetAwaiter().GetResult();

                if (string.IsNullOrWhiteSpace(accessToken) || string.IsNullOrWhiteSpace(refreshToken))
                {
                    return false;
                }

                if (!refreshExpiresAtUtc.HasValue || refreshExpiresAtUtc.Value <= DateTime.UtcNow)
                {
                    _ = AuthTokenStore.ClearAsync();
                    return false;
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        private static async Task<bool> HasPersistedTokensAsync()
        {
            try
            {
                string accessToken = await AuthTokenStore.GetAccessTokenAsync();
                string refreshToken = await AuthTokenStore.GetRefreshTokenAsync();
                DateTime? refreshExpiresAtUtc = await AuthTokenStore.GetRefreshTokenExpiresAtUtcAsync();

                if (string.IsNullOrWhiteSpace(accessToken) || string.IsNullOrWhiteSpace(refreshToken))
                {
                    return false;
                }

                if (!refreshExpiresAtUtc.HasValue || refreshExpiresAtUtc.Value <= DateTime.UtcNow)
                {
                    await AuthTokenStore.ClearAsync();
                    return false;
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        private sealed class PersistedSessionState
        {
            public int UserId { get; set; }
            public string Nickname { get; set; } = string.Empty;
            public UserProfileState Profile { get; set; } = new();
            public List<GeneratedRecipe> GenerationHistory { get; set; } = new();
            public List<string> FridgeProducts { get; set; } = new();
            public string FridgeUsageMode { get; set; } = DefaultFridgeMode;
        }
    }
}
