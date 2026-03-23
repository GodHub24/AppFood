using Microsoft.Maui.Storage;

namespace AppFood.Services
{
    public static class AuthTokenStore
    {
        private const string AccessTokenKey = "appfood.auth.access_token";
        private const string AccessTokenExpiresAtKey = "appfood.auth.access_expires_at_utc";
        private const string RefreshTokenKey = "appfood.auth.refresh_token";
        private const string RefreshTokenExpiresAtKey = "appfood.auth.refresh_expires_at_utc";

        public static async Task SaveAsync(TokenPayload? tokens)
        {
            if (tokens is null ||
                string.IsNullOrWhiteSpace(tokens.AccessToken) ||
                string.IsNullOrWhiteSpace(tokens.RefreshToken))
            {
                await ClearAsync();
                return;
            }

            await SecureStorage.Default.SetAsync(AccessTokenKey, tokens.AccessToken);
            await SecureStorage.Default.SetAsync(AccessTokenExpiresAtKey, tokens.AccessTokenExpiresAtUtc.ToUniversalTime().ToString("O"));
            await SecureStorage.Default.SetAsync(RefreshTokenKey, tokens.RefreshToken);
            await SecureStorage.Default.SetAsync(RefreshTokenExpiresAtKey, tokens.RefreshTokenExpiresAtUtc.ToUniversalTime().ToString("O"));
        }

        public static async Task<string> GetAccessTokenAsync()
        {
            return await SecureStorage.Default.GetAsync(AccessTokenKey) ?? string.Empty;
        }

        public static async Task<string> GetRefreshTokenAsync()
        {
            return await SecureStorage.Default.GetAsync(RefreshTokenKey) ?? string.Empty;
        }

        public static async Task<DateTime?> GetAccessTokenExpiresAtUtcAsync()
        {
            string? raw = await SecureStorage.Default.GetAsync(AccessTokenExpiresAtKey);
            if (DateTime.TryParse(raw, out DateTime expiresAt))
            {
                return expiresAt.ToUniversalTime();
            }

            return null;
        }

        public static async Task<DateTime?> GetRefreshTokenExpiresAtUtcAsync()
        {
            string? raw = await SecureStorage.Default.GetAsync(RefreshTokenExpiresAtKey);
            if (DateTime.TryParse(raw, out DateTime expiresAt))
            {
                return expiresAt.ToUniversalTime();
            }

            return null;
        }

        public static async Task ClearAsync()
        {
            SecureStorage.Default.Remove(AccessTokenKey);
            SecureStorage.Default.Remove(AccessTokenExpiresAtKey);
            SecureStorage.Default.Remove(RefreshTokenKey);
            SecureStorage.Default.Remove(RefreshTokenExpiresAtKey);
            await Task.CompletedTask;
        }
    }
}
