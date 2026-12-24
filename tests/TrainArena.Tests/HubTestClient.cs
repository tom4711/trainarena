using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using TrainArena.Data;
using TrainArena.Data.Entities;

namespace TrainArena.Tests;

/// <summary>What every hub test needs: a quiz, connections and waiting for server messages (#116).</summary>
internal static class HubTestClient
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(8);

    /// <summary>Connects to the game hub of the test server, like a browser tab.</summary>
    public static async Task<HubConnection> ConnectAsync(this TrainArenaWebAppFactory factory)
    {
        var server = factory.Server;
        var connection = new HubConnectionBuilder()
            .WithUrl(
                new Uri(server.BaseAddress, "/hubs/game"),
                options => options.HttpMessageHandlerFactory = _ => server.CreateHandler())
            .Build();
        await connection.StartAsync();
        return connection;
    }

    /// <summary>
    /// The next message <paramref name="methodName"/> (that matches). Call it before the step that
    /// triggers the message. Messages arrive in the order the server sent them, so waiting for a
    /// later message also proves that an earlier one did not come; no fixed waiting time needed.
    /// </summary>
    public static Task<T> WaitFor<T>(
        this HubConnection connection,
        string methodName,
        Func<T, bool>? matches = null,
        double? timeoutSeconds = null)
    {
        var received = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<JsonElement>(methodName, payload =>
        {
            if (payload.Deserialize<T>(TestJson.Web) is { } value && (matches is null || matches(value)))
            {
                received.TrySetResult(value);
            }
        });
        return received.Task.WaitAsync(timeoutSeconds is { } s ? TimeSpan.FromSeconds(s) : DefaultTimeout);
    }

    /// <summary>Stores a quiz with these questions in the given order; ids and sort order are filled in.</summary>
    public static async Task<Guid> SeedQuizAsync(this TrainArenaWebAppFactory factory, params Question[] questions)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var quiz = new Quiz { Id = Guid.NewGuid(), Title = "Testquiz" };
        db.Quizzes.Add(quiz);
        for (var i = 0; i < questions.Length; i++)
        {
            questions[i].Id = Guid.NewGuid();
            questions[i].QuizId = quiz.Id;
            questions[i].SortOrder = i;
            db.Questions.Add(questions[i]);
        }

        await db.SaveChangesAsync();
        return quiz.Id;
    }
}
