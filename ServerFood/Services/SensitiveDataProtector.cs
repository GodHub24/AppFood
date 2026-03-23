using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace ServerFood.Services
{
    public interface ISensitiveDataProtector
    {
        string Protect(string? plainText);
        string Unprotect(string? cipherText);
        string ProtectAsJson<T>(IEnumerable<T>? items);
        List<string> UnprotectJsonStringList(string? cipherText);
    }

    public sealed class SensitiveDataProtector : ISensitiveDataProtector
    {
        private readonly IDataProtector _protector;

        public SensitiveDataProtector(IDataProtectionProvider provider)
        {
            _protector = provider.CreateProtector("AppFood.Sensitive.v1");
        }

        public string Protect(string? plainText)
        {
            if (string.IsNullOrWhiteSpace(plainText))
            {
                return string.Empty;
            }

            return _protector.Protect(plainText.Trim());
        }

        public string Unprotect(string? cipherText)
        {
            if (string.IsNullOrWhiteSpace(cipherText))
            {
                return string.Empty;
            }

            try
            {
                return _protector.Unprotect(cipherText.Trim());
            }
            catch
            {
                // Backward-compatibility fallback for records created before protection was enabled.
                return cipherText.Trim();
            }
        }

        public string ProtectAsJson<T>(IEnumerable<T>? items)
        {
            string json = JsonSerializer.Serialize(items ?? Enumerable.Empty<T>());
            return Protect(json);
        }

        public List<string> UnprotectJsonStringList(string? cipherText)
        {
            try
            {
                string json = Unprotect(cipherText);
                List<string>? values = JsonSerializer.Deserialize<List<string>>(json);
                return values ?? new List<string>();
            }
            catch
            {
                return new List<string>();
            }
        }
    }
}
