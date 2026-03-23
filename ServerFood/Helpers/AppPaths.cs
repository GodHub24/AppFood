namespace ServerFood.Helpers
{
    public static class AppPaths
    {
        public static string RootDirectory
        {
            get
            {
                string? fromEnv = Environment.GetEnvironmentVariable("APPFOOD_STORAGE_ROOT");
                if (!string.IsNullOrWhiteSpace(fromEnv))
                {
                    string candidate = fromEnv.Trim();
                    if (CanUseDirectory(candidate))
                    {
                        return candidate;
                    }
                }

                string fallback = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "AppFood");

                Directory.CreateDirectory(fallback);
                return fallback;
            }
        }

        public static string DatabasePath => Path.Combine(RootDirectory, "data", "appfood.db");
        public static string ImagesPath => Path.Combine(RootDirectory, "images");
        public static string LogsPath => Path.Combine(RootDirectory, "logs", "server.log");

        public static void EnsureFolders()
        {
            Directory.CreateDirectory(RootDirectory);
            Directory.CreateDirectory(Path.GetDirectoryName(DatabasePath)!);
            Directory.CreateDirectory(ImagesPath);
            Directory.CreateDirectory(Path.GetDirectoryName(LogsPath)!);

            if (!File.Exists(LogsPath))
            {
                File.WriteAllText(LogsPath, string.Empty);
            }
        }

        private static bool CanUseDirectory(string path)
        {
            try
            {
                Directory.CreateDirectory(path);
                string probeFile = Path.Combine(path, ".write_probe");
                File.WriteAllText(probeFile, "ok");
                File.Delete(probeFile);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
