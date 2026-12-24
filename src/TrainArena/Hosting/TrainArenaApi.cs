using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using TrainArena.Data;

namespace TrainArena.Hosting;

internal static class TrainArenaApi
{
    /// <summary>Minimal APIs: <c>/health</c>, <c>/api/quizzes</c>, quiz tags and <c>/api/shutdown</c>.</summary>
    public static WebApplication MapTrainArenaApi(this WebApplication app, string browserUrl, string dataRoot)
    {
        // 503 when the database is unreachable; the body also tells the pages which version is running.
        app.MapHealthChecks("/health", new HealthCheckOptions
        {
            ResponseWriter = (http, report) => http.Response.WriteAsJsonAsync(new
            {
                status = report.Status == HealthStatus.Healthy ? "ok" : "unhealthy",
                app = "TrainArena",
                version = AppVersion.Display,
                url = browserUrl,
            }),
        }).AllowAnonymous();

        var api = app.MapGroup("/api").RequireAuthorization(AdminPolicy.Name);
        api.MapGet("/quizzes", async (AppDbContext db) =>
        {
            var list = await db.Quizzes
                .AsNoTracking()
                .OrderBy(q => q.Title)
                .Select(q => new { q.Id, q.Title, QuestionCount = q.Questions.Count })
                .ToListAsync();
            return Results.Ok(list);
        });
        api.MapGet("/quizzes/{id:guid}/tags", async (Guid id, AppDbContext db) =>
        {
            var exists = await db.Quizzes.AsNoTracking().AnyAsync(q => q.Id == id);
            if (!exists)
            {
                return Results.NotFound();
            }

            var raw = await db.Questions.AsNoTracking()
                .Where(q => q.QuizId == id && q.Tags != null && q.Tags != "")
                .Select(q => q.Tags!)
                .ToListAsync();
            var tags = raw
                .SelectMany(QuestionTags.Parse)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(t => t, StringComparer.OrdinalIgnoreCase)
                .ToList();
            return Results.Ok(new { id, tags });
        });
        // Host UI only — players use /player. Confirmation is client-side.
        // Stop after the response is sent — calling StopApplication mid-request can abort
        // the 200 as InternalServerError (seen intermittently in ShutdownApiTests on CI).
        api.MapPost("/shutdown", (IHostApplicationLifetime lifetime, HttpContext http) =>
        {
            StartupLog.Write(dataRoot, "Shutdown requested via /api/shutdown");
            http.Response.OnCompleted(() =>
            {
                lifetime.StopApplication();
                return Task.CompletedTask;
            });
            return Results.Ok(new { status = "stopping" });
        });

        return app;
    }
}
