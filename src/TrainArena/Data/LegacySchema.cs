using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace TrainArena.Data;

/// <summary>
/// Adopts databases from before the migrations (#74). Those were made with EnsureCreated and then
/// patched column by column at startup. Such a database has a Questions table but no migration
/// history: the frozen patches below bring it to the InitialCreate schema, and the history row
/// tells EF that InitialCreate is already applied. New schema changes go into migrations only.
/// </summary>
internal static class LegacySchema
{
    internal const string InitialMigrationId = "20261201205851_InitialCreate";

    // Frozen: the columns that the old startup code added to existing databases.
    private static readonly (string Column, string Ddl)[] Patches =
    [
        ("ImagePath", "ALTER TABLE Questions ADD COLUMN ImagePath TEXT NULL;"),
        ("Option4", "ALTER TABLE Questions ADD COLUMN Option4 TEXT NOT NULL DEFAULT '';"),
        ("Option5", "ALTER TABLE Questions ADD COLUMN Option5 TEXT NOT NULL DEFAULT '';"),
        ("DisplayKind", "ALTER TABLE Questions ADD COLUMN DisplayKind INTEGER NOT NULL DEFAULT 0;"),
        ("Explanation", "ALTER TABLE Questions ADD COLUMN Explanation TEXT NULL;"),
        ("Tags", "ALTER TABLE Questions ADD COLUMN Tags TEXT NULL;"),
        ("Points", "ALTER TABLE Questions ADD COLUMN Points INTEGER NOT NULL DEFAULT 0;"),
    ];

    public static async Task BaselineAsync(AppDbContext db, CancellationToken ct)
    {
        var history = db.GetService<IHistoryRepository>();
        if (await history.ExistsAsync(ct))
        {
            return;
        }

        await db.Database.OpenConnectionAsync(ct);
        try
        {
            var conn = db.Database.GetDbConnection();
            if (!await TableExistsAsync(conn, "Questions", ct))
            {
                return; // fresh database: the migrations create everything
            }

            await using var tx = await conn.BeginTransactionAsync(ct);
            var columns = await ColumnsAsync(conn, tx, ct);
            foreach (var (column, ddl) in Patches)
            {
                if (!columns.Contains(column))
                {
                    await ExecuteAsync(conn, tx, ddl, ct);
                }
            }

            await ExecuteAsync(conn, tx, history.GetCreateIfNotExistsScript(), ct);
            await ExecuteAsync(
                conn,
                tx,
                history.GetInsertScript(new HistoryRow(InitialMigrationId, ProductInfo.GetVersion())),
                ct);
            await tx.CommitAsync(ct);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private static async Task<bool> TableExistsAsync(DbConnection conn, string table, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $name;";
        var p = cmd.CreateParameter();
        p.ParameterName = "$name";
        p.Value = table;
        cmd.Parameters.Add(p);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct), System.Globalization.CultureInfo.InvariantCulture) > 0;
    }

    private static async Task<HashSet<string>> ColumnsAsync(DbConnection conn, DbTransaction tx, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "PRAGMA table_info('Questions');";
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            columns.Add(reader.GetString(1));
        }

        return columns;
    }

    private static async Task ExecuteAsync(DbConnection conn, DbTransaction tx, string sql, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
