using Microsoft.Data.Sqlite;

namespace ServerFood.Data
{
    public static class SqliteEncryptionBootstrapper
    {
        private const int BusyTimeoutMs = 5000;

        public static void EnsureEncryptedDatabase(
            string databasePath,
            string currentKey,
            string? previousKey,
            bool allowPlaintextMigration,
            ILogger logger)
        {
            if (string.IsNullOrWhiteSpace(databasePath))
            {
                throw new ArgumentException("Database path is required.", nameof(databasePath));
            }

            if (string.IsNullOrWhiteSpace(currentKey) || currentKey.Trim().Length < 32)
            {
                throw new InvalidOperationException("APPFOOD_DB_ENCRYPTION_KEY must be at least 32 characters.");
            }

            if (!File.Exists(databasePath))
            {
                return;
            }

            string normalizedCurrentKey = currentKey.Trim();
            if (CanOpenEncrypted(databasePath, normalizedCurrentKey))
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(previousKey) &&
                CanOpenEncrypted(databasePath, previousKey.Trim()))
            {
                RekeyDatabase(databasePath, previousKey.Trim(), normalizedCurrentKey);
                logger.LogInformation("SecurityEvent={Event} Path={Path}", "SqliteDbRekeyed", databasePath);

                if (!CanOpenEncrypted(databasePath, normalizedCurrentKey))
                {
                    throw new InvalidOperationException("Database rekey verification failed.");
                }

                return;
            }

            if (allowPlaintextMigration && CanOpenPlaintext(databasePath))
            {
                MigratePlaintextDatabase(databasePath, normalizedCurrentKey);
                logger.LogInformation("SecurityEvent={Event} Path={Path}", "SqliteDbEncryptedFromPlaintext", databasePath);

                if (!CanOpenEncrypted(databasePath, normalizedCurrentKey))
                {
                    throw new InvalidOperationException("Encrypted database verification failed after migration.");
                }

                return;
            }

            throw new InvalidOperationException(
                "SQLite database cannot be opened with current encryption key. " +
                "Provide APPFOOD_DB_ENCRYPTION_KEY_PREVIOUS for key rotation, or enable Database:AllowPlaintextMigration for first migration.");
        }

        public static void ApplyRecommendedPragmas(string databasePath, string currentKey, ILogger logger)
        {
            if (!File.Exists(databasePath))
            {
                return;
            }

            SqliteConnectionStringBuilder builder = new()
            {
                DataSource = databasePath,
                Mode = SqliteOpenMode.ReadWrite,
                Password = currentKey,
                DefaultTimeout = 30
            };

            using SqliteConnection connection = new(builder.ToString());
            connection.Open();

            using SqliteCommand foreignKeysCommand = connection.CreateCommand();
            foreignKeysCommand.CommandText = "PRAGMA foreign_keys = ON;";
            foreignKeysCommand.ExecuteNonQuery();

            using SqliteCommand busyTimeoutCommand = connection.CreateCommand();
            busyTimeoutCommand.CommandText = "PRAGMA busy_timeout = 5000;";
            busyTimeoutCommand.ExecuteNonQuery();

            using SqliteCommand synchronousCommand = connection.CreateCommand();
            synchronousCommand.CommandText = "PRAGMA synchronous = NORMAL;";
            synchronousCommand.ExecuteNonQuery();

            using SqliteCommand journalModeCommand = connection.CreateCommand();
            journalModeCommand.CommandText = "PRAGMA journal_mode = WAL;";
            string journalMode = journalModeCommand.ExecuteScalar()?.ToString()?.Trim() ?? string.Empty;

            logger.LogInformation(
                "SecurityEvent={Event} JournalMode={JournalMode} BusyTimeoutMs={BusyTimeoutMs}",
                "SqlitePragmasApplied",
                journalMode,
                BusyTimeoutMs);
        }

        private static bool CanOpenEncrypted(string databasePath, string key)
        {
            try
            {
                SqliteConnectionStringBuilder builder = new()
                {
                    DataSource = databasePath,
                    Mode = SqliteOpenMode.ReadWrite,
                    Password = key
                };

                using SqliteConnection connection = new(builder.ToString());
                connection.Open();
                using SqliteCommand command = connection.CreateCommand();
                command.CommandText = "SELECT count(*) FROM sqlite_master;";
                _ = command.ExecuteScalar();
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool CanOpenPlaintext(string databasePath)
        {
            try
            {
                SqliteConnectionStringBuilder builder = new()
                {
                    DataSource = databasePath,
                    Mode = SqliteOpenMode.ReadWrite
                };

                using SqliteConnection connection = new(builder.ToString());
                connection.Open();
                using SqliteCommand command = connection.CreateCommand();
                command.CommandText = "SELECT count(*) FROM sqlite_master;";
                _ = command.ExecuteScalar();
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void RekeyDatabase(string databasePath, string previousKey, string currentKey)
        {
            SqliteConnectionStringBuilder builder = new()
            {
                DataSource = databasePath,
                Mode = SqliteOpenMode.ReadWrite,
                Password = previousKey
            };

            using SqliteConnection connection = new(builder.ToString());
            connection.Open();

            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "PRAGMA rekey = $newKey;";
            command.Parameters.AddWithValue("$newKey", currentKey);
            command.ExecuteNonQuery();
        }

        private static void MigratePlaintextDatabase(string databasePath, string key)
        {
            string tempEncryptedPath = $"{databasePath}.enc.tmp";
            string backupPath = $"{databasePath}.bak.{DateTime.UtcNow:yyyyMMddHHmmss}";

            if (File.Exists(tempEncryptedPath))
            {
                File.Delete(tempEncryptedPath);
            }

            SqliteConnectionStringBuilder builder = new()
            {
                DataSource = databasePath,
                Mode = SqliteOpenMode.ReadWrite
            };

            using (SqliteConnection plaintextConnection = new(builder.ToString()))
            {
                plaintextConnection.Open();

                using SqliteCommand attach = plaintextConnection.CreateCommand();
                attach.CommandText = "ATTACH DATABASE $encryptedPath AS encrypted KEY $key;";
                attach.Parameters.AddWithValue("$encryptedPath", tempEncryptedPath);
                attach.Parameters.AddWithValue("$key", key);
                attach.ExecuteNonQuery();

                using SqliteCommand export = plaintextConnection.CreateCommand();
                export.CommandText = "SELECT sqlcipher_export('encrypted');";
                export.ExecuteNonQuery();

                using SqliteCommand detach = plaintextConnection.CreateCommand();
                detach.CommandText = "DETACH DATABASE encrypted;";
                detach.ExecuteNonQuery();
            }

            File.Move(databasePath, backupPath, overwrite: false);
            File.Move(tempEncryptedPath, databasePath, overwrite: true);
        }
    }
}
