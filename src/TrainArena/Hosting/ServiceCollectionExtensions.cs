using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using TrainArena.Application;
using TrainArena.Data;
using TrainArena.Game;
using TrainArena.Hubs;
using TrainArena.Images;

namespace TrainArena.Hosting;

internal static class ServiceCollectionExtensions
{
    /// <summary>Registers Razor Pages, SignalR, game services (coordinator, store, scheduler), image store and the SQLite database.</summary>
    public static IServiceCollection AddTrainArena(
        this IServiceCollection services,
        IHostEnvironment environment,
        string dataRoot)
    {
        services.AddRazorPages(options => options.Conventions.AuthorizeFolder("/", AdminPolicy.Name));
        services.AddSignalR(options =>
        {
            if (environment.IsDevelopment())
            {
                options.EnableDetailedErrors = true;
            }
        });
        services.AddSingleton<RoomCodeGenerator>();
        services.AddSingleton<GameSessionStore>();
        services.AddSingleton<RoomScheduler>();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<AdminAccess>();
        services.AddAdminPolicy();
        services.AddSingleton<IQuizQuestionSource, EfQuizQuestionSource>();
        services.AddSingleton<IGameConnections, SignalRGameConnections>();
        services.AddSingleton<RoomNotifier>();
        services.AddSingleton<GameFinisher>();
        services.AddSingleton<RoundFlow>();
        services.AddSingleton<RaceFlow>();
        services.AddSingleton<ReconnectSync>();
        services.AddSingleton<RoomConnections>();
        services.AddSingleton<GameCoordinator>();
        services.AddSingleton<AbandonedRoomSweeper>();
        services.AddHostedService<AbandonedRoomCleanupService>();
        services.AddSingleton(sp =>
            new QuestionImageStore(sp.GetRequiredService<IWebHostEnvironment>().ContentRootPath));
        services.AddScoped<QuizEditorService>();

        var dbPath = Environment.GetEnvironmentVariable("TRAINARENA_DB")
            ?? Path.Combine(dataRoot, "trainarena.db");
        var dbDir = Path.GetDirectoryName(dbPath);
        if (!string.IsNullOrEmpty(dbDir))
            Directory.CreateDirectory(dbDir);

        services.AddDbContext<AppDbContext>(options =>
            options.UseSqlite($"Data Source={dbPath}"));
        services.AddHealthChecks().AddDbContextCheck<AppDbContext>();

        // Containers lose their file system when they are recreated. Without the keys, editor forms
        // that are still open in a browser are rejected (antiforgery).
        if (Environment.GetEnvironmentVariable("TRAINARENA_KEYS") is { Length: > 0 } keyDirectory)
        {
            services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keyDirectory));
        }

        return services;
    }
}
