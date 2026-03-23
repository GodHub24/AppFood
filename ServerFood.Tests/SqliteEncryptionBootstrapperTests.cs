using Microsoft.Extensions.Logging.Abstractions;
using ServerFood.Data;

namespace ServerFood.Tests;

public sealed class SqliteEncryptionBootstrapperTests
{
    [Fact]
    public void EnsureEncryptedDatabase_ThrowsForShortKey()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"appfood-sqlcipher-{Guid.NewGuid():N}.db");

        InvalidOperationException ex = Assert.Throws<InvalidOperationException>(() =>
            SqliteEncryptionBootstrapper.EnsureEncryptedDatabase(
                tempPath,
                currentKey: "short-key",
                previousKey: null,
                allowPlaintextMigration: false,
                NullLogger.Instance));

        Assert.Contains("at least 32 characters", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EnsureEncryptedDatabase_DoesNothingWhenDatabaseFileDoesNotExist()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"appfood-sqlcipher-{Guid.NewGuid():N}.db");

        SqliteEncryptionBootstrapper.EnsureEncryptedDatabase(
            tempPath,
            currentKey: "unit-test-sqlcipher-key-abcdefghijklmnopqrstuvwxyz-1234",
            previousKey: null,
            allowPlaintextMigration: false,
            NullLogger.Instance);

        Assert.False(File.Exists(tempPath));
    }
}
