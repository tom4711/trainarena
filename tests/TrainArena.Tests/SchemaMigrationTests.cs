using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TrainArena.Data;
using TrainArena.Data.Entities;

namespace TrainArena.Tests;

/// <summary>Schema setup runs through EF Core migrations and adopts pre-migration databases (#74).</summary>
public sealed class SchemaMigrationTests : IDisposable
{
    private const string InitialCreate = "20261201205851_InitialCreate";
    private static readonly string[] AllMigrations = [InitialCreate, "20261212221224_AddMultiSelect", "20261219181829_AddTypedAndPollQuestions", "20261228161006_AddEstimateQuestions"];
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"ta-mig-{Guid.NewGuid():N}.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        File.Delete(_dbPath);
    }

    [Fact]
    public async Task FreshDatabase_IsCreatedByMigrations()
    {
        await using (var db = CreateDb())
        {
            await db.EnsureSchemaAsync();
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        }

        Assert.Equal(AllMigrations, await HistoryAsync());
    }

    [Fact]
    public async Task EnsureCreatedDatabase_WithoutHistory_IsBaselinedAndKeepsData()
    {
        var quizId = Guid.NewGuid();
        await using (var db = CreateDb())
        {
            await db.Database.EnsureCreatedAsync(); // how databases were made before #74
            // EnsureCreated builds today's model; strip the columns added by later migrations so the
            // file looks like a real pre-#74 database (InitialCreate schema only).
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE Questions DROP COLUMN CorrectIndexes;");
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE Questions DROP COLUMN IgnoreCase;");
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE Questions DROP COLUMN EstimateTarget;");
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE Questions DROP COLUMN EstimateTolerance;");
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE Questions DROP COLUMN EstimateUnit;");
            db.Quizzes.Add(new Quiz { Id = quizId, Title = "Alt" });
            await db.SaveChangesAsync();
        }

        await using (var db = CreateDb())
        {
            await db.EnsureSchemaAsync();
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
            Assert.Equal("Alt", (await db.Quizzes.SingleAsync(q => q.Id == quizId)).Title);
        }

        Assert.Equal(AllMigrations, await HistoryAsync());
    }

    [Fact]
    public async Task EnsureSchema_IsIdempotent()
    {
        for (var i = 0; i < 3; i++)
        {
            await using var db = CreateDb();
            await db.EnsureSchemaAsync();
        }

        Assert.Equal(AllMigrations, await HistoryAsync());
    }

    private async Task<List<string>> HistoryAsync()
    {
        await using var conn = new SqliteConnection($"Data Source={_dbPath}");
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId;";
        var ids = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            ids.Add(reader.GetString(0));
        }

        return ids;
    }

    private AppDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={_dbPath}").Options);
}
