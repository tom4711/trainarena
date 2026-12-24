using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using TrainArena.Application;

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
        api.MapGet("/quizzes", async (QuizEditorService quizzes, CancellationToken ct) =>
            TypedResults.Ok((await quizzes.ListQuizzesAsync(ct))
                .Select(q => new QuizResponse(q.Id, q.Title, q.QuestionCount))));
        api.MapGet("/quizzes/{id:guid}/tags", async Task<Results<Ok<QuizTagsResponse>, NotFound>> (
            Guid id, QuizEditorService quizzes, CancellationToken ct) =>
            await quizzes.ListTagsAsync(id, ct) is { } tags
                ? TypedResults.Ok(new QuizTagsResponse(id, tags))
                : TypedResults.NotFound());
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
            return TypedResults.Ok(new { status = "stopping" });
        });

        return app;
    }

    private sealed record QuizResponse(Guid Id, string Title, int QuestionCount);

    private sealed record QuizTagsResponse(Guid Id, IReadOnlyList<string> Tags);
}
