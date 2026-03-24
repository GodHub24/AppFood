using ServerFood.Helpers;

namespace ServerFood.Tests;

public sealed class AppPathsTests
{
    [Fact]
    public void RootDirectory_FallsBack_WhenEnvPathIsInvalid()
    {
        string? original = Environment.GetEnvironmentVariable("APPFOOD_STORAGE_ROOT");
        string expectedFallback = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AppFood");

        try
        {
            Environment.SetEnvironmentVariable("APPFOOD_STORAGE_ROOT", GetUnusableStorageRoot());
            string root = AppPaths.RootDirectory;

            Assert.False(string.IsNullOrWhiteSpace(root));
            Assert.Equal(expectedFallback, root);
        }
        finally
        {
            Environment.SetEnvironmentVariable("APPFOOD_STORAGE_ROOT", original);
        }
    }

    private static string GetUnusableStorageRoot()
    {
        if (OperatingSystem.IsWindows())
        {
            // Invalid character on Windows.
            return "C:\\invalid|path";
        }

        if (OperatingSystem.IsLinux())
        {
            // /proc does not allow creating arbitrary folders/files.
            return "/proc/appfood-denied";
        }

        if (OperatingSystem.IsMacOS())
        {
            // System root is read-only in normal runtime contexts.
            return "/System/appfood-denied";
        }

        return Path.Combine(Path.GetPathRoot(Environment.CurrentDirectory) ?? "/", "appfood-denied");
    }
}
