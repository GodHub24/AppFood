using ServerFood.Helpers;

namespace ServerFood.Tests;

public sealed class InputSanitizerTests
{
    [Theory]
    [InlineData("https://example.com/image.png", true)]
    [InlineData("http://192.168.1.10/image.png", false)]
    [InlineData("http://localhost/image.png", false)]
    [InlineData("file:///etc/passwd", false)]
    [InlineData("http://169.254.10.10/image.png", false)]
    [InlineData("http://[fe80::1]/image.png", false)]
    [InlineData("http://[fc00::1234]/image.png", false)]
    [InlineData("http://api.localhost/image.png", false)]
    public void TryGetSafeHttpUri_ValidatesExpectedCases(string url, bool expected)
    {
        bool actual = InputSanitizer.TryGetSafeHttpUri(url, out _);
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("https://cdn.example.com/image.jpg", true)]
    [InlineData("/images/recipe/photo.jpg", true)]
    [InlineData("/images/../secrets.txt", false)]
    [InlineData("http://example.com/plain-http.jpg", false)]
    [InlineData("javascript:alert(1)", false)]
    public void TryNormalizePublicImageReference_ValidatesExpectedCases(string raw, bool expected)
    {
        bool actual = InputSanitizer.TryNormalizePublicImageReference(raw, out _);
        Assert.Equal(expected, actual);
    }
}
