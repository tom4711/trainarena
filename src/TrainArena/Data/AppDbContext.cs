using Microsoft.EntityFrameworkCore;
using TrainArena.Data.Entities;

namespace TrainArena.Data;

public sealed class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<Quiz> Quizzes => Set<Quiz>();
    public DbSet<Question> Questions => Set<Question>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Quiz>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(QuizRules.MaxTitleLength).IsRequired();
            e.HasMany(x => x.Questions)
                .WithOne(x => x.Quiz!)
                .HasForeignKey(x => x.QuizId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Question>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Text).HasMaxLength(QuizRules.MaxQuestionTextLength).IsRequired();
            e.Property(x => x.Option0).HasMaxLength(QuizRules.MaxOptionLength).IsRequired();
            e.Property(x => x.Option1).HasMaxLength(QuizRules.MaxOptionLength).IsRequired();
            e.Property(x => x.Option2).HasMaxLength(QuizRules.MaxOptionLength).IsRequired();
            e.Property(x => x.Option3).HasMaxLength(QuizRules.MaxOptionLength).IsRequired();
            e.Property(x => x.Option4).HasMaxLength(QuizRules.MaxOptionLength).IsRequired();
            e.Property(x => x.Option5).HasMaxLength(QuizRules.MaxOptionLength).IsRequired();
            e.Property(x => x.DisplayKind).HasConversion<int>();
            e.Property(x => x.ImagePath).HasMaxLength(400);
            e.Property(x => x.Explanation).HasMaxLength(QuizRules.MaxExplanationLength);
            e.Property(x => x.Tags).HasMaxLength(QuizRules.MaxTagsLength);
            e.Property(x => x.EstimateUnit).HasMaxLength(QuizRules.MaxEstimateUnitLength);
            e.HasIndex(x => new { x.QuizId, x.SortOrder });
        });
    }

    /// <summary>
    /// Bring the database to the current schema with EF Core migrations (#74). Databases created by
    /// the old EnsureCreated setup have no migration history; they are patched to the InitialCreate
    /// schema once, marked as migrated, and then follow the normal migration path.
    /// </summary>
    public async Task EnsureSchemaAsync(CancellationToken ct = default)
    {
        await LegacySchema.BaselineAsync(this, ct);
        await Database.MigrateAsync(ct);
    }
}
