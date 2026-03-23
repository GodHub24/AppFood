using ServerFood.Helpers;

namespace ServerFood.Tests;

public sealed class AppPathsTests
{
    [Fact]
    public void RootDirectory_FallsBack_WhenEnvPathIsInvalid()
    {
        string? original = Environment.GetEnvironmentVariable("APPFOOD_STORAGE_ROOT");

        try
        {
            Environment.SetEnvironmentVariable("APPFOOD_STORAGE_ROOT", "?:\\invalid\\path");
            string root = AppPaths.RootDirectory;

            Assert.False(string.IsNullOrWhiteSpace(root));
            Assert.DoesNotContain('?', root);
        }
        finally
        {
            Environment.SetEnvironmentVariable("APPFOOD_STORAGE_ROOT", original);
        }
    }
}
