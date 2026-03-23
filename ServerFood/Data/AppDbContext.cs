using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using ServerFood.Models;

namespace ServerFood.Data
{
    public sealed class AppDbContext : DbContext
    {
        private static readonly HashSet<string> SensitiveUserProperties = new(StringComparer.Ordinal)
        {
            nameof(User.PasswordHash),
            nameof(User.Email),
            nameof(User.Phone),
            nameof(User.DiseasesJson),
            nameof(User.AllergensJson),
            nameof(User.FullName)
        };

        private readonly ILogger<AppDbContext> _logger;

        public AppDbContext(DbContextOptions<AppDbContext> options, ILogger<AppDbContext> logger) : base(options)
        {
            _logger = logger;
        }

        public DbSet<User> Users => Set<User>();
        public DbSet<Disease> Diseases => Set<Disease>();
        public DbSet<Allergen> Allergens => Set<Allergen>();
        public DbSet<CommunityRecipePost> CommunityRecipePosts => Set<CommunityRecipePost>();
        public DbSet<FavoriteRecipe> FavoriteRecipes => Set<FavoriteRecipe>();
        public DbSet<UserRefreshToken> UserRefreshTokens => Set<UserRefreshToken>();
        public DbSet<UserSecurityState> UserSecurityStates => Set<UserSecurityState>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<User>(entity =>
            {
                entity.HasIndex(x => x.Email).IsUnique();
                entity.HasIndex(x => x.Nickname).IsUnique();

                entity.Property(x => x.FullName).HasMaxLength(200);
                entity.Property(x => x.Nickname).HasMaxLength(50);
                entity.Property(x => x.Gender).HasMaxLength(50);
                entity.Property(x => x.Phone).HasMaxLength(1024);
                entity.Property(x => x.Email).HasMaxLength(200);
                entity.Property(x => x.Goal).HasMaxLength(200);
                entity.Property(x => x.SportActivity).HasMaxLength(200);
                entity.Property(x => x.DiseasesJson).HasMaxLength(16000);
                entity.Property(x => x.AllergensJson).HasMaxLength(16000);
                entity.Property(x => x.PasswordHash).HasMaxLength(1024);
                entity.Property(x => x.Role).HasMaxLength(32);
            });

            modelBuilder.Entity<UserRefreshToken>(entity =>
            {
                entity.HasIndex(x => x.TokenHash).IsUnique();
                entity.HasIndex(x => new { x.UserId, x.ExpiresAtUtc });
                entity.Property(x => x.TokenHash).HasMaxLength(128);
                entity.Property(x => x.CreatedByIp).HasMaxLength(64);
                entity.Property(x => x.ReplacedByTokenHash).HasMaxLength(128);
                entity.Property(x => x.RevokeReason).HasMaxLength(256);

                entity.HasOne(x => x.User)
                    .WithMany(x => x.RefreshTokens)
                    .HasForeignKey(x => x.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<UserSecurityState>(entity =>
            {
                entity.HasKey(x => x.UserId);

                entity.HasOne(x => x.User)
                    .WithOne()
                    .HasForeignKey<UserSecurityState>(x => x.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<CommunityRecipePost>(entity =>
            {
                entity.Property(x => x.AuthorNickname).HasMaxLength(50);
                entity.Property(x => x.Title).HasMaxLength(200);
                entity.Property(x => x.Description).HasMaxLength(2000);
                entity.Property(x => x.PostText).HasMaxLength(1200);
                entity.Property(x => x.ImageUrl).HasMaxLength(500);
                entity.Property(x => x.MealType).HasMaxLength(50);
                entity.Property(x => x.WorkoutType).HasMaxLength(100);
                entity.Property(x => x.Vitamins).HasMaxLength(500);
                entity.Property(x => x.MacroElements).HasMaxLength(500);
                entity.Property(x => x.MicroElements).HasMaxLength(500);
                entity.Property(x => x.IngredientsJson).HasMaxLength(8000);
                entity.Property(x => x.StepsJson).HasMaxLength(8000);

                entity.HasIndex(x => x.CreatedAt);
            });

            modelBuilder.Entity<FavoriteRecipe>(entity =>
            {
                entity.HasIndex(x => new { x.UserId, x.RecipeKey }).IsUnique();
                entity.Property(x => x.RecipeKey).HasMaxLength(128);
                entity.Property(x => x.Title).HasMaxLength(200);
                entity.Property(x => x.AuthorName).HasMaxLength(120);
                entity.Property(x => x.Description).HasMaxLength(2000);
                entity.Property(x => x.ImageUrl).HasMaxLength(500);
                entity.Property(x => x.MealType).HasMaxLength(50);
                entity.Property(x => x.Vitamins).HasMaxLength(500);
                entity.Property(x => x.MacroElements).HasMaxLength(500);
                entity.Property(x => x.MicroElements).HasMaxLength(500);
                entity.Property(x => x.Workout).HasMaxLength(100);
                entity.Property(x => x.IngredientsJson).HasMaxLength(8000);
                entity.Property(x => x.StepsJson).HasMaxLength(8000);
            });

            modelBuilder.Entity<Disease>().HasData(
                new Disease { Id = 1, Name = "Гастрит" },
                new Disease { Id = 2, Name = "Язва" },
                new Disease { Id = 3, Name = "Непереносимость лактозы" }
            );

            modelBuilder.Entity<Allergen>().HasData(
                new Allergen { Id = 1, Name = "Морковь" },
                new Allergen { Id = 2, Name = "Молоко" },
                new Allergen { Id = 3, Name = "Орехи" }
            );
        }

        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            List<string> auditEntries = PrepareAuditEntries();
            int result = base.SaveChanges(acceptAllChangesOnSuccess);
            WriteAuditEntries(auditEntries);
            return result;
        }

        public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        {
            List<string> auditEntries = PrepareAuditEntries();
            int result = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
            WriteAuditEntries(auditEntries);
            return result;
        }

        private List<string> PrepareAuditEntries()
        {
            ChangeTracker.DetectChanges();

            DateTime now = DateTime.UtcNow;
            List<string> messages = new();

            foreach (EntityEntry entry in ChangeTracker.Entries())
            {
                if (entry.State is EntityState.Detached or EntityState.Unchanged)
                {
                    continue;
                }

                if (entry.Entity is User user)
                {
                    if (entry.State == EntityState.Added)
                    {
                        if (user.CreatedAt == default)
                        {
                            user.CreatedAt = now;
                        }

                        user.UpdatedAt = now;
                        messages.Add("INSERT Users => user record created.");
                    }
                    else if (entry.State == EntityState.Modified)
                    {
                        user.UpdatedAt = now;

                        List<string> changedPropertyNames = entry.Properties
                            .Where(property => property.IsModified && !SensitiveUserProperties.Contains(property.Metadata.Name))
                            .Select(property => property.Metadata.Name)
                            .ToList();

                        string changed = changedPropertyNames.Count == 0
                            ? "sensitive fields updated"
                            : string.Join(", ", changedPropertyNames);

                        messages.Add($"UPDATE Users[{user.Id}] => {changed}");
                    }
                    else if (entry.State == EntityState.Deleted)
                    {
                        messages.Add($"DELETE Users[{user.Id}]");
                    }

                    continue;
                }

                string entityName = entry.Metadata.ClrType?.Name ?? entry.Metadata.Name;
                messages.Add($"{entry.State} {entityName}");
            }

            return messages;
        }

        private void WriteAuditEntries(IEnumerable<string> auditEntries)
        {
            foreach (string auditEntry in auditEntries)
            {
                _logger.LogInformation("[DB_AUDIT] {AuditEntry}", auditEntry);
            }
        }
    }
}
