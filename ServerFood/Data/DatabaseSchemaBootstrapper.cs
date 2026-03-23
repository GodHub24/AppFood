using Microsoft.EntityFrameworkCore;
using System.Data;

namespace ServerFood.Data
{
    public static class DatabaseSchemaBootstrapper
    {
        public static void EnsureCompatSchema(AppDbContext dbContext)
        {
            EnsureLegacyFavoriteRecipes(dbContext);
            EnsureUserSecurityColumns(dbContext);
            EnsureUserSecurityStatesTable(dbContext);
            EnsureUserRefreshTokensTable(dbContext);
        }

        private static void EnsureLegacyFavoriteRecipes(AppDbContext dbContext)
        {
            dbContext.Database.ExecuteSqlRaw(
                """
                CREATE TABLE IF NOT EXISTS FavoriteRecipes (
                    Id INTEGER NOT NULL CONSTRAINT PK_FavoriteRecipes PRIMARY KEY AUTOINCREMENT,
                    UserId INTEGER NOT NULL,
                    RecipeKey TEXT NOT NULL,
                    CreatedAt TEXT NOT NULL,
                    Title TEXT NOT NULL,
                    AuthorName TEXT NOT NULL,
                    Description TEXT NOT NULL,
                    ImageUrl TEXT NOT NULL,
                    Price REAL NOT NULL,
                    Proteins INTEGER NOT NULL,
                    Fats INTEGER NOT NULL,
                    Carbs INTEGER NOT NULL,
                    Fiber INTEGER NOT NULL,
                    Calories INTEGER NOT NULL,
                    MealType TEXT NOT NULL,
                    Portions INTEGER NOT NULL,
                    Vitamins TEXT NOT NULL,
                    MacroElements TEXT NOT NULL,
                    MicroElements TEXT NOT NULL,
                    CookingTimeMinutes INTEGER NOT NULL,
                    SatietyIndex INTEGER NOT NULL,
                    Workout TEXT NOT NULL,
                    IngredientsJson TEXT NOT NULL,
                    StepsJson TEXT NOT NULL
                );
                """);

            dbContext.Database.ExecuteSqlRaw(
                "CREATE UNIQUE INDEX IF NOT EXISTS IX_FavoriteRecipes_UserId_RecipeKey ON FavoriteRecipes(UserId, RecipeKey);");
        }

        private static void EnsureUserSecurityColumns(AppDbContext dbContext)
        {
            if (!UserColumnExists(dbContext, "Role"))
            {
                dbContext.Database.ExecuteSqlRaw("ALTER TABLE Users ADD COLUMN Role TEXT NOT NULL DEFAULT 'User';");
            }

            if (!UserColumnExists(dbContext, "LastLoginAtUtc"))
            {
                dbContext.Database.ExecuteSqlRaw("ALTER TABLE Users ADD COLUMN LastLoginAtUtc TEXT NULL;");
            }
        }

        private static void EnsureUserSecurityStatesTable(AppDbContext dbContext)
        {
            dbContext.Database.ExecuteSqlRaw(
                """
                CREATE TABLE IF NOT EXISTS UserSecurityStates (
                    UserId INTEGER NOT NULL CONSTRAINT PK_UserSecurityStates PRIMARY KEY,
                    FailedLoginAttempts INTEGER NOT NULL DEFAULT 0,
                    LockoutEndUtc TEXT NULL,
                    LastFailedAtUtc TEXT NULL,
                    LastSuccessfulLoginAtUtc TEXT NULL,
                    CONSTRAINT FK_UserSecurityStates_Users_UserId FOREIGN KEY (UserId) REFERENCES Users (Id) ON DELETE CASCADE
                );
                """);
        }

        private static void EnsureUserRefreshTokensTable(AppDbContext dbContext)
        {
            dbContext.Database.ExecuteSqlRaw(
                """
                CREATE TABLE IF NOT EXISTS UserRefreshTokens (
                    Id INTEGER NOT NULL CONSTRAINT PK_UserRefreshTokens PRIMARY KEY AUTOINCREMENT,
                    UserId INTEGER NOT NULL,
                    TokenHash TEXT NOT NULL,
                    CreatedByIp TEXT NOT NULL,
                    CreatedAtUtc TEXT NOT NULL,
                    ExpiresAtUtc TEXT NOT NULL,
                    RevokedAtUtc TEXT NULL,
                    ReplacedByTokenHash TEXT NULL,
                    RevokeReason TEXT NULL,
                    CONSTRAINT FK_UserRefreshTokens_Users_UserId FOREIGN KEY (UserId) REFERENCES Users (Id) ON DELETE CASCADE
                );
                """);

            dbContext.Database.ExecuteSqlRaw(
                "CREATE UNIQUE INDEX IF NOT EXISTS IX_UserRefreshTokens_TokenHash ON UserRefreshTokens(TokenHash);");
            dbContext.Database.ExecuteSqlRaw(
                "CREATE INDEX IF NOT EXISTS IX_UserRefreshTokens_UserId_ExpiresAtUtc ON UserRefreshTokens(UserId, ExpiresAtUtc);");
        }

        private static bool UserColumnExists(AppDbContext dbContext, string columnName)
        {
            if (string.IsNullOrWhiteSpace(columnName))
            {
                return false;
            }

            var connection = dbContext.Database.GetDbConnection();
            bool openedHere = connection.State != ConnectionState.Open;
            if (openedHere)
            {
                connection.Open();
            }

            try
            {
                using var command = connection.CreateCommand();
                command.CommandText = "PRAGMA table_info(\"Users\");";

                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    string? existingColumnName = reader["name"]?.ToString();
                    if (string.Equals(existingColumnName, columnName, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }

                return false;
            }
            finally
            {
                if (openedHere)
                {
                    connection.Close();
                }
            }
        }
    }
}
