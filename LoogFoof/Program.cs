using System.Security.Cryptography;
using System.Text;
using ServerFood.Helpers;

if (args.Any(arg => string.Equals(arg, "--security-self-test", StringComparison.OrdinalIgnoreCase)))
{
    int exitCode = RunSecuritySelfTests();
    Environment.ExitCode = exitCode;
    return;
}

RunLogTailConsole();

static int RunSecuritySelfTests()
{
    List<(string name, bool passed, string details)> checks = new();

    checks.Add(TestPasswordHashing());
    checks.Add(TestLegacyPasswordCompatibility());
    checks.Add(TestSafeUrlValidation());

    Console.WriteLine("=== AppFood Security Self Tests ===");
    foreach ((string name, bool passed, string details) in checks)
    {
        Console.ForegroundColor = passed ? ConsoleColor.Green : ConsoleColor.Red;
        Console.WriteLine($"{(passed ? "PASS" : "FAIL")} - {name}: {details}");
        Console.ResetColor();
    }

    int failed = checks.Count(c => !c.passed);
    Console.WriteLine($"\nSummary: total={checks.Count}, failed={failed}");

    return failed == 0 ? 0 : 1;
}

static (string name, bool passed, string details) TestPasswordHashing()
{
    const string password = "Strong#Password123";
    string hash = PasswordHelper.HashPassword(password);

    bool ok = PasswordHelper.VerifyPassword(password, hash) &&
              !PasswordHelper.VerifyPassword("Wrong#Password123", hash);

    return ("PasswordHelper PBKDF2", ok, ok ? "hash/verify passed" : "hash/verify mismatch");
}

static (string name, bool passed, string details) TestLegacyPasswordCompatibility()
{
    const string password = "legacy-pass";
    byte[] salt = RandomNumberGenerator.GetBytes(16);
    byte[] hash = Rfc2898DeriveBytes.Pbkdf2(
        password,
        salt,
        iterations: 100_000,
        hashAlgorithm: HashAlgorithmName.SHA256,
        outputLength: 32);

    string legacyHash = $"{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
    bool ok = PasswordHelper.VerifyPassword(password, legacyHash);

    return ("Legacy Password Compatibility", ok, ok ? "legacy verification passed" : "legacy verification failed");
}

static (string name, bool passed, string details) TestSafeUrlValidation()
{
    bool goodHttps = InputSanitizer.TryGetSafeHttpUri("https://example.com/image.png", out _);
    bool blockedFile = !InputSanitizer.TryGetSafeHttpUri("file:///etc/passwd", out _);
    bool blockedPrivateIp = !InputSanitizer.TryGetSafeHttpUri("http://192.168.1.20/private.png", out _);

    bool ok = goodHttps && blockedFile && blockedPrivateIp;
    return ("InputSanitizer URL Validation", ok, ok ? "URL checks passed" : "URL checks failed");
}

static void RunLogTailConsole()
{
    string databasePath = AppPaths.DatabasePath;
    string logPath = AppPaths.LogsPath;

    Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
    if (!File.Exists(logPath))
    {
        File.WriteAllText(logPath, string.Empty, Encoding.UTF8);
    }

    bool isRunning = true;
    Console.CancelKeyPress += (_, eventArgs) =>
    {
        eventArgs.Cancel = true;
        isRunning = false;
    };

    Console.Title = "AppFood Log Console";
    Console.WriteLine("=== APPFOOD LOG CONSOLE ===");
    Console.WriteLine($"Database: {databasePath}");
    Console.WriteLine($"Log file: {logPath}");
    Console.WriteLine("Press Ctrl+C to stop.\n");

    using StreamReader reader = new(new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
    reader.BaseStream.Seek(0, SeekOrigin.End);

    while (isRunning)
    {
        string? line = reader.ReadLine();
        if (line is null)
        {
            Thread.Sleep(300);
            continue;
        }

        if (line.Contains("DB_AUDIT", StringComparison.OrdinalIgnoreCase))
        {
            Console.ForegroundColor = ConsoleColor.Yellow;
        }
        else if (line.Contains("Error", StringComparison.OrdinalIgnoreCase) || line.Contains("Fail", StringComparison.OrdinalIgnoreCase))
        {
            Console.ForegroundColor = ConsoleColor.Red;
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.Green;
        }

        Console.WriteLine(line);
        Console.ResetColor();
    }

    Console.WriteLine("Log console stopped.");
}
