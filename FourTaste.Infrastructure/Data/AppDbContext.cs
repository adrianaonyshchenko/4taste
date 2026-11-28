using System;
using FourTaste.ApplicationCore.Entities;
using Microsoft.EntityFrameworkCore;

namespace FourTaste.Infrastructure.Data
{
    public class AppDbContext : DbContext
    {
        private static readonly object InitLock = new ();
        private static bool isDatabaseInitialized;

        public DbSet<User> Users { get; set; } = null!;
        public DbSet<Allergy> Allergies { get; set; } = null!;
        public DbSet<MealPlan> MealPlans { get; set; } = null!;
        public DbSet<Recipe> Recipes { get; set; } = null!;
        public DbSet<UserFridgeItem> UserFridgeItems { get; set; } = null!;
        public DbSet<UserShoppingItem> UserShoppingItems { get; set; } = null!;
        public DbSet<UserFavoriteRecipe> UserFavoriteRecipes { get; set; } = null!;
        public DbSet<RecipeReview> RecipeReviews { get; set; } = null!;
        public DbSet<ReviewTag> ReviewTags { get; set; } = null!;
        public DbSet<AllergenCatalogItem> AllergenCatalogItems { get; set; } = null!;
        public DbSet<IngredientSubstitute> IngredientSubstitutes { get; set; } = null!;
        public DbSet<UserRecipeSubstitution> UserRecipeSubstitutions { get; set; } = null!;
        public DbSet<Room> Rooms { get; set; } = null!;
        public DbSet<RoomMember> RoomMembers { get; set; } = null!;
        public DbSet<RoomMealPlan> RoomMealPlans { get; set; } = null!;
        public DbSet<ShoppingListItem> ShoppingListItems { get; set; } = null!;
        public DbSet<UserWarning> UserWarnings { get; set; } = null!;
        public DbSet<RecipeCategory> RecipeCategories { get; set; } = null!;
        public DbSet<RecipeShareGrant> RecipeShareGrants { get; set; } = null!;

        public AppDbContext()
        {
        }

        public AppDbContext(DbContextOptions<AppDbContext> options)
            : base(options)
        {
        }

        public void EnsureDatabaseReady()
        {
            if (isDatabaseInitialized)
            {
                return;
            }

            lock (InitLock)
            {
                if (isDatabaseInitialized)
                {
                    return;
                }
                this.Database.EnsureCreated();
                if (this.Database.IsRelational())
                {
                    this.Database.ExecuteSqlRaw(@"ALTER TABLE ""Users"" ADD COLUMN IF NOT EXISTS ""Avatar"" bytea NULL;");
                    this.Database.ExecuteSqlRaw(@"ALTER TABLE ""Users"" ADD COLUMN IF NOT EXISTS ""Role"" INTEGER NOT NULL DEFAULT 0;");
                    this.Database.ExecuteSqlRaw(@"ALTER TABLE ""Users"" ADD COLUMN IF NOT EXISTS ""CreatedAt"" TIMESTAMPTZ NULL;");
                    this.Database.ExecuteSqlRaw(@"ALTER TABLE ""Recipes"" ADD COLUMN IF NOT EXISTS ""Photo"" bytea NULL;");
                    this.Database.ExecuteSqlRaw(@"ALTER TABLE ""Recipes"" ADD COLUMN IF NOT EXISTS ""Servings"" INTEGER NOT NULL DEFAULT 1;");
                    this.Database.ExecuteSqlRaw(@"ALTER TABLE ""Recipes"" ADD COLUMN IF NOT EXISTS ""PhotoThumbnail"" bytea NULL;");
                    this.Database.ExecuteSqlRaw(@"
                        CREATE TABLE IF NOT EXISTS ""UserFridgeItems"" (
                            ""Id"" SERIAL PRIMARY KEY,
                            ""UserId"" INTEGER NOT NULL,
                            ""IngredientName"" TEXT NOT NULL,
                            ""Quantity"" INTEGER NOT NULL DEFAULT 1,
                            ""Unit"" TEXT NOT NULL DEFAULT 'г'
                        );
                    ");
                    this.Database.ExecuteSqlRaw(@"ALTER TABLE ""UserFridgeItems"" ADD COLUMN IF NOT EXISTS ""Quantity"" INTEGER NOT NULL DEFAULT 1;");
                    this.Database.ExecuteSqlRaw(@"ALTER TABLE ""UserFridgeItems"" ADD COLUMN IF NOT EXISTS ""Unit"" TEXT NOT NULL DEFAULT 'г';");
                    this.Database.ExecuteSqlRaw(@"
                        CREATE TABLE IF NOT EXISTS ""UserShoppingItems"" (
                            ""Id"" SERIAL PRIMARY KEY,
                            ""UserId"" INTEGER NOT NULL,
                            ""IngredientName"" TEXT NOT NULL,
                            ""Quantity"" INTEGER NOT NULL DEFAULT 1,
                            ""Unit"" TEXT NOT NULL DEFAULT 'г'
                        );
                    ");
                    this.Database.ExecuteSqlRaw(@"
                        CREATE TABLE IF NOT EXISTS ""UserFavoriteRecipes"" (
                            ""UserId"" INTEGER NOT NULL,
                            ""RecipeId"" INTEGER NOT NULL,
                            CONSTRAINT ""PK_UserFavoriteRecipes"" PRIMARY KEY (""UserId"", ""RecipeId"")
                        );
                    ");
                    this.Database.ExecuteSqlRaw(@"
                        CREATE TABLE IF NOT EXISTS ""RecipeReviews"" (
                            ""Id"" SERIAL PRIMARY KEY,
                            ""RecipeId"" INTEGER NOT NULL REFERENCES ""Recipes""(""Id"") ON DELETE CASCADE,
                            ""UserId"" INTEGER NOT NULL REFERENCES ""Users""(""ID"") ON DELETE CASCADE,
                            ""Rating"" INTEGER NOT NULL,
                            ""Text"" TEXT NOT NULL DEFAULT '',
                            ""CreatedAt"" TIMESTAMPTZ NOT NULL DEFAULT NOW()
                        );
                    ");
                    this.Database.ExecuteSqlRaw(@"ALTER TABLE ""RecipeReviews"" ADD COLUMN IF NOT EXISTS ""Photo"" bytea NULL;");
                    this.Database.ExecuteSqlRaw(@"CREATE UNIQUE INDEX IF NOT EXISTS ""IX_RecipeReviews_RecipeId_UserId"" ON ""RecipeReviews"" (""RecipeId"", ""UserId"");");
                    this.Database.ExecuteSqlRaw(@"
                        CREATE TABLE IF NOT EXISTS ""ReviewTags"" (
                            ""Id"" SERIAL PRIMARY KEY,
                            ""ReviewId"" INTEGER NOT NULL REFERENCES ""RecipeReviews""(""Id"") ON DELETE CASCADE,
                            ""Name"" TEXT NOT NULL
                        );
                    ");
                    this.Database.ExecuteSqlRaw(@"
                        CREATE TABLE IF NOT EXISTS ""AllergenCatalogItems"" (
                            ""Id"" SERIAL PRIMARY KEY,
                            ""Code"" TEXT NOT NULL,
                            ""NameUk"" TEXT NOT NULL,
                            ""Keywords"" TEXT NOT NULL
                        );
                    ");
                    this.Database.ExecuteSqlRaw(@"
                        CREATE TABLE IF NOT EXISTS ""IngredientSubstitutes"" (
                            ""Id"" SERIAL PRIMARY KEY,
                            ""OriginalIngredientName"" TEXT NOT NULL,
                            ""SubstituteName"" TEXT NOT NULL,
                            ""Ratio"" DOUBLE PRECISION NOT NULL DEFAULT 1.0,
                            ""Note"" TEXT NULL,
                            ""AllergenCodes"" TEXT NOT NULL DEFAULT '',
                            ""IsVerified"" BOOLEAN NOT NULL DEFAULT TRUE
                        );
                    ");
                    this.Database.ExecuteSqlRaw(@"
                        CREATE TABLE IF NOT EXISTS ""UserRecipeSubstitutions"" (
                            ""Id"" SERIAL PRIMARY KEY,
                            ""UserId"" INTEGER NOT NULL,
                            ""RecipeId"" INTEGER NOT NULL,
                            ""OriginalIngredientId"" INTEGER NOT NULL,
                            ""OriginalIngredientName"" TEXT NOT NULL,
                            ""SubstituteIngredientName"" TEXT NOT NULL,
                            ""CalculatedAmount"" TEXT NOT NULL,
                            ""Ratio"" DOUBLE PRECISION NOT NULL DEFAULT 1.0,
                            ""Note"" TEXT NULL
                        );
                    ");
                    this.Database.ExecuteSqlRaw(@"
                        CREATE TABLE IF NOT EXISTS ""Rooms"" (
                            ""Id"" SERIAL PRIMARY KEY,
                            ""Name"" TEXT NOT NULL,
                            ""Description"" TEXT NULL,
                            ""OwnerId"" INTEGER NOT NULL REFERENCES ""Users""(""ID"") ON DELETE CASCADE,
                            ""InviteCode"" TEXT NOT NULL,
                            ""CreatedAt"" TIMESTAMPTZ NOT NULL DEFAULT NOW()
                        );
                    ");
                    this.Database.ExecuteSqlRaw(@"CREATE UNIQUE INDEX IF NOT EXISTS ""IX_Rooms_InviteCode"" ON ""Rooms"" (""InviteCode"");");
                    this.Database.ExecuteSqlRaw(@"
                        CREATE TABLE IF NOT EXISTS ""RoomMembers"" (
                            ""Id"" SERIAL PRIMARY KEY,
                            ""RoomId"" INTEGER NOT NULL REFERENCES ""Rooms""(""Id"") ON DELETE CASCADE,
                            ""UserId"" INTEGER NOT NULL REFERENCES ""Users""(""ID"") ON DELETE CASCADE,
                            ""Role"" INTEGER NOT NULL,
                            ""JoinedAt"" TIMESTAMPTZ NOT NULL DEFAULT NOW()
                        );
                    ");
                    this.Database.ExecuteSqlRaw(@"CREATE UNIQUE INDEX IF NOT EXISTS ""IX_RoomMembers_RoomId_UserId"" ON ""RoomMembers"" (""RoomId"", ""UserId"");");
                    this.Database.ExecuteSqlRaw(@"
                        CREATE TABLE IF NOT EXISTS ""RoomMealPlans"" (
                            ""Id"" SERIAL PRIMARY KEY,
                            ""RoomId"" INTEGER NOT NULL REFERENCES ""Rooms""(""Id"") ON DELETE CASCADE,
                            ""UserId"" INTEGER NOT NULL REFERENCES ""Users""(""ID"") ON DELETE CASCADE,
                            ""RecipeName"" TEXT NOT NULL DEFAULT '',
                            ""RecipeId"" INTEGER NULL,
                            ""PlannedDate"" TIMESTAMPTZ NOT NULL,
                            ""IsCooked"" BOOLEAN NOT NULL DEFAULT FALSE
                        );
                    ");
                    this.Database.ExecuteSqlRaw(@"ALTER TABLE ""Users"" ADD COLUMN IF NOT EXISTS ""IsBlocked"" BOOLEAN NOT NULL DEFAULT FALSE;");
                    this.Database.ExecuteSqlRaw(@"ALTER TABLE ""Users"" ADD COLUMN IF NOT EXISTS ""BlockedReason"" TEXT NULL;");
                    this.Database.ExecuteSqlRaw(@"
                        CREATE TABLE IF NOT EXISTS ""UserWarnings"" (
                            ""Id"" SERIAL PRIMARY KEY,
                            ""UserId"" INTEGER NOT NULL REFERENCES ""Users""(""ID"") ON DELETE CASCADE,
                            ""AdminId"" INTEGER NULL,
                            ""Message"" TEXT NOT NULL,
                            ""CreatedAt"" TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                            ""IsRead"" BOOLEAN NOT NULL DEFAULT FALSE
                        );
                    ");
                    this.Database.ExecuteSqlRaw(@"
                        CREATE TABLE IF NOT EXISTS ""RecipeCategories"" (
                            ""Id"" SERIAL PRIMARY KEY,
                            ""Name"" TEXT NOT NULL,
                            ""CreatedAt"" TIMESTAMPTZ NOT NULL DEFAULT NOW()
                        );
                    ");
                    this.Database.ExecuteSqlRaw(@"CREATE UNIQUE INDEX IF NOT EXISTS ""IX_RecipeCategories_Name"" ON ""RecipeCategories"" (""Name"");");
                    this.Database.ExecuteSqlRaw(@"
                       CREATE TABLE IF NOT EXISTS ""RecipeShareGrants"" (
                            ""Id"" SERIAL PRIMARY KEY,
                            ""Token"" TEXT NOT NULL,
                            ""RecipeId"" INTEGER NOT NULL REFERENCES ""Recipes""(""Id"") ON DELETE CASCADE,
                            ""OwnerUserId"" INTEGER NOT NULL,
                            ""RecipientIdentifier"" TEXT NOT NULL DEFAULT '',
                            ""CreatedAtUtc"" TIMESTAMPTZ NOT NULL DEFAULT NOW()
                        );
                    ");
                    this.Database.ExecuteSqlRaw(@"CREATE UNIQUE INDEX IF NOT EXISTS ""IX_RecipeShareGrants_Token"" ON ""RecipeShareGrants"" (""Token"");");
                    this.Database.ExecuteSqlRaw(@"CREATE INDEX IF NOT EXISTS ""IX_RecipeShareGrants_RecipeId"" ON ""RecipeShareGrants"" (""RecipeId"");");
                    this.Database.ExecuteSqlRaw(@"ALTER TABLE IF EXISTS ""ShoppingListItems"" ADD COLUMN IF NOT EXISTS ""CheckedByUserId"" INTEGER NULL;");
                    this.Database.ExecuteSqlRaw(@"ALTER TABLE IF EXISTS ""ShoppingListItems"" ADD COLUMN IF NOT EXISTS ""CheckedByName"" TEXT NULL;");
                }

                isDatabaseInitialized = true;
            }
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<RecipeReview>(entity =>
            {
                entity.HasIndex(r => new { r.RecipeId, r.UserId }).IsUnique();
                entity.HasMany(r => r.Tags)
                    .WithOne()
                    .HasForeignKey(t => t.ReviewId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne<Recipe>()
                    .WithMany()
                    .HasForeignKey(r => r.RecipeId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne<User>()
                    .WithMany()
                    .HasForeignKey(r => r.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<Room>(entity =>
            {
                entity.HasIndex(r => r.InviteCode).IsUnique();
                entity.HasMany(r => r.Members)
                    .WithOne()
                    .HasForeignKey(m => m.RoomId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<RoomMember>(entity =>
            {
                entity.HasIndex(m => new { m.RoomId, m.UserId }).IsUnique();
            });

            modelBuilder.Entity<RoomMealPlan>(entity =>
            {
                entity.HasOne<Room>()
                    .WithMany()
                    .HasForeignKey(m => m.RoomId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne<User>()
                    .WithMany()
                    .HasForeignKey(m => m.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<UserWarning>(entity =>
            {
                entity.HasOne<User>()
                    .WithMany()
                    .HasForeignKey(w => w.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<RecipeCategory>(entity =>
            {
                entity.HasIndex(c => c.Name).IsUnique();
            });

            modelBuilder.Entity<RecipeShareGrant>(entity =>
            {
                entity.HasIndex(g => g.Token).IsUnique();
                entity.HasIndex(g => g.RecipeId);
                entity.HasOne<Recipe>()
                    .WithMany()
                    .HasForeignKey(g => g.RecipeId)
                    .OnDelete(DeleteBehavior.Cascade);
            });
        }
    }
}